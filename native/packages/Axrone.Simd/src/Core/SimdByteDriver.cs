namespace Axrone.Simd;

using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

/// <summary>
/// Byte-span driver: search, count, equality, xor checksum and popcount over
/// the 512/256/128-bit tiers with scalar tails. Tier selection is the
/// conjunction of the compile-time width policy and the active
/// <see cref="SimdRuntime"/> capabilities, matching <see cref="SimdVectorDriver"/>.
/// Popcount uses a nibble LUT on the 128-bit tier (SSSE3 shuffle or NEON
/// popcount) and a 64-bit scalar chunk path everywhere else.
/// </summary>
internal static class SimdByteDriver
{
    private static readonly Vector128<byte> s_popCountLut128 = Vector128.Create(
        (byte)0, 1, 1, 2, 1, 2, 2, 3,
        1, 2, 2, 3, 2, 3, 3, 4);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use512<TWidth>() where TWidth : struct, ISimdWidthPolicy
        => TWidth.AllowVector512 && SimdRuntime.IsSupported(SimdFeature.Vector512HardwareAccelerated) && Vector512<byte>.IsSupported;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use256<TWidth>() where TWidth : struct, ISimdWidthPolicy
        => TWidth.AllowVector256 && SimdRuntime.IsSupported(SimdFeature.Vector256HardwareAccelerated) && Vector256<byte>.IsSupported;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use128<TWidth>() where TWidth : struct, ISimdWidthPolicy
        => TWidth.AllowVector128 && SimdRuntime.IsSupported(SimdFeature.Vector128HardwareAccelerated) && Vector128<byte>.IsSupported;

    public static int IndexOfByte<TWidth>(ReadOnlySpan<byte> source, byte value)
        where TWidth : struct, ISimdWidthPolicy
    {
        nuint len = (nuint)source.Length;
        if (len == 0)
            return -1;

        ref byte srcRef = ref MemoryMarshal.GetReference(source);
        nuint i = 0;

        if (Use512<TWidth>() && len >= 64)
        {
            Vector512<byte> target = Vector512.Create(value);
            for (; i + 64 <= len; i += 64)
            {
                ulong mask = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)i + BitOperations.TrailingZeroCount(mask);
            }
        }

        if (Use256<TWidth>() && i + 32 <= len)
        {
            Vector256<byte> target = Vector256.Create(value);
            for (; i + 32 <= len; i += 32)
            {
                uint mask = Vector256.Equals(Vector256.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)i + BitOperations.TrailingZeroCount(mask);
            }
        }

        if (Use128<TWidth>() && i + 16 <= len)
        {
            Vector128<byte> target = Vector128.Create(value);
            for (; i + 16 <= len; i += 16)
            {
                uint mask = Vector128.Equals(Vector128.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)i + BitOperations.TrailingZeroCount(mask);
            }
        }

        for (; i < len; i++)
        {
            if (Unsafe.Add(ref srcRef, i) == value)
                return (int)i;
        }

