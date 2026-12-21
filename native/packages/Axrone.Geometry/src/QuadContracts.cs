namespace Axrone.Geometry;

public interface IQuadVisitor<TValue>
    where TValue : unmanaged
{
    bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value);

    void Reset();
}

public interface IQuadRayVisitor<TValue>
    where TValue : unmanaged
{
    bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value, float distance);

    void Reset();
}

public interface IQuadReader<TValue>
    where TValue : unmanaged
{
    int Count { get; }

    Aabb2D Bounds { get; }

    bool IsEmpty { get; }

    bool IsAlive(QuadHandle handle);

    bool TryGetBounds(QuadHandle handle, out Aabb2D bounds);

    bool TryGetValue(QuadHandle handle, out TValue value);

    int QueryOverlaps<TVisitor>(in Aabb2D region, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct;

    int QueryContains<TVisitor>(in Aabb2D region, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct;

    int QueryPoint<TVisitor>(float x, float y, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct;

    int QueryCircle<TVisitor>(float centerX, float centerY, float radius, ref TVisitor visitor)
        where TVisitor : struct, IQuadVisitor<TValue>, allows ref struct;

    int QueryRaycast<TVisitor>(in Ray2D ray, float maxDistance, ref TVisitor visitor)
        where TVisitor : struct, IQuadRayVisitor<TValue>, allows ref struct;

    bool TryRaycastFirst(in Ray2D ray, float maxDistance, out QuadHandle handle, out Aabb2D bounds, out TValue value, out float distance);

    NearestQueryResult<TValue> FindNearest(in Vec2 target);

    bool FindNearest(in Vec2 target, out QuadHit<TValue> hit, out float distanceSquared);

    int CountOverlaps(in Aabb2D region);

    bool AnyOverlap(in Aabb2D region);

    int CollectOverlaps(in Aabb2D region, Span<QuadHandle> destination);
}

public interface IQuadWriter<TValue>
    where TValue : unmanaged
{
    QuadHandle Insert(in Aabb2D bounds, in TValue value);

    bool TryInsert(in Aabb2D bounds, in TValue value, out QuadHandle handle);

    bool Remove(QuadHandle handle);

    bool Update(QuadHandle handle, in Aabb2D newBounds);

    bool Update(QuadHandle handle, in Aabb2D newBounds, in TValue newValue);

    bool TryUpdateValue(QuadHandle handle, in TValue value);

    void Clear();
}

public interface IQuadIndex<TValue> : IQuadReader<TValue>, IQuadWriter<TValue>, IDisposable
    where TValue : unmanaged
{
}

public ref struct SpanBufferVisitor<TValue> : IQuadVisitor<TValue>
    where TValue : unmanaged
{
    private readonly Span<TValue> _destination;

    public SpanBufferVisitor(Span<TValue> destination)
    {
        _destination = destination;
        Count = 0;
    }

    public int Count { get; private set; }

    public bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value)
    {
        if ((uint)Count < (uint)_destination.Length)
        {
            _destination[Count++] = value;
            return true;
        }

        return false;
    }

    public void Reset() => Count = 0;
}

public ref struct HitSpanVisitor<TValue> : IQuadVisitor<TValue>
    where TValue : unmanaged
{
    private readonly Span<QuadHit<TValue>> _destination;

    public HitSpanVisitor(Span<QuadHit<TValue>> destination)
    {
        _destination = destination;
        Count = 0;
    }

    public int Count { get; private set; }

    public bool Visit(QuadHandle handle, in Aabb2D bounds, in TValue value)
    {
        if ((uint)Count < (uint)_destination.Length)
        {
            _destination[Count++] = new QuadHit<TValue>(handle, bounds, value);
            return true;
        }

        return false;
    }

    public void Reset() => Count = 0;
}

internal interface IQuadRegionFilter
{
    static abstract bool Accept(in Aabb2D region, in Aabb2D item);
}

internal readonly struct QuadOverlapFilter : IQuadRegionFilter
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Accept(in Aabb2D region, in Aabb2D item) => region.Overlaps(in item);
}

internal readonly struct QuadContainsFilter : IQuadRegionFilter
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Accept(in Aabb2D region, in Aabb2D item) => region.Contains(in item);
}
