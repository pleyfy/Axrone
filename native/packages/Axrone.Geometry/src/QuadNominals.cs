namespace Axrone.Geometry;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct QuadHandle(uint Index, uint Generation, ulong Epoch)
{
    public static QuadHandle Invalid => default;

    public bool IsValid
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Epoch != 0;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct QuadHit<TValue>(QuadHandle Handle, Aabb2D Bounds, TValue Value)
    where TValue : unmanaged;

public enum NearestResultKind : byte
{
    Empty = 0,
    Found = 1,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct NearestQueryResult<TValue>
    where TValue : unmanaged
{
    public NearestResultKind Kind { get; }

    public QuadHandle Handle { get; }

    public Aabb2D Bounds { get; }

    public TValue Value { get; }

    public float DistanceSquared { get; }

    public bool IsFound
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Kind == NearestResultKind.Found;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static NearestQueryResult<TValue> None() =>
        new(NearestResultKind.Empty, QuadHandle.Invalid, default, default, float.PositiveInfinity);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static NearestQueryResult<TValue> Success(QuadHandle handle, in Aabb2D bounds, in TValue value, float distanceSquared) =>
        new(NearestResultKind.Found, handle, bounds, value, distanceSquared);

    private NearestQueryResult(NearestResultKind kind, QuadHandle handle, Aabb2D bounds, TValue value, float distanceSquared)
    {
        Kind = kind;
        Handle = handle;
        Bounds = bounds;
        Value = value;
        DistanceSquared = distanceSquared;
    }
}