        return -1;
    }

    public static int LastIndexOfByte<TWidth>(ReadOnlySpan<byte> source, byte value)
        where TWidth : struct, ISimdWidthPolicy
    {
        nuint remaining = (nuint)source.Length;
        if (remaining == 0)
            return -1;

        ref byte srcRef = ref MemoryMarshal.GetReference(source);

        if (Use512<TWidth>() && remaining >= 64)
        {
            Vector512<byte> target = Vector512.Create(value);
            while (remaining >= 64)
            {
                remaining -= 64;
                ulong mask = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, remaining), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)remaining + (63 - BitOperations.LeadingZeroCount(mask));
            }
        }

        if (Use256<TWidth>() && remaining >= 32)
        {
            Vector256<byte> target = Vector256.Create(value);
            while (remaining >= 32)
            {
                remaining -= 32;
                uint mask = Vector256.Equals(Vector256.LoadUnsafe(ref srcRef, remaining), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)remaining + (31 - BitOperations.LeadingZeroCount(mask));
            }
        }

        if (Use128<TWidth>() && remaining >= 16)
        {
            Vector128<byte> target = Vector128.Create(value);
            while (remaining >= 16)
            {
                remaining -= 16;
                uint mask = Vector128.Equals(Vector128.LoadUnsafe(ref srcRef, remaining), target).ExtractMostSignificantBits();
                if (mask != 0)
                    return (int)remaining + (31 - BitOperations.LeadingZeroCount(mask));
            }
        }

        while (remaining > 0)
        {
            remaining--;
            if (Unsafe.Add(ref srcRef, remaining) == value)
                return (int)remaining;
        }

        return -1;
    }

    public static int CountByte<TWidth>(ReadOnlySpan<byte> source, byte value)
        where TWidth : struct, ISimdWidthPolicy
    {
        nuint len = (nuint)source.Length;
        if (len == 0)
            return 0;

        ref byte srcRef = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        int total = 0;

        if (Use512<TWidth>() && len >= 64)
        {
            Vector512<byte> target = Vector512.Create(value);
            for (; i + 256 <= len; i += 256)
            {
                ulong m0 = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits();
                ulong m1 = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i + 64), target).ExtractMostSignificantBits();
                ulong m2 = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i + 128), target).ExtractMostSignificantBits();
                ulong m3 = Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i + 192), target).ExtractMostSignificantBits();
                total += BitOperations.PopCount(m0) + BitOperations.PopCount(m1) + BitOperations.PopCount(m2) + BitOperations.PopCount(m3);
            }

            for (; i + 64 <= len; i += 64)
                total += BitOperations.PopCount(Vector512.Equals(Vector512.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits());
        }

        if (Use256<TWidth>() && i + 32 <= len)
        {
            Vector256<byte> target = Vector256.Create(value);
            for (; i + 32 <= len; i += 32)
                total += BitOperations.PopCount(Vector256.Equals(Vector256.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits());
        }

        if (Use128<TWidth>() && i + 16 <= len)
        {
            Vector128<byte> target = Vector128.Create(value);
            for (; i + 16 <= len; i += 16)
                total += BitOperations.PopCount(Vector128.Equals(Vector128.LoadUnsafe(ref srcRef, i), target).ExtractMostSignificantBits());
        }

        for (; i < len; i++)
        {
            if (Unsafe.Add(ref srcRef, i) == value)
                total++;
        }

        return total;
    }

    public static bool EqualsBytes<TWidth>(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
        where TWidth : struct, ISimdWidthPolicy
    {
        if (left.Length != right.Length)
            return false;

        nuint len = (nuint)left.Length;
        if (len == 0)
            return true;

        ref byte lRef = ref MemoryMarshal.GetReference(left);
        ref byte rRef = ref MemoryMarshal.GetReference(right);
        if (Unsafe.AreSame(ref lRef, ref rRef))
            return true;

        nuint i = 0;

        if (Use512<TWidth>() && len >= 64)
        {
            for (; i + 64 <= len; i += 64)
            {
                if (!Vector512.EqualsAll(Vector512.LoadUnsafe(ref lRef, i), Vector512.LoadUnsafe(ref rRef, i)))
                    return false;
            }
        }

        if (Use256<TWidth>() && i + 32 <= len)
        {
            for (; i + 32 <= len; i += 32)
            {
                if (!Vector256.EqualsAll(Vector256.LoadUnsafe(ref lRef, i), Vector256.LoadUnsafe(ref rRef, i)))
                    return false;
            }
        }

        if (Use128<TWidth>() && i + 16 <= len)
        {
            for (; i + 16 <= len; i += 16)
            {
                if (!Vector128.EqualsAll(Vector128.LoadUnsafe(ref lRef, i), Vector128.LoadUnsafe(ref rRef, i)))
                    return false;
            }
        }

        for (; i + 8 <= len; i += 8)
        {
            if (Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref lRef, i)) != Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref rRef, i)))
                return false;
        }

        for (; i < len; i++)
        {
            if (Unsafe.Add(ref lRef, i) != Unsafe.Add(ref rRef, i))
                return false;
        }

        return true;
    }

    public static byte XorChecksum<TWidth>(ReadOnlySpan<byte> source)
        where TWidth : struct, ISimdWidthPolicy
    {
        nuint len = (nuint)source.Length;
        if (len == 0)
            return 0;

        ref byte srcRef = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        byte xorAcc = 0;

        if (Use512<TWidth>() && len >= 64)
        {
            Vector512<byte> acc = Vector512<byte>.Zero;
            for (; i + 64 <= len; i += 64)
                acc ^= Vector512.LoadUnsafe(ref srcRef, i);
            xorAcc ^= FoldXor256(acc.GetLower() ^ acc.GetUpper());
        }

        if (Use256<TWidth>() && i + 32 <= len)
        {
            Vector256<byte> acc = Vector256<byte>.Zero;
            for (; i + 32 <= len; i += 32)
                acc ^= Vector256.LoadUnsafe(ref srcRef, i);
            xorAcc ^= FoldXor256(acc);
        }

        if (Use128<TWidth>() && i + 16 <= len)
        {
            Vector128<byte> acc = Vector128<byte>.Zero;
            for (; i + 16 <= len; i += 16)
                acc ^= Vector128.LoadUnsafe(ref srcRef, i);
            xorAcc ^= FoldXor128(acc);
        }

        for (; i < len; i++)
            xorAcc ^= Unsafe.Add(ref srcRef, i);

        return xorAcc;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte FoldXor256(Vector256<byte> v) => FoldXor128(v.GetLower() ^ v.GetUpper());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte FoldXor128(Vector128<byte> v)
    {
        ulong u = v.AsUInt64().GetElement(0) ^ v.AsUInt64().GetElement(1);
        uint u32 = (uint)u ^ (uint)(u >> 32);
        ushort u16 = (ushort)(u32 ^ (u32 >> 16));
        return (byte)(u16 ^ (u16 >> 8));
    }

    /// <summary>
    /// Total set bits. The 128-bit tier uses a nibble LUT (NEON popcount where
    /// available, SSSE3 shuffle otherwise); all other widths fall through to
    /// 64-bit POPCNT chunks, which is the same instruction throughput class
    /// without the shuffle overhead on wide registers.
    /// </summary>
    public static long PopCountBytes<TWidth>(ReadOnlySpan<byte> source)
        where TWidth : struct, ISimdWidthPolicy
    {
        nuint len = (nuint)source.Length;
        if (len == 0)
            return 0;

        ref byte srcRef = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        long total = 0;

        if (Use128<TWidth>() && len >= 16)
        {
            if (AdvSimd.Arm64.IsSupported)
            {
                Vector128<byte> inner = Vector128<byte>.Zero;
                int chunks = 0;
                for (; i + 16 <= len; i += 16)
                {
                    inner += AdvSimd.PopCount(Vector128.LoadUnsafe(ref srcRef, i));
                    chunks++;
                    if (chunks == 15)
                    {
                        // Byte lanes hold at most 8*15=120 bits before widening.
                        for (int lane = 0; lane < Vector128<byte>.Count; lane++)
                            total += inner.GetElement(lane);
                        inner = Vector128<byte>.Zero;
                        chunks = 0;
                    }
                }

                if (chunks > 0)
                {
                    for (int lane = 0; lane < Vector128<byte>.Count; lane++)
                        total += inner.GetElement(lane);
                }
            }
            else if (Ssse3.IsSupported && Sse2.IsSupported)
            {
                Vector128<byte> maskLow = Vector128.Create((byte)0x0F);
                Vector128<byte> lut = s_popCountLut128;
                Vector128<byte> inner = Vector128<byte>.Zero;
                int chunks = 0;
                for (; i + 16 <= len; i += 16)
                {
                    Vector128<byte> v = Vector128.LoadUnsafe(ref srcRef, i);
                    Vector128<byte> lo = Ssse3.Shuffle(lut, v & maskLow);
                    Vector128<byte> hi = Ssse3.Shuffle(lut, (v.AsUInt16() >>> 4).AsByte() & maskLow);
                    inner += lo + hi;
                    chunks++;
                    if (chunks == 15)
                    {
                        // Byte lanes hold at most 8*15=120 bits before widening.
                        Vector128<ushort> sums = Sse2.SumAbsoluteDifferences(inner, Vector128<byte>.Zero);
                        for (int lane = 0; lane < Vector128<ushort>.Count; lane++)
                            total += sums.GetElement(lane);
                        inner = Vector128<byte>.Zero;
                        chunks = 0;
                    }
                }

                if (chunks > 0)
                {
                    Vector128<ushort> sums = Sse2.SumAbsoluteDifferences(inner, Vector128<byte>.Zero);
                    for (int lane = 0; lane < Vector128<ushort>.Count; lane++)
                        total += sums.GetElement(lane);
                }
            }
        }

        for (; i + 8 <= len; i += 8)
            total += BitOperations.PopCount(Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref srcRef, i)));

        for (; i < len; i++)
            total += BitOperations.PopCount((uint)Unsafe.Add(ref srcRef, i));

        return total;
    }
}
