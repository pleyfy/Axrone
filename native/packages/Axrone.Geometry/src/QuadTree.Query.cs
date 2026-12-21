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

    public int QueryOverlaps<TVisitor>(in Aabb2D region, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        ValidateRegion(in region);
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            return QueryRegionCore<TVisitor, QuadOverlapFilter>(in region, ref visitor);
        }
        finally
        {
            ExitOperation();
        }
    }

    public int QueryContains<TVisitor>(in Aabb2D region, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        ValidateRegion(in region);
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            return QueryRegionCore<TVisitor, QuadContainsFilter>(in region, ref visitor);
        }
        finally
        {
            ExitOperation();
        }
    }

    public int QueryPoint<TVisitor>(float x, float y, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        if (!float.IsFinite(x))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(x));
        }

        if (!float.IsFinite(y))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(y));
        }

        Aabb2D point = new(x, y, x, y);
        return QueryOverlaps(in point, ref visitor);
    }

    public int QueryCircle<TVisitor>(float centerX, float centerY, float radius, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        if (!float.IsFinite(centerX) || !float.IsFinite(centerY) || !float.IsFinite(radius) || radius < 0f)
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(radius));
        }

        EnterOperation();
        try
        {
            ThrowIfDisposed();
            return QueryCircleCore(ref visitor, centerX, centerY, radius);
        }
        finally
        {
            ExitOperation();
        }
    }

    public int QueryRaycast<TVisitor>(in Ray2D ray, float maxDistance, ref TVisitor visitor)
        where TVisitor : struct, IQuadRayVisitor<TValue>, allows ref struct
    {
        ValidateRayDistance(maxDistance);
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            return QueryRaycastCore(in ray, maxDistance, ref visitor);
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool TryRaycastFirst(in Ray2D ray, float maxDistance, out QuadHandle handle, out Aabb2D bounds, out TValue value, out float distance)
    {
        ValidateRayDistance(maxDistance);
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            if (Volatile.Read(ref _count) == 0)
            {
                handle = QuadHandle.Invalid;
                bounds = default;
                value = default;
                distance = 0f;
                return false;
            }

            int spinCount = 0;
            while (true)
            {
                long version = Volatile.Read(ref _state.Version);
                if ((version & 1L) == 0L)
                {
                    QueryContext context = new(this);
                    if (ExecuteRaycastFirst(
                            ref context,
                            in ray,
                            maxDistance,
                            out QuadHandle foundHandle,
                            out Aabb2D foundBounds,
                            out TValue foundValue,
                            out float foundDistance,
                            out bool foundAny) &&
                        version == Volatile.Read(ref _state.Version))
                    {
                        handle = foundHandle;
                        bounds = foundBounds;
                        value = foundValue;
                        distance = foundDistance;
                        return foundAny;
                    }
                }

                AdaptiveSpinBackoff.Advance(ref spinCount);
                if (spinCount > MaxSpinBeforeLock)
                {
                    lock (_syncLock)
                    {
                        ThrowIfDisposed();
                        QueryContext context = new(this);
                        if (!ExecuteRaycastFirst(
                                ref context,
                                in ray,
                                maxDistance,
                                out handle,
                                out bounds,
                                out value,
                                out distance,
                                out bool found))
                        {
                            ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent while locked.");
                        }

                        return found;
                    }
                }
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public NearestQueryResult<TValue> FindNearest(in Vec2 target)
    {
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(target));
        }

        EnterOperation();
        try
        {
            ThrowIfDisposed();
            return FindNearestCore(in target);
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool FindNearest(in Vec2 target, out QuadHit<TValue> hit, out float distanceSquared)
    {
        NearestQueryResult<TValue> result = FindNearest(in target);
        if (result.IsFound)
        {
            hit = new QuadHit<TValue>(result.Handle, result.Bounds, result.Value);
            distanceSquared = result.DistanceSquared;
            return true;
        }

        hit = default;
        distanceSquared = float.PositiveInfinity;
        return false;
    }

    public int CountOverlaps(in Aabb2D region)
    {
        CountingVisitor visitor = default;
        return QueryOverlaps(in region, ref visitor);
    }

    public bool AnyOverlap(in Aabb2D region)
    {
        AnyVisitor visitor = default;
        return QueryOverlaps(in region, ref visitor) != 0;
    }

    public int CollectOverlaps(in Aabb2D region, Span<QuadHandle> destination)
    {
        if (destination.IsEmpty)
        {
            ValidateRegion(in region);
            EnterOperation();
            try
            {
                ThrowIfDisposed();
                return 0;
            }
            finally
            {
                ExitOperation();
            }
        }

        HandleSpanVisitor visitor = new(destination);
        _ = QueryOverlaps(in region, ref visitor);
        return visitor.Count;
    }

    public QuadOverlapEnumerable<TValue, TPlacement, TSplit> EnumerateOverlaps(in Aabb2D region)
    {
        ValidateRegion(in region);
        return new QuadOverlapEnumerable<TValue, TPlacement, TSplit>(this, region);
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

    private int QueryRegionCore<TVisitor, TFilter>(in Aabb2D region, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
        where TFilter : struct, IQuadRegionFilter
    {
        if (Volatile.Read(ref _count) == 0)
        {
            return 0;
        }

        int spinCount = 0;
        while (true)
        {
            long version = Volatile.Read(ref _state.Version);
            if ((version & 1L) == 0L)
            {
                QueryContext context = new(this);
                int found = 0;
                if (ExecuteRegion<TVisitor, TFilter>(ref context, in region, ref visitor, ref found) &&
                    version == Volatile.Read(ref _state.Version))
                {
                    return found;
                }
            }

            visitor.Reset();
            AdaptiveSpinBackoff.Advance(ref spinCount);
            if (spinCount > MaxSpinBeforeLock)
            {
                lock (_syncLock)
                {
                    ThrowIfDisposed();
                    visitor.Reset();
                    QueryContext context = new(this);
                    int found = 0;
                    if (!ExecuteRegion<TVisitor, TFilter>(ref context, in region, ref visitor, ref found))
                    {
                        ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent while locked.");
                    }

                    return found;
                }
            }
        }
    }

    private bool ExecuteRegion<TVisitor, TFilter>(ref QueryContext context, in Aabb2D region, ref TVisitor visitor, ref int found)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
        where TFilter : struct, IQuadRegionFilter
    {
        Span<int> stack = stackalloc int[NodeStackCapacity];
        int sp = 0;
        stack[sp++] = 0;

        int nodeLength = context.Nodes.Length;
        bool use256 = Vector256.IsHardwareAccelerated;
        bool use128 = !use256 && Vector128.IsHardwareAccelerated;
        Vector256<float> q256MinX = default;
        Vector256<float> q256MinY = default;
        Vector256<float> q256MaxX = default;
        Vector256<float> q256MaxY = default;
        Vector128<float> q128MinX = default;
        Vector128<float> q128MinY = default;
        Vector128<float> q128MaxX = default;
        Vector128<float> q128MaxY = default;
        if (use256)
        {
            q256MinX = Vector256.Create(region.Min.X);
            q256MinY = Vector256.Create(region.Min.Y);
            q256MaxX = Vector256.Create(region.Max.X);
            q256MaxY = Vector256.Create(region.Max.Y);
        }
        else if (use128)
        {
            q128MinX = Vector128.Create(region.Min.X);
            q128MinY = Vector128.Create(region.Min.Y);
            q128MaxX = Vector128.Create(region.Max.X);
            q128MaxY = Vector128.Create(region.Max.Y);
        }

        int matched = 0;
        while (sp > 0)
        {
            int nodeIdx = stack[--sp];
            if ((uint)nodeIdx >= (uint)nodeLength || --context.Budget < 0)
            {
                return false;
            }

            QuadNode node = context.Nodes[nodeIdx];
            int chunkIdx = node.HeadChunk;
            while (chunkIdx >= 0)
            {
                if (--context.Budget < 0 || (uint)chunkIdx >= (uint)context.MaxChunk)
                {
                    return false;
                }

                ChunkLink link = context.ChunkLinks[chunkIdx];
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)LanesPerChunk)
                {
                    return false;
                }

                int boundsBase = chunkIdx << ChunkBoundsShift;
                uint mask = use256
                    ? ComputeOverlapMask256(context.ChunkBounds, boundsBase, count, q256MinX, q256MinY, q256MaxX, q256MaxY)
                    : use128
                        ? ComputeOverlapMask128(context.ChunkBounds, boundsBase, count, q128MinX, q128MinY, q128MaxX, q128MaxY)
                        : ComputeOverlapMaskScalar(context.ChunkBounds, boundsBase, count, in region);

                if (mask != 0)
                {
                    int laneBase = chunkIdx << ChunkLaneShift;
                    do
                    {
                        int lane = BitOperations.TrailingZeroCount(mask);
                        mask &= mask - 1u;

                        Aabb2D itemBounds = new(
                            context.ChunkBounds[boundsBase + lane],
                            context.ChunkBounds[boundsBase + 8 + lane],
                            context.ChunkBounds[boundsBase + 16 + lane],
                            context.ChunkBounds[boundsBase + 24 + lane]);

                        if (!TFilter.Accept(in region, in itemBounds))
                        {
                            continue;
                        }

                        ulong packed = context.ChunkLanes[laneBase + lane];
                        int entryIdx = (int)(uint)packed;
                        if ((uint)entryIdx >= (uint)context.MaxEntry)
                        {
                            return false;
                        }

                        matched++;
                        QuadHandle handle = new((uint)entryIdx, (uint)(packed >> 32), context.Epoch);
                        if (!visitor.Visit(handle, in itemBounds, in context.Values[entryIdx]))
                        {
                            found = matched;
                            return true;
                        }
                    }
                    while (mask != 0);
                }

                chunkIdx = link.Next;
            }

            int firstChild = node.FirstChildIndex;
            if (firstChild < 0)
            {
                continue;
            }

            if (nodeIdx == 0 && !TPlacement.CanRootChildrenOverlap(in _rootBounds, in region))
            {
                continue;
            }

            if (firstChild > nodeLength - 4)
            {
                return false;
            }

            uint childMask = TPlacement.ComputeChildMask(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in region);
            while (childMask != 0)
            {
                int offset = BitOperations.TrailingZeroCount(childMask);
                childMask &= childMask - 1u;
                int childIdx = firstChild + offset;
                if (context.Nodes[childIdx].SubtreeCount > 0)
                {
                    if (sp >= NodeStackCapacity)
                    {
                        return false;
                    }

                    stack[sp++] = childIdx;
                }
            }
        }

        found = matched;
        return true;
    }

    private int QueryCircleCore<TVisitor>(ref TVisitor visitor, float centerX, float centerY, float radius)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        if (Volatile.Read(ref _count) == 0)
        {
            return 0;
        }

        Aabb2D queryBounds = new(centerX - radius, centerY - radius, centerX + radius, centerY + radius);
        float radiusSq = radius * radius;
        int spinCount = 0;
        while (true)
        {
            long version = Volatile.Read(ref _state.Version);
            if ((version & 1L) == 0L)
            {
                QueryContext context = new(this);
                int found = 0;
                if (ExecuteCircle(ref context, in queryBounds, centerX, centerY, radiusSq, ref visitor, ref found) &&
                    version == Volatile.Read(ref _state.Version))
                {
                    return found;
                }
            }

            visitor.Reset();
            AdaptiveSpinBackoff.Advance(ref spinCount);
            if (spinCount > MaxSpinBeforeLock)
            {
                lock (_syncLock)
                {
                    ThrowIfDisposed();
                    visitor.Reset();
                    QueryContext context = new(this);
                    int found = 0;
                    if (!ExecuteCircle(ref context, in queryBounds, centerX, centerY, radiusSq, ref visitor, ref found))
                    {
                        ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent while locked.");
                    }

                    return found;
                }
            }
        }
    }

    private bool ExecuteCircle<TVisitor>(
        ref QueryContext context,
        in Aabb2D queryBounds,
        float centerX,
        float centerY,
        float radiusSq,
        ref TVisitor visitor,
        ref int found)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct
    {
        Span<int> stack = stackalloc int[NodeStackCapacity];
        int sp = 0;
        stack[sp++] = 0;

        int nodeLength = context.Nodes.Length;
        bool use256 = Vector256.IsHardwareAccelerated;
        bool use128 = !use256 && Vector128.IsHardwareAccelerated;
        Vector256<float> q256Px = default;
        Vector256<float> q256Py = default;
        Vector256<float> q256RadiusSq = default;
        Vector128<float> q128Px = default;
        Vector128<float> q128Py = default;
        Vector128<float> q128RadiusSq = default;
        if (use256)
        {
            q256Px = Vector256.Create(centerX);
            q256Py = Vector256.Create(centerY);
            q256RadiusSq = Vector256.Create(radiusSq);
        }
        else if (use128)
        {
            q128Px = Vector128.Create(centerX);
            q128Py = Vector128.Create(centerY);
            q128RadiusSq = Vector128.Create(radiusSq);
        }

        int matched = 0;
        while (sp > 0)
        {
            int nodeIdx = stack[--sp];
            if ((uint)nodeIdx >= (uint)nodeLength || --context.Budget < 0)
            {
                return false;
            }

            QuadNode node = context.Nodes[nodeIdx];
            int chunkIdx = node.HeadChunk;
            while (chunkIdx >= 0)
            {
                if (--context.Budget < 0 || (uint)chunkIdx >= (uint)context.MaxChunk)
                {
                    return false;
                }

                ChunkLink link = context.ChunkLinks[chunkIdx];
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)LanesPerChunk)
                {
                    return false;
                }

                int boundsBase = chunkIdx << ChunkBoundsShift;
                uint mask = use256
                    ? ComputeDistanceMask256(context.ChunkBounds, boundsBase, count, q256Px, q256Py, q256RadiusSq)
                    : use128
                        ? ComputeDistanceMask128(context.ChunkBounds, boundsBase, count, q128Px, q128Py, q128RadiusSq)
                        : ComputeDistanceMaskScalar(context.ChunkBounds, boundsBase, count, centerX, centerY, radiusSq);

                if (mask != 0)
                {
                    int laneBase = chunkIdx << ChunkLaneShift;
                    do
                    {
                        int lane = BitOperations.TrailingZeroCount(mask);
                        mask &= mask - 1u;

                        Aabb2D itemBounds = new(
                            context.ChunkBounds[boundsBase + lane],
                            context.ChunkBounds[boundsBase + 8 + lane],
                            context.ChunkBounds[boundsBase + 16 + lane],
                            context.ChunkBounds[boundsBase + 24 + lane]);

                        ulong packed = context.ChunkLanes[laneBase + lane];
                        int entryIdx = (int)(uint)packed;
                        if ((uint)entryIdx >= (uint)context.MaxEntry)
                        {
                            return false;
                        }

                        matched++;
                        QuadHandle handle = new((uint)entryIdx, (uint)(packed >> 32), context.Epoch);
                        if (!visitor.Visit(handle, in itemBounds, in context.Values[entryIdx]))
                        {
                            found = matched;
                            return true;
                        }
                    }
                    while (mask != 0);
                }

                chunkIdx = link.Next;
            }

            int firstChild = node.FirstChildIndex;
            if (firstChild < 0)
            {
                continue;
            }

            if (nodeIdx == 0 && !TPlacement.CanRootChildrenOverlap(in _rootBounds, in queryBounds))
            {
                continue;
            }

            if (firstChild > nodeLength - 4)
            {
                return false;
            }

            uint childMask = TPlacement.ComputeChildMask(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in queryBounds);
            while (childMask != 0)
            {
                int offset = BitOperations.TrailingZeroCount(childMask);
                childMask &= childMask - 1u;
                int childIdx = firstChild + offset;
                if (context.Nodes[childIdx].SubtreeCount > 0)
                {
                    TPlacement.GetChildBounds(
                        node.CenterX,
                        node.CenterY,
                        node.HalfX,
                        node.HalfY,
                        offset,
                        out float cMinX,
                        out float cMinY,
                        out float cMaxX,
                        out float cMaxY);
                    if (PointToAabbDistanceSq(centerX, centerY, cMinX, cMinY, cMaxX, cMaxY) <= radiusSq)
                    {
                        if (sp >= NodeStackCapacity)
                        {
                            return false;
                        }

                        stack[sp++] = childIdx;
                    }
                }
            }
        }

        found = matched;
        return true;
    }

    private int QueryRaycastCore<TVisitor>(in Ray2D ray, float maxDistance, ref TVisitor visitor)
        where TVisitor : struct, IQuadRayVisitor<TValue>, allows ref struct
    {
        if (Volatile.Read(ref _count) == 0)
        {
            return 0;
        }

        int spinCount = 0;
        while (true)
        {
            long version = Volatile.Read(ref _state.Version);
            if ((version & 1L) == 0L)
            {
                QueryContext context = new(this);
                int found = 0;
                if (ExecuteRaycast(ref context, in ray, maxDistance, ref visitor, ref found) &&
                    version == Volatile.Read(ref _state.Version))
                {
                    return found;
                }
            }

            visitor.Reset();
            AdaptiveSpinBackoff.Advance(ref spinCount);
            if (spinCount > MaxSpinBeforeLock)
            {
                lock (_syncLock)
                {
                    ThrowIfDisposed();
                    visitor.Reset();
                    QueryContext context = new(this);
                    int found = 0;
                    if (!ExecuteRaycast(ref context, in ray, maxDistance, ref visitor, ref found))
                    {
                        ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent while locked.");
                    }

                    return found;
                }
            }
        }
    }

    private bool ExecuteRaycast<TVisitor>(ref QueryContext context, in Ray2D ray, float maxDistance, ref TVisitor visitor, ref int found)
        where TVisitor : struct, IQuadRayVisitor<TValue>, allows ref struct
    {
        Span<int> stack = stackalloc int[NodeStackCapacity];
        int sp = 0;
        stack[sp++] = 0;

        Vec2 origin = ray.Origin;
        Vec2 invDirection = ray.InvDirection;
        int nodeLength = context.Nodes.Length;
        int matched = 0;

        while (sp > 0)
        {
            int nodeIdx = stack[--sp];
            if ((uint)nodeIdx >= (uint)nodeLength || --context.Budget < 0)
            {
                return false;
            }

            QuadNode node = context.Nodes[nodeIdx];
            int chunkIdx = node.HeadChunk;
            while (chunkIdx >= 0)
            {
                if (--context.Budget < 0 || (uint)chunkIdx >= (uint)context.MaxChunk)
                {
                    return false;
                }

                ChunkLink link = context.ChunkLinks[chunkIdx];
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)LanesPerChunk)
                {
                    return false;
                }

                int boundsBase = chunkIdx << ChunkBoundsShift;
                int laneBase = chunkIdx << ChunkLaneShift;
                for (int lane = 0; lane < count; lane++)
                {
                    Aabb2D itemBounds = new(
                        context.ChunkBounds[boundsBase + lane],
                        context.ChunkBounds[boundsBase + 8 + lane],
                        context.ChunkBounds[boundsBase + 16 + lane],
                        context.ChunkBounds[boundsBase + 24 + lane]);
                    if (!TryIntersectRayAabb(origin, invDirection, maxDistance, in itemBounds, out float tHit))
                    {
                        continue;
                    }

                    ulong packed = context.ChunkLanes[laneBase + lane];
                    int entryIdx = (int)(uint)packed;
                    if ((uint)entryIdx >= (uint)context.MaxEntry)
                    {
                        return false;
                    }

                    matched++;
                    QuadHandle handle = new((uint)entryIdx, (uint)(packed >> 32), context.Epoch);
                    if (!visitor.Visit(handle, in itemBounds, in context.Values[entryIdx], tHit))
                    {
                        found = matched;
                        return true;
                    }
                }

                chunkIdx = link.Next;
            }

            int firstChild = node.FirstChildIndex;
            if (firstChild < 0)
            {
                continue;
            }

            if (firstChild > nodeLength - 4)
            {
                return false;
            }

            for (int offset = 0; offset < 4; offset++)
            {
                int childIdx = firstChild + offset;
                if (context.Nodes[childIdx].SubtreeCount > 0)
                {
                    TPlacement.GetChildBounds(
                        node.CenterX,
                        node.CenterY,
                        node.HalfX,
                        node.HalfY,
                        offset,
                        out float cMinX,
                        out float cMinY,
                        out float cMaxX,
                        out float cMaxY);
                    Aabb2D childBounds = new(cMinX, cMinY, cMaxX, cMaxY);
                    if (TryIntersectRayAabb(origin, invDirection, maxDistance, in childBounds, out _))
                    {
                        if (sp >= NodeStackCapacity)
                        {
                            return false;
                        }

                        stack[sp++] = childIdx;
                    }
                }
            }
        }

        found = matched;
        return true;
    }

    private bool ExecuteRaycastFirst(
        ref QueryContext context,
        in Ray2D ray,
        float maxDistance,
        out QuadHandle foundHandle,
        out Aabb2D foundBounds,
        out TValue foundValue,
        out float foundDistance,
        out bool foundAny)
    {
        foundHandle = QuadHandle.Invalid;
        foundBounds = default;
        foundValue = default;
        foundDistance = 0f;
        foundAny = false;

        float bestT = maxDistance;
        bool found = false;
        int bestEntryIdx = -1;
        uint bestGeneration = 0;
        Aabb2D bestBounds = default;

        Vec2 origin = ray.Origin;
        Vec2 invDirection = ray.InvDirection;

        Span<NodeCandidate> stack = stackalloc NodeCandidate[NodeStackCapacity];
        Span<NodeCandidate> childBuf = stackalloc NodeCandidate[4];
        int sp = 0;
        stack[sp++] = new NodeCandidate { NodeIndex = 0, Metric = 0f };
        int nodeLength = context.Nodes.Length;

        while (sp > 0)
        {
            NodeCandidate current = stack[--sp];
            if (found ? current.Metric >= bestT : current.Metric > bestT)
            {
                continue;
            }

            int nodeIdx = current.NodeIndex;
            if ((uint)nodeIdx >= (uint)nodeLength || --context.Budget < 0)
            {
                return false;
            }

            QuadNode node = context.Nodes[nodeIdx];
            int chunkIdx = node.HeadChunk;
            while (chunkIdx >= 0)
            {
                if (--context.Budget < 0 || (uint)chunkIdx >= (uint)context.MaxChunk)
                {
                    return false;
                }

                ChunkLink link = context.ChunkLinks[chunkIdx];
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)LanesPerChunk)
                {
                    return false;
                }

                int boundsBase = chunkIdx << ChunkBoundsShift;
                int laneBase = chunkIdx << ChunkLaneShift;
                for (int lane = 0; lane < count; lane++)
                {
                    Aabb2D itemBounds = new(
                        context.ChunkBounds[boundsBase + lane],
                        context.ChunkBounds[boundsBase + 8 + lane],
                        context.ChunkBounds[boundsBase + 16 + lane],
                        context.ChunkBounds[boundsBase + 24 + lane]);
                    if (TryIntersectRayAabb(origin, invDirection, bestT, in itemBounds, out float t) &&
                        (!found || t < bestT))
                    {
                        ulong packed = context.ChunkLanes[laneBase + lane];
                        int entryIdx = (int)(uint)packed;
                        if ((uint)entryIdx >= (uint)context.MaxEntry)
                        {
                            return false;
                        }

                        found = true;
                        bestT = t;
                        bestEntryIdx = entryIdx;
                        bestGeneration = (uint)(packed >> 32);
                        bestBounds = itemBounds;
                        if (t == 0f)
                        {
                            foundAny = true;
                            foundHandle = new QuadHandle((uint)entryIdx, bestGeneration, context.Epoch);
                            foundBounds = bestBounds;
                            foundValue = context.Values[entryIdx];
                            foundDistance = 0f;
                            return true;
                        }
                    }
                }

                chunkIdx = link.Next;
            }

            int firstChild = node.FirstChildIndex;
            if (firstChild < 0)
            {
                continue;
            }

            if (firstChild > nodeLength - 4)
            {
                return false;
            }

            int candidateCount = 0;
            for (int offset = 0; offset < 4; offset++)
            {
                int childIdx = firstChild + offset;
                if (context.Nodes[childIdx].SubtreeCount > 0)
                {
                    TPlacement.GetChildBounds(
                        node.CenterX,
                        node.CenterY,
                        node.HalfX,
                        node.HalfY,
                        offset,
                        out float cMinX,
                        out float cMinY,
                        out float cMaxX,
                        out float cMaxY);
                    Aabb2D childBounds = new(cMinX, cMinY, cMaxX, cMaxY);
                    if (TryIntersectRayAabb(origin, invDirection, bestT, in childBounds, out float childT) &&
                        (found ? childT < bestT : childT <= bestT))
                    {
                        childBuf[candidateCount++] = new NodeCandidate { NodeIndex = childIdx, Metric = childT };
                    }
                }
            }

            if (candidateCount > 0)
            {
                if (sp + candidateCount > NodeStackCapacity)
                {
                    return false;
                }

                PushSortedDescending(stack, ref sp, childBuf, candidateCount);
            }
        }

        if (found)
        {
            foundAny = true;
            foundHandle = new QuadHandle((uint)bestEntryIdx, bestGeneration, context.Epoch);
            foundBounds = bestBounds;
            foundValue = context.Values[bestEntryIdx];
            foundDistance = bestT;
        }

        return true;
    }

    private NearestQueryResult<TValue> FindNearestCore(in Vec2 target)
    {
        if (Volatile.Read(ref _count) == 0)
        {
            return NearestQueryResult<TValue>.None();
        }

        int spinCount = 0;
        while (true)
        {
            long version = Volatile.Read(ref _state.Version);
            if ((version & 1L) == 0L)
            {
                QueryContext context = new(this);
                if (ExecuteNearest(ref context, in target, out NearestQueryResult<TValue> result) &&
                    version == Volatile.Read(ref _state.Version))
                {
                    return result;
                }
            }

            AdaptiveSpinBackoff.Advance(ref spinCount);
            if (spinCount > MaxSpinBeforeLock)
            {
                lock (_syncLock)
                {
                    ThrowIfDisposed();
                    QueryContext context = new(this);
                    if (!ExecuteNearest(ref context, in target, out NearestQueryResult<TValue> result))
                    {
                        ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent while locked.");
                    }

                    return result;
                }
            }
        }
    }

    private bool ExecuteNearest(ref QueryContext context, in Vec2 target, out NearestQueryResult<TValue> result)
    {
        result = NearestQueryResult<TValue>.None();
        float px = target.X;
        float py = target.Y;
        float bestDistSq = float.PositiveInfinity;
        bool found = false;
        int bestEntryIdx = -1;
        uint bestGeneration = 0;
        Aabb2D bestBounds = default;

        Span<NodeCandidate> stack = stackalloc NodeCandidate[NodeStackCapacity];
        Span<NodeCandidate> childBuf = stackalloc NodeCandidate[4];
        int sp = 0;
        stack[sp++] = new NodeCandidate { NodeIndex = 0, Metric = 0f };
        int nodeLength = context.Nodes.Length;

        bool use256 = Vector256.IsHardwareAccelerated;
        bool use128 = !use256 && Vector128.IsHardwareAccelerated;
        Vector256<float> q256Px = default;
        Vector256<float> q256Py = default;
        Vector256<float> q256Best = default;
        Vector128<float> q128Px = default;
        Vector128<float> q128Py = default;
        Vector128<float> q128Best = default;
        if (use256)
        {
            q256Px = Vector256.Create(px);
            q256Py = Vector256.Create(py);
            q256Best = Vector256.Create(bestDistSq);
        }
        else if (use128)
        {
            q128Px = Vector128.Create(px);
            q128Py = Vector128.Create(py);
            q128Best = Vector128.Create(bestDistSq);
        }

        while (sp > 0)
        {
            NodeCandidate current = stack[--sp];
            if (found ? current.Metric >= bestDistSq : current.Metric > bestDistSq)
            {
                continue;
            }

            int nodeIdx = current.NodeIndex;
            if ((uint)nodeIdx >= (uint)nodeLength || --context.Budget < 0)
            {
                return false;
            }

            QuadNode node = context.Nodes[nodeIdx];
            int chunkIdx = node.HeadChunk;
            while (chunkIdx >= 0)
            {
                if (--context.Budget < 0 || (uint)chunkIdx >= (uint)context.MaxChunk)
                {
                    return false;
                }

                ChunkLink link = context.ChunkLinks[chunkIdx];
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)LanesPerChunk)
                {
                    return false;
                }

                int boundsBase = chunkIdx << ChunkBoundsShift;
                uint mask = use256
                    ? ComputeDistanceMask256(context.ChunkBounds, boundsBase, count, q256Px, q256Py, q256Best)
                    : use128
                        ? ComputeDistanceMask128(context.ChunkBounds, boundsBase, count, q128Px, q128Py, q128Best)
                        : ComputeDistanceMaskScalar(context.ChunkBounds, boundsBase, count, px, py, bestDistSq);

                if (mask != 0)
                {
                    int laneBase = chunkIdx << ChunkLaneShift;
                    do
                    {
                        int lane = BitOperations.TrailingZeroCount(mask);
                        mask &= mask - 1u;
                        float minX = context.ChunkBounds[boundsBase + lane];
                        float minY = context.ChunkBounds[boundsBase + 8 + lane];
                        float maxX = context.ChunkBounds[boundsBase + 16 + lane];
                        float maxY = context.ChunkBounds[boundsBase + 24 + lane];
                        float d = PointToAabbDistanceSq(px, py, minX, minY, maxX, maxY);
                        if (!found || d < bestDistSq)
                        {
                            ulong packed = context.ChunkLanes[laneBase + lane];
                            int entryIdx = (int)(uint)packed;
                            if ((uint)entryIdx >= (uint)context.MaxEntry)
                            {
                                return false;
                            }

                            found = true;
                            bestDistSq = d;
                            bestEntryIdx = entryIdx;
                            bestGeneration = (uint)(packed >> 32);
                            bestBounds = new Aabb2D(minX, minY, maxX, maxY);
                            if (d == 0f)
                            {
                                result = NearestQueryResult<TValue>.Success(
                                    new QuadHandle((uint)entryIdx, bestGeneration, context.Epoch),
                                    in bestBounds,
                                    in context.Values[entryIdx],
                                    0f);
                                return true;
                            }

                            if (use256)
                            {
                                q256Best = Vector256.Create(bestDistSq);
                            }
                            else if (use128)
                            {
                                q128Best = Vector128.Create(bestDistSq);
                            }
                        }
                    }
                    while (mask != 0);
                }

                chunkIdx = link.Next;
            }

            int firstChild = node.FirstChildIndex;
            if (firstChild < 0)
            {
                continue;
            }

            if (firstChild > nodeLength - 4)
            {
                return false;
            }

            int candidateCount = 0;
            for (int offset = 0; offset < 4; offset++)
            {
                int childIdx = firstChild + offset;
                if (context.Nodes[childIdx].SubtreeCount > 0)
                {
                    TPlacement.GetChildBounds(
                        node.CenterX,
                        node.CenterY,
                        node.HalfX,
                        node.HalfY,
                        offset,
                        out float cMinX,
                        out float cMinY,
                        out float cMaxX,
                        out float cMaxY);
                    float d = PointToAabbDistanceSq(px, py, cMinX, cMinY, cMaxX, cMaxY);
                    if (found ? d < bestDistSq : d <= bestDistSq)
                    {
                        childBuf[candidateCount++] = new NodeCandidate { NodeIndex = childIdx, Metric = d };
                    }
                }
            }

            if (candidateCount > 0)
            {
                if (sp + candidateCount > NodeStackCapacity)
                {
                    return false;
                }

                PushSortedDescending(stack, ref sp, childBuf, candidateCount);
            }
        }

        if (found)
        {
            result = NearestQueryResult<TValue>.Success(
                new QuadHandle((uint)bestEntryIdx, bestGeneration, context.Epoch),
                in bestBounds,
                in context.Values[bestEntryIdx],
                bestDistSq);
        }

        return true;
    }
}

