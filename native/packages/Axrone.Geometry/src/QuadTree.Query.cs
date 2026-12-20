namespace Axrone.Geometry;

using System.Numerics;
using System.Runtime.Intrinsics;
using Axrone.Utility.Backoff.SpinPolicies;

public partial class QuadTree<TValue, TPlacement, TSplit>
{
    private ref struct QueryContext
    {
        public readonly QuadNode[] Nodes;

        public readonly float[] ChunkBounds;

        public readonly ulong[] ChunkLanes;

        public readonly ChunkLink[] ChunkLinks;

        public readonly TValue[] Values;

        public readonly ulong Epoch;

        public readonly int MaxChunk;

        public readonly int MaxEntry;

        public int Budget;

        public QueryContext(QuadTree<TValue, TPlacement, TSplit> tree)
        {
            Nodes = Volatile.Read(ref tree._nodes);
            ChunkBounds = Volatile.Read(ref tree._chunkBounds);
            ChunkLanes = Volatile.Read(ref tree._chunkLanes);
            ChunkLinks = Volatile.Read(ref tree._chunkLinks);
            Values = Volatile.Read(ref tree._values);
            Epoch = Volatile.Read(ref tree._epoch);
            int maxChunk = ChunkLinks.Length;
            int boundsChunks = ChunkBounds.Length >> ChunkBoundsShift;
            if (boundsChunks < maxChunk)
            {
                maxChunk = boundsChunks;
            }

            int laneChunks = ChunkLanes.Length >> ChunkLaneShift;
            if (laneChunks < maxChunk)
            {
                maxChunk = laneChunks;
            }

            MaxChunk = maxChunk;
            MaxEntry = Values.Length;
            Budget = Nodes.Length + maxChunk + 8;
        }
    }

    private struct CountingVisitor : IQuadVisitor<TValue>
    {
        public bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value) => true;

        public void Reset()
        {
        }
    }

    private struct AnyVisitor : IQuadVisitor<TValue>
    {
        public bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value) => false;

        public void Reset()
        {
        }
    }

    private ref struct HandleSpanVisitor : IQuadVisitor<TValue>
    {
        private readonly Span<QuadHandle> _destination;

        public HandleSpanVisitor(Span<QuadHandle> destination)
        {
            _destination = destination;
            Count = 0;
        }

        public int Count { get; private set; }

        public bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value)
        {
            if ((uint)Count < (uint)_destination.Length)
            {
                _destination[Count++] = handle;
                return true;
            }

            return false;
        }

        public void Reset() => Count = 0;
    }

    private struct NodeCandidate
    {
        public int NodeIndex;

        public float Metric;
    }

    private static void ValidateRegion(in Aabb2D region)
    {
        if (!IsOrderedAndFinite(in region))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(region));
        }
    }

    private static void ValidateRayDistance(float maxDistance)
    {
        if (!(maxDistance >= 0f) || float.IsNaN(maxDistance))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(maxDistance));
        }
    }

    private static float PointToAabbDistanceSq(float px, float py, float minX, float minY, float maxX, float maxY)
    {
        float dx = px < minX ? minX - px : (px > maxX ? px - maxX : 0f);
        float dy = py < minY ? minY - py : (py > maxY ? py - maxY : 0f);
        return (dx * dx) + (dy * dy);
    }

    private static bool TryIntersectRayAabb(Vec2 origin, Vec2 invDirection, float maxDistance, in Aabb2D box, out float tHit)
    {
        float tMin = 0f;
        float tMax = maxDistance;

        float x1 = (box.Min.X - origin.X) * invDirection.X;
        float x2 = (box.Max.X - origin.X) * invDirection.X;
        if (x1 > x2)
        {
            (x1, x2) = (x2, x1);
        }

        if (x1 > tMin)
        {
            tMin = x1;
        }

        if (x2 < tMax)
        {
            tMax = x2;
        }

        if (tMin > tMax)
        {
            tHit = 0f;
            return false;
        }

        float y1 = (box.Min.Y - origin.Y) * invDirection.Y;
        float y2 = (box.Max.Y - origin.Y) * invDirection.Y;
        if (y1 > y2)
        {
            (y1, y2) = (y2, y1);
        }

        if (y1 > tMin)
        {
            tMin = y1;
        }

        if (y2 < tMax)
        {
            tMax = y2;
        }

        if (tMin > tMax)
        {
            tHit = 0f;
            return false;
        }

        tHit = tMin;
        return true;
    }

    private static uint ComputeOverlapMaskScalar(float[] bounds, int baseOffset, int count, in Aabb2D region)
    {
        ref float b = ref bounds[baseOffset];
        uint mask = 0;
        for (int lane = 0; lane < count; lane++)
        {
            if (Unsafe.Add(ref b, lane) <= region.Max.X &&
                Unsafe.Add(ref b, 16 + lane) >= region.Min.X &&
                Unsafe.Add(ref b, 8 + lane) <= region.Max.Y &&
                Unsafe.Add(ref b, 24 + lane) >= region.Min.Y)
            {
                mask |= 1u << lane;
            }
        }

        return mask;
    }

    private static uint ComputeDistanceMaskScalar(float[] bounds, int baseOffset, int count, float px, float py, float maxDistSq)
    {
        ref float b = ref bounds[baseOffset];
        uint mask = 0;
        for (int lane = 0; lane < count; lane++)
        {
            if (PointToAabbDistanceSq(px, py, Unsafe.Add(ref b, lane), Unsafe.Add(ref b, 8 + lane), Unsafe.Add(ref b, 16 + lane), Unsafe.Add(ref b, 24 + lane)) <= maxDistSq)
            {
                mask |= 1u << lane;
            }
        }

        return mask;
    }

    private static void PushSortedDescending(Span<NodeCandidate> stack, ref int sp, Span<NodeCandidate> items, int count)
    {
        if (count == 1)
        {
            stack[sp++] = items[0];
            return;
        }

        if (count == 2)
        {
            if (items[0].Metric < items[1].Metric)
            {
                stack[sp++] = items[1];
                stack[sp++] = items[0];
            }
            else
            {
                stack[sp++] = items[0];
                stack[sp++] = items[1];
            }

            return;
        }

        if (count == 3)
        {
            if (items[0].Metric < items[1].Metric)
            {
                (items[0], items[1]) = (items[1], items[0]);
            }

            if (items[1].Metric < items[2].Metric)
            {
                (items[1], items[2]) = (items[2], items[1]);
            }

            if (items[0].Metric < items[1].Metric)
            {
                (items[0], items[1]) = (items[1], items[0]);
            }

            stack[sp++] = items[0];
            stack[sp++] = items[1];
            stack[sp++] = items[2];
            return;
        }

        if (items[0].Metric < items[1].Metric)
        {
            (items[0], items[1]) = (items[1], items[0]);
        }

        if (items[2].Metric < items[3].Metric)
        {
            (items[2], items[3]) = (items[3], items[2]);
        }

        if (items[0].Metric < items[2].Metric)
        {
            (items[0], items[2]) = (items[2], items[0]);
        }

        if (items[1].Metric < items[3].Metric)
        {
            (items[1], items[3]) = (items[3], items[1]);
        }

        if (items[1].Metric < items[2].Metric)
        {
            (items[1], items[2]) = (items[2], items[1]);
        }

        stack[sp++] = items[0];
        stack[sp++] = items[1];
        stack[sp++] = items[2];
        stack[sp++] = items[3];
    }

}
