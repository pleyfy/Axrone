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