public readonly ref struct QuadOverlapEnumerable<TValue, TPlacement, TSplit>
    where TValue : unmanaged
    where TPlacement : struct, IQuadPlacementPolicy
    where TSplit : struct, IQuadSubdivisionPolicy
{
    private readonly QuadTree<TValue, TPlacement, TSplit> _tree;
    private readonly Aabb2D _region;

    internal QuadOverlapEnumerable(QuadTree<TValue, TPlacement, TSplit> tree, Aabb2D region)
    {
        _tree = tree;
        _region = region;
    }

    public QuadOverlapEnumerator<TValue, TPlacement, TSplit> GetEnumerator() => new(_tree, _region);
}

public ref struct QuadOverlapEnumerator<TValue, TPlacement, TSplit>
    where TValue : unmanaged
    where TPlacement : struct, IQuadPlacementPolicy
    where TSplit : struct, IQuadSubdivisionPolicy
{
    private const int StackCapacity = QuadTree<TValue, TPlacement, TSplit>.NodeStackCapacity;
    private const int BoundsShift = 5;
    private const int LaneShift = 3;
    private const int Lanes = 8;

    [InlineArray(StackCapacity)]
    private struct NodeStack
    {
        private int _element0;
    }

    private readonly QuadTree<TValue, TPlacement, TSplit> _tree;
    private readonly Aabb2D _region;
    private readonly QuadNode[] _nodes;
    private readonly float[] _chunkBounds;
    private readonly ulong[] _chunkLanes;
    private readonly ChunkLink[] _chunkLinks;
    private readonly TValue[] _values;
    private readonly ulong _epoch;
    private readonly int _maxChunk;
    private readonly int _maxEntry;
    private readonly long _capturedVersion;
    private NodeStack _nodeStack;
    private int _stackPtr;
    private int _pendingChunk;
    private int _currentChunk;
    private uint _mask;
    private QuadHit<TValue> _current;
    private bool _disposed;

    internal QuadOverlapEnumerator(QuadTree<TValue, TPlacement, TSplit> tree, Aabb2D region)
    {
        _tree = tree;
        _region = region;
        tree.CaptureEnumerationSnapshot(
            out _nodes,
            out _chunkBounds,
            out _chunkLanes,
            out _chunkLinks,
            out _values,
            out _epoch,
            out _capturedVersion);
        _maxChunk = Math.Min(
            _chunkLinks.Length,
            Math.Min(_chunkBounds.Length >> BoundsShift, _chunkLanes.Length >> LaneShift));
        _maxEntry = _values.Length;
        _nodeStack = default;
        _stackPtr = 0;
        _pendingChunk = -1;
        _currentChunk = -1;
        _mask = 0;
        _current = default;
        _disposed = false;
        if (tree.Count > 0)
        {
            _nodeStack[0] = 0;
            _stackPtr = 1;
        }
    }

    public readonly QuadHit<TValue> Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current;
    }

    public bool MoveNext()
    {
        if (_disposed)
        {
            return false;
        }

        _tree.EnsureEnumerationValid(_capturedVersion);

        if (_mask != 0)
        {
            int lane = BitOperations.TrailingZeroCount(_mask);
            _mask &= _mask - 1u;
            SetCurrent(lane);
            return true;
        }

        return MoveNextSlow();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _tree.ExitOperation();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool MoveNextSlow()
    {
        while (true)
        {
            while (_pendingChunk >= 0)
            {
                int chunkIdx = _pendingChunk;
                if ((uint)chunkIdx >= (uint)_maxChunk)
                {
                    ThrowInconsistent();
                }

                ChunkLink link = _chunkLinks[chunkIdx];
                _pendingChunk = link.Next;
                int count = link.Count;
                if ((uint)(count - 1) >= (uint)Lanes)
                {
                    ThrowInconsistent();
                }

                uint mask = QuadTree<TValue, TPlacement, TSplit>.ComputeOverlapMask(_chunkBounds, chunkIdx << BoundsShift, count, in _region);
                if (mask != 0)
                {
                    _currentChunk = chunkIdx;
                    int lane = BitOperations.TrailingZeroCount(mask);
                    _mask = mask & (mask - 1u);
                    SetCurrent(lane);
                    return true;
                }
            }

            if (_stackPtr == 0)
            {
                _current = default;
                return false;
            }

            int nodeIdx = _nodeStack[--_stackPtr];
            if ((uint)nodeIdx >= (uint)_nodes.Length)
            {
                ThrowInconsistent();
            }

            QuadNode node = _nodes[nodeIdx];
            _pendingChunk = node.HeadChunk;

            int firstChild = node.FirstChildIndex;
            if (firstChild >= 0 && (nodeIdx != 0 || TPlacement.CanRootChildrenOverlap(_tree.Bounds, in _region)))
            {
                if (firstChild > _nodes.Length - 4)
                {
                    ThrowInconsistent();
                }

                uint childMask = TPlacement.ComputeChildMask(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in _region);
                while (childMask != 0)
                {
                    int offset = BitOperations.TrailingZeroCount(childMask);
                    childMask &= childMask - 1u;
                    int childIdx = firstChild + offset;
                    if (_nodes[childIdx].SubtreeCount > 0)
                    {
                        if (_stackPtr >= StackCapacity)
                        {
                            ThrowInconsistent();
                        }

                        _nodeStack[_stackPtr++] = childIdx;
                    }
                }
            }
        }
    }

    private void SetCurrent(int lane)
    {
        int boundsBase = _currentChunk << BoundsShift;
        Aabb2D bounds = new(
            _chunkBounds[boundsBase + lane],
            _chunkBounds[boundsBase + 8 + lane],
            _chunkBounds[boundsBase + 16 + lane],
            _chunkBounds[boundsBase + 24 + lane]);
        ulong packed = _chunkLanes[(_currentChunk << LaneShift) + lane];
        int entryIdx = (int)(uint)packed;
        if ((uint)entryIdx >= (uint)_maxEntry)
        {
            ThrowInconsistent();
        }

        _current = new QuadHit<TValue>(
            new QuadHandle((uint)entryIdx, (uint)(packed >> 32), _epoch),
            bounds,
            _values[entryIdx]);
    }

    private static void ThrowInconsistent() =>
        ThrowHelper.ThrowInvalidOperation("QuadTree storage was inconsistent during enumeration.");
}
