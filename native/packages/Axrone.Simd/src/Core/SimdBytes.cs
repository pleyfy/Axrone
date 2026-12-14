namespace Axrone.Simd;

/// <summary>
/// Public byte-span operations backed by <see cref="SimdByteDriver"/> with the
/// widest width policy the active <see cref="SimdRuntime"/> capabilities allow.
/// </summary>
public static class SimdBytes
{
    /// <summary>Returns the zero-based index of the first occurrence of <paramref name="value"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int IndexOf(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.IndexOfByte<MaxWidthPolicy>(source, value);

    /// <summary>Returns the zero-based index of the last occurrence of <paramref name="value"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int LastIndexOf(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.LastIndexOfByte<MaxWidthPolicy>(source, value);

    /// <summary>Counts occurrences of <paramref name="value"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int Count(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.CountByte<MaxWidthPolicy>(source, value);

    /// <summary>Compares two byte spans for equality.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool Equals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
        => SimdByteDriver.EqualsBytes<MaxWidthPolicy>(left, right);

    /// <summary>Computes the xor of all bytes (order-independent checksum).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static byte XorChecksum(ReadOnlySpan<byte> source)
        => SimdByteDriver.XorChecksum<MaxWidthPolicy>(source);

    /// <summary>Counts all set bits in the span.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static long PopCount(ReadOnlySpan<byte> source)
        => SimdByteDriver.PopCountBytes<MaxWidthPolicy>(source);
}
