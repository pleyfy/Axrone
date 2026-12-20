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

    internal static uint ComputeOverlapMask(float[] bounds, int baseOffset, int count, in Aabb2D region)
    {
        if (Vector256.IsHardwareAccelerated)
        {
            return ComputeOverlapMask256(
                bounds,
                baseOffset,
                count,
                Vector256.Create(region.Min.X),
                Vector256.Create(region.Min.Y),
                Vector256.Create(region.Max.X),
                Vector256.Create(region.Max.Y));
        }

        if (Vector128.IsHardwareAccelerated)
        {
            return ComputeOverlapMask128(
                bounds,
                baseOffset,
                count,
                Vector128.Create(region.Min.X),
                Vector128.Create(region.Min.Y),
                Vector128.Create(region.Max.X),
                Vector128.Create(region.Max.Y));
        }

        return ComputeOverlapMaskScalar(bounds, baseOffset, count, in region);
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

    private static uint ComputeOverlapMask256(
        float[] bounds,
        int baseOffset,
        int count,
        Vector256<float> qMinX,
        Vector256<float> qMinY,
        Vector256<float> qMaxX,
        Vector256<float> qMaxY)
    {
        ref float b = ref bounds[baseOffset];
        Vector256<float> hit =
            Vector256.LessThanOrEqual(Vector256.LoadUnsafe(ref b), qMaxX) &
            Vector256.GreaterThanOrEqual(Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 16)), qMinX) &
            Vector256.LessThanOrEqual(Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 8)), qMaxY) &
            Vector256.GreaterThanOrEqual(Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 24)), qMinY);
        uint validMask = (1u << count) - 1u;
        return Vector256.ExtractMostSignificantBits(hit) & validMask;
    }

    private static uint ComputeOverlapMask128(
        float[] bounds,
        int baseOffset,
        int count,
        Vector128<float> qMinX,
        Vector128<float> qMinY,
        Vector128<float> qMaxX,
        Vector128<float> qMaxY)
    {
        ref float b = ref bounds[baseOffset];
        Vector128<float> lo =
            Vector128.LessThanOrEqual(Vector128.LoadUnsafe(ref b), qMaxX) &
            Vector128.GreaterThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 16)), qMinX) &
            Vector128.LessThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 8)), qMaxY) &
            Vector128.GreaterThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 24)), qMinY);
        uint validMask = (1u << count) - 1u;
        uint mask = Vector128.ExtractMostSignificantBits(lo);
        if ((validMask & 0xF0u) != 0u)
        {
            Vector128<float> hi =
                Vector128.LessThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 4)), qMaxX) &
                Vector128.GreaterThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 20)), qMinX) &
                Vector128.LessThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 12)), qMaxY) &
                Vector128.GreaterThanOrEqual(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 28)), qMinY);
            mask |= Vector128.ExtractMostSignificantBits(hi) << 4;
        }

        return mask & validMask;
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

    private static uint ComputeDistanceMask256(
        float[] bounds,
        int baseOffset,
        int count,
        Vector256<float> qPx,
        Vector256<float> qPy,
        Vector256<float> qMaxDistSq)
    {
        ref float b = ref bounds[baseOffset];
        Vector256<float> dx = Vector256.Max(
            Vector256.Max(Vector256.LoadUnsafe(ref b) - qPx, qPx - Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 16))),
            Vector256<float>.Zero);
        Vector256<float> dy = Vector256.Max(
            Vector256.Max(Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 8)) - qPy, qPy - Vector256.LoadUnsafe(ref Unsafe.Add(ref b, 24))),
            Vector256<float>.Zero);
        Vector256<float> distSq = (dx * dx) + (dy * dy);
        uint validMask = (1u << count) - 1u;
        return Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(distSq, qMaxDistSq)) & validMask;
    }

    private static uint ComputeDistanceMask128(
        float[] bounds,
        int baseOffset,
        int count,
        Vector128<float> qPx,
        Vector128<float> qPy,
        Vector128<float> qMaxDistSq)
    {
        ref float b = ref bounds[baseOffset];
        Vector128<float> loDx = Vector128.Max(
            Vector128.Max(Vector128.LoadUnsafe(ref b) - qPx, qPx - Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 16))),
            Vector128<float>.Zero);
        Vector128<float> loDy = Vector128.Max(
            Vector128.Max(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 8)) - qPy, qPy - Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 24))),
            Vector128<float>.Zero);
        uint validMask = (1u << count) - 1u;
        uint mask = Vector128.ExtractMostSignificantBits(Vector128.LessThanOrEqual((loDx * loDx) + (loDy * loDy), qMaxDistSq));
        if ((validMask & 0xF0u) != 0u)
        {
            Vector128<float> hiDx = Vector128.Max(
                Vector128.Max(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 4)) - qPx, qPx - Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 20))),
                Vector128<float>.Zero);
            Vector128<float> hiDy = Vector128.Max(
                Vector128.Max(Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 12)) - qPy, qPy - Vector128.LoadUnsafe(ref Unsafe.Add(ref b, 28))),
                Vector128<float>.Zero);
            mask |= Vector128.ExtractMostSignificantBits(Vector128.LessThanOrEqual((hiDx * hiDx) + (hiDy * hiDy), qMaxDistSq)) << 4;
        }

        return mask & validMask;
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
