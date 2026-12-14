namespace Axrone.Simd;

using Axrone.Utility.Alignment;

/// <summary>
/// Checked alignment arithmetic and alias analysis shared by the vector
/// driver and the SoA substrate. All formulas are branch-light and allocation-free.
/// </summary>
internal static unsafe class SimdMemoryAbi
{
    /// <summary>Maximum slab alignment honoured by the substrate.</summary>
    internal const nuint MaxAlignment = 64;

    /// <summary>Default scratch slab size in bytes.</summary>
    internal const nuint DefaultSlabBytes = 64 * 1024;

    /// <summary>Hard allocation ceiling (1 GiB).</summary>
    internal const nuint MaxAllocationBytes = (nuint)(1024UL * 1024UL * 1024UL);

    /// <summary>
    /// Exact natural alignment of <typeparamref name="T"/>. Delegates to the
    /// single probe implementation in <see cref="MemoryAligner"/> (Utility is
    /// the DAG leaf both packages build on, so the probe lives there once).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static nuint AlignOf<T>() where T : unmanaged
        => MemoryAligner.GetNaturalAlignment<T>().Value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAligned(void* ptr, nuint alignment)
    {
        Debug.Assert(BitOperations.IsPow2((ulong)alignment));
        return ((nuint)ptr & (alignment - 1)) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static nuint PaddingFor(void* ptr, nuint alignment)
    {
        Debug.Assert(BitOperations.IsPow2((ulong)alignment));
        return unchecked(0 - (nuint)ptr) & (alignment - 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryAlignUp(nuint value, nuint alignment, out nuint aligned)
    {
        Debug.Assert(BitOperations.IsPow2((ulong)alignment));
        nuint mask = alignment - 1;
        if (value > nuint.MaxValue - mask)
        {
            aligned = 0;
            return false;
        }

        aligned = (value + mask) & ~mask;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryMultiply(nuint a, nuint b, out nuint product)
    {
        if (a != 0 && b > nuint.MaxValue / a)
        {
            product = 0;
            return false;
        }

        product = a * b;
        return true;
    }

    /// <summary>
    /// Returns true when a forward element-wise copy from <paramref name="source"/>
    /// to <paramref name="destination"/> cannot read a cell after overwriting it:
    /// either the destination starts at or before the source, or it starts at or
    /// after the end of the source range.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsForwardAliasSafe<T>(ref T source, ref T destination, nuint elementCount) where T : unmanaged
    {
        if (elementCount <= 1)
            return true;

        nuint byteLength = elementCount * (nuint)sizeof(T);
        nuint forwardOffset = (nuint)Unsafe.ByteOffset(ref source, ref destination);
        return unchecked(forwardOffset - 1) >= (byteLength - 1);
    }

    /// <summary>Pointer form of <see cref="IsForwardAliasSafe{T}(ref T, ref T, nuint)"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsForwardAliasSafe<T>(T* source, T* destination, nuint elementCount) where T : unmanaged
    {
        if (elementCount <= 1)
            return true;

        nuint byteLength = elementCount * (nuint)sizeof(T);
        nuint forwardOffset = unchecked((nuint)destination - (nuint)source);
        return unchecked(forwardOffset - 1) >= (byteLength - 1);
    }
}
