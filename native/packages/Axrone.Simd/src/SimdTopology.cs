namespace Axrone.Simd;

using System.Buffers.Text;
using System.Globalization;

/// <summary>SIMD register width. Only real hardware widths (and the zero sentinel) are valid.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 2)]
public readonly record struct SimdRegisterWidth : IComparable<SimdRegisterWidth>
{
    /// <summary>Width in bits.</summary>
    public readonly ushort BitWidth;

    /// <summary>Creates a width; rejects anything but 0, 64, 128, 256, or 512.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public SimdRegisterWidth(ushort bitWidth)
    {
        if (bitWidth is not (0 or 64 or 128 or 256 or 512))
        {
            SimdThrowHelper.ThrowInvalidRegisterWidth(bitWidth);
        }

        BitWidth = bitWidth;
    }

    /// <summary>No vector registers.</summary>
    public static SimdRegisterWidth None => default;

    /// <summary>64-bit registers.</summary>
    public static SimdRegisterWidth Bits64 => new(64);

    /// <summary>128-bit registers.</summary>
    public static SimdRegisterWidth Bits128 => new(128);

    /// <summary>256-bit registers.</summary>
    public static SimdRegisterWidth Bits256 => new(256);

    /// <summary>512-bit registers.</summary>
    public static SimdRegisterWidth Bits512 => new(512);

    /// <summary>Width in bytes.</summary>
    public byte ByteWidth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => (byte)(BitWidth >>> 3);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public int CompareTo(SimdRegisterWidth other) => BitWidth.CompareTo(other.BitWidth);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator <(SimdRegisterWidth left, SimdRegisterWidth right) => left.BitWidth < right.BitWidth;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator <=(SimdRegisterWidth left, SimdRegisterWidth right) => left.BitWidth <= right.BitWidth;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator >(SimdRegisterWidth left, SimdRegisterWidth right) => left.BitWidth > right.BitWidth;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator >=(SimdRegisterWidth left, SimdRegisterWidth right) => left.BitWidth >= right.BitWidth;
}

/// <summary>Preferred memory alignment boundary for vector loads and stores.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 2)]
public readonly record struct SimdAlignment
{
    /// <summary>Boundary in bytes; always a power of two.</summary>
    public readonly ushort BoundaryBytes;

    /// <summary>Creates an alignment; rejects zero and non-powers of two.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public SimdAlignment(ushort boundaryBytes)
    {
        if (boundaryBytes == 0 || !BitOperations.IsPow2(boundaryBytes))
        {
            SimdThrowHelper.ThrowInvalidAlignment(boundaryBytes);
        }

        BoundaryBytes = boundaryBytes;
    }

    /// <summary>No alignment requirement (one byte).</summary>
    public static SimdAlignment None => new(1);

    /// <summary>16-byte alignment for 128-bit vectors.</summary>
    public static SimdAlignment Byte16 => new(16);

    /// <summary>32-byte alignment for 256-bit vectors.</summary>
    public static SimdAlignment Byte32 => new(32);

    /// <summary>64-byte alignment for 512-bit vectors.</summary>
    public static SimdAlignment Byte64 => new(64);

    /// <summary>Checks an address against the boundary.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool IsAligned(nuint address) => (address & (nuint)(BoundaryBytes - 1)) == 0;

    /// <summary>Checks a pointer against the boundary.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public unsafe bool IsAligned(void* address) => IsAligned((nuint)address);
}

/// <summary>256-bit feature set: four 64-bit partitions keyed by <see cref="SimdFeature"/> value.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly struct FeatureBitmask256 : IEquatable<FeatureBitmask256>
{
    /// <summary>x86 features (values 0..63).</summary>
    public readonly ulong Partition0;

    /// <summary>ARM features (values 64..127).</summary>
    public readonly ulong Partition1;

    /// <summary>Other ISAs (values 128..191).</summary>
    public readonly ulong Partition2;

    /// <summary>Portable acceleration flags (values 192..255).</summary>
    public readonly ulong Partition3;

    /// <summary>Empty set.</summary>
    public static FeatureBitmask256 Empty => default;

    /// <summary>x86-64 psABI level 1 (SSE2 baseline).</summary>
    public static FeatureBitmask256 X86_64_V1 { get; } =
        Create(SimdFeature.X86Base) | Create(SimdFeature.X86Base64) |
        Create(SimdFeature.Sse) | Create(SimdFeature.Sse2);

    /// <summary>x86-64 psABI level 2 (SSE3 + SSSE3 + SSE4.1/4.2 + POPCNT).</summary>
    public static FeatureBitmask256 X86_64_V2 { get; } =
        X86_64_V1 |
        Create(SimdFeature.Sse3) | Create(SimdFeature.Ssse3) |
        Create(SimdFeature.Sse41) | Create(SimdFeature.Sse42) |
        Create(SimdFeature.Popcnt) | Create(SimdFeature.Popcnt64);

    /// <summary>x86-64 psABI level 3 (AVX2 + BMI/FMA/LZCNT family).</summary>
    public static FeatureBitmask256 X86_64_V3 { get; } =
        X86_64_V2 |
        Create(SimdFeature.Avx) | Create(SimdFeature.Avx2) | Create(SimdFeature.Fma) |
        Create(SimdFeature.Bmi1) | Create(SimdFeature.Bmi1_64) |
        Create(SimdFeature.Bmi2) | Create(SimdFeature.Bmi2_64) |
        Create(SimdFeature.Lzcnt) | Create(SimdFeature.Lzcnt64);

    /// <summary>x86-64 psABI level 4 (AVX-512 foundation + VL forms).</summary>
    public static FeatureBitmask256 X86_64_V4 { get; } =
        X86_64_V3 |
        Create(SimdFeature.Avx512F) | Create(SimdFeature.Avx512FVL) |
        Create(SimdFeature.Avx512BW) | Create(SimdFeature.Avx512BWVL) |
        Create(SimdFeature.Avx512CD) | Create(SimdFeature.Avx512CDVL) |
        Create(SimdFeature.Avx512DQ) | Create(SimdFeature.Avx512DQVL);

    /// <summary>AVX10.1 requirement set (level 3 plus AVX10.1).</summary>
    public static FeatureBitmask256 Avx10_V1 { get; } =
        X86_64_V3 | Create(SimdFeature.Avx10v1);

    /// <summary>AVX10.2 requirement set (AVX10.1 plus AVX10.2).</summary>
    public static FeatureBitmask256 Avx10_V2 { get; } =
        Avx10_V1 | Create(SimdFeature.Avx10v2);

    /// <summary>Creates a mask from raw partitions.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public FeatureBitmask256(ulong p0, ulong p1, ulong p2, ulong p3)
    {
        Partition0 = p0;
        Partition1 = p1;
        Partition2 = p2;
        Partition3 = p3;
    }

    /// <summary>Creates a single-feature mask.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 Create(SimdFeature feature)
    {
        byte index = (byte)feature;
        nuint partition = (nuint)(index >>> 6);
        ulong mask = 1UL << (index & 63);

        return partition switch
        {
            0 => new FeatureBitmask256(mask, 0UL, 0UL, 0UL),
            1 => new FeatureBitmask256(0UL, mask, 0UL, 0UL),
            2 => new FeatureBitmask256(0UL, 0UL, mask, 0UL),
            3 => new FeatureBitmask256(0UL, 0UL, 0UL, mask),
            _ => default,
        };
    }

    /// <summary>Returns a copy with the feature set.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public FeatureBitmask256 Set(SimdFeature feature)
    {
        byte index = (byte)feature;
        nuint partition = (nuint)(index >>> 6);
        ulong mask = 1UL << (index & 63);

        return partition switch
        {
            0 => new FeatureBitmask256(Partition0 | mask, Partition1, Partition2, Partition3),
            1 => new FeatureBitmask256(Partition0, Partition1 | mask, Partition2, Partition3),
            2 => new FeatureBitmask256(Partition0, Partition1, Partition2 | mask, Partition3),
            3 => new FeatureBitmask256(Partition0, Partition1, Partition2, Partition3 | mask),
            _ => this,
        };
    }

    /// <summary>Tests a single feature.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool Contains(SimdFeature feature)
    {
        byte index = (byte)feature;
        nuint partition = (nuint)(index >>> 6);
        ulong mask = 1UL << (index & 63);

        ulong value = partition switch
        {
            0 => Partition0,
            1 => Partition1,
            2 => Partition2,
            3 => Partition3,
            _ => 0UL,
        };

        return (value & mask) != 0UL;
    }

    /// <summary>Tests that every masked feature is present.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool ContainsAll(FeatureBitmask256 mask)
    {
        return ((Partition0 & mask.Partition0) == mask.Partition0) &&
               ((Partition1 & mask.Partition1) == mask.Partition1) &&
               ((Partition2 & mask.Partition2) == mask.Partition2) &&
               ((Partition3 & mask.Partition3) == mask.Partition3);
    }

    /// <summary>Tests that at least one masked feature is present.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool ContainsAny(FeatureBitmask256 mask)
    {
        return (((Partition0 & mask.Partition0) |
                 (Partition1 & mask.Partition1) |
                 (Partition2 & mask.Partition2) |
                 (Partition3 & mask.Partition3)) != 0UL);
    }

    /// <summary>Counts set features.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public int PopCount()
    {
        return BitOperations.PopCount(Partition0) +
               BitOperations.PopCount(Partition1) +
               BitOperations.PopCount(Partition2) +
               BitOperations.PopCount(Partition3);
    }

    /// <summary>Whether no feature is set.</summary>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => (Partition0 | Partition1 | Partition2 | Partition3) == 0UL;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool Equals(FeatureBitmask256 other)
    {
        return Partition0 == other.Partition0 &&
               Partition1 == other.Partition1 &&
               Partition2 == other.Partition2 &&
               Partition3 == other.Partition3;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FeatureBitmask256 other && Equals(other);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public override int GetHashCode() => HashCode.Combine(Partition0, Partition1, Partition2, Partition3);

    /// <summary>Union of two masks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 BitwiseOr(FeatureBitmask256 left, FeatureBitmask256 right) => left | right;

    /// <summary>Intersection of two masks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 BitwiseAnd(FeatureBitmask256 left, FeatureBitmask256 right) => left & right;

    /// <summary>Symmetric difference of two masks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 Xor(FeatureBitmask256 left, FeatureBitmask256 right) => left ^ right;

    /// <summary>Complement of a mask.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 OnesComplement(FeatureBitmask256 mask) => ~mask;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator ==(FeatureBitmask256 left, FeatureBitmask256 right) => left.Equals(right);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool operator !=(FeatureBitmask256 left, FeatureBitmask256 right) => !left.Equals(right);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 operator |(FeatureBitmask256 left, FeatureBitmask256 right) =>
        new(left.Partition0 | right.Partition0,
            left.Partition1 | right.Partition1,
            left.Partition2 | right.Partition2,
            left.Partition3 | right.Partition3);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 operator &(FeatureBitmask256 left, FeatureBitmask256 right) =>
        new(left.Partition0 & right.Partition0,
            left.Partition1 & right.Partition1,
            left.Partition2 & right.Partition2,
            left.Partition3 & right.Partition3);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 operator ^(FeatureBitmask256 left, FeatureBitmask256 right) =>
        new(left.Partition0 ^ right.Partition0,
            left.Partition1 ^ right.Partition1,
            left.Partition2 ^ right.Partition2,
            left.Partition3 ^ right.Partition3);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static FeatureBitmask256 operator ~(FeatureBitmask256 mask) =>
        new(~mask.Partition0, ~mask.Partition1, ~mask.Partition2, ~mask.Partition3);

    private static readonly SimdFeature[] s_allFeatures =
    [
        SimdFeature.Sse, SimdFeature.Sse2, SimdFeature.Sse3, SimdFeature.Ssse3,
        SimdFeature.Sse41, SimdFeature.Sse42, SimdFeature.Avx, SimdFeature.Avx2,
        SimdFeature.Fma, SimdFeature.Bmi1, SimdFeature.Bmi2, SimdFeature.Popcnt,
        SimdFeature.Lzcnt, SimdFeature.Aes, SimdFeature.Pclmulqdq,
        SimdFeature.Avx512F, SimdFeature.Avx512BW, SimdFeature.Avx512CD, SimdFeature.Avx512DQ,
        SimdFeature.Avx512VL, SimdFeature.Avx512Vbmi, SimdFeature.Avx512Vbmi2, SimdFeature.Avx512Vnni,
        SimdFeature.Avx512Bitalg, SimdFeature.Avx512Vpopcntdq, SimdFeature.Avx512Fp16, SimdFeature.Avx512Bf16,
        SimdFeature.Avx512Vp2Intersect, SimdFeature.AvxIfma, SimdFeature.AvxVnni,
        SimdFeature.AvxVnniInt8, SimdFeature.AvxVnniInt16, SimdFeature.Gfni, SimdFeature.Vpclmulqdq,
        SimdFeature.X86Serialize, SimdFeature.X86Base, SimdFeature.Avx10v1, SimdFeature.Avx10v2,
        SimdFeature.Avx512FVL, SimdFeature.Avx512CDVL, SimdFeature.Avx512BWVL, SimdFeature.Avx512DQVL,
        SimdFeature.Avx512VbmiVL, SimdFeature.Avx512Vbmi2VL,
        SimdFeature.AvxVnniInt8V512, SimdFeature.AvxVnniInt16V512,
        SimdFeature.GfniV256, SimdFeature.GfniV512, SimdFeature.PclmulqdqV256, SimdFeature.PclmulqdqV512,
        SimdFeature.Avx10v1V512, SimdFeature.Avx10v2V512,
        SimdFeature.Popcnt64, SimdFeature.Lzcnt64, SimdFeature.Bmi1_64, SimdFeature.Bmi2_64,
        SimdFeature.X86Base64,
        SimdFeature.ArmBase, SimdFeature.AdvSimd, SimdFeature.ArmAes, SimdFeature.ArmCrc32,
        SimdFeature.ArmDp, SimdFeature.ArmRdm, SimdFeature.ArmSha1, SimdFeature.ArmSha256,
        SimdFeature.ArmAtomics, SimdFeature.ArmSve, SimdFeature.ArmSve2, SimdFeature.ArmSha512,
        SimdFeature.ArmSm3, SimdFeature.ArmSm4, SimdFeature.ArmRcpc,
        SimdFeature.WasmPackedSimd, SimdFeature.RiscVVector, SimdFeature.LoongArchLsx, SimdFeature.LoongArchLasx,
        SimdFeature.VectorHardwareAccelerated, SimdFeature.Vector64HardwareAccelerated,
        SimdFeature.Vector128HardwareAccelerated, SimdFeature.Vector256HardwareAccelerated,
        SimdFeature.Vector512HardwareAccelerated,
    ];

    /// <summary>
    /// Formats this mask allocation-free. Empty/<c>G</c>/<c>g</c> format lists feature
    /// display names (<c>SSE2, AVX2, FMA</c>, or <c>None</c>); <c>X</c>/<c>x</c> writes the
    /// four partitions as hex (<c>P3_P2_P1_P0</c>, 67 chars). Returns false with
    /// <paramref name="charsWritten"/> zero when the destination is too small;
    /// unknown formats throw <see cref="FormatException"/>.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default)
    {
        if (format.IsEmpty || format.SequenceEqual("G") || format.SequenceEqual("g"))
            return TryFormatListChar(destination, out charsWritten);

        if (format.SequenceEqual("X") || format.SequenceEqual("x"))
            return TryFormatHexChar(destination, out charsWritten, format[0] == 'X');

        charsWritten = 0;
        SimdThrowHelper.ThrowInvalidFormat();
        return false;
    }

    /// <summary>UTF-8 form of <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char})"/>.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default)
    {
        if (format.IsEmpty || format.SequenceEqual("G") || format.SequenceEqual("g"))
            return TryFormatListUtf8(utf8Destination, out bytesWritten);

        if (format.SequenceEqual("X") || format.SequenceEqual("x"))
            return TryFormatHexUtf8(utf8Destination, out bytesWritten, format[0] == 'X');

        bytesWritten = 0;
        SimdThrowHelper.ThrowInvalidFormat();
        return false;
    }

    /// <summary>
    /// Parses a mask written by <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char})"/>:
    /// <c>None</c>, the 67-char hex form, or a comma/pipe/plus separated display-name list
    /// (case-insensitive; bare decimal feature values are also accepted for round-tripping
    /// unnamed bits).
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> input, out FeatureBitmask256 result)
    {
        input = TrimAscii(input);
        result = default;
        if (input.IsEmpty)
            return false;

        if (EqualsIgnoreCaseAscii(input, "None"))
        {
            result = Empty;
            return true;
        }

        if (input.Length == 67 && input[16] == '_' && input[33] == '_' && input[50] == '_')
        {
            if (!ulong.TryParse(input.Slice(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong p3) ||
                !ulong.TryParse(input.Slice(17, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong p2) ||
                !ulong.TryParse(input.Slice(34, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong p1) ||
                !ulong.TryParse(input.Slice(51, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong p0))
            {
                return false;
            }

            result = new FeatureBitmask256(p0, p1, p2, p3);
            return true;
        }

        FeatureBitmask256 acc = Empty;
        int pos = 0;
        while (pos < input.Length)
        {
            int sep = input.Slice(pos).IndexOfAny(',', '|', '+');
            ReadOnlySpan<char> token = TrimAscii(sep < 0 ? input.Slice(pos) : input.Slice(pos, sep));
            if (token.IsEmpty || !TryParseFeature(token, out SimdFeature feature))
            {
                result = default;
                return false;
            }

            acc |= Create(feature);
            if (sep < 0)
                break;
            pos += sep + 1;
            if (pos >= input.Length)
            {
                result = default;
                return false;
            }
        }

        result = acc;
        return true;
    }

    /// <summary>UTF-8 form of <see cref="TryParse(ReadOnlySpan{char}, out FeatureBitmask256)"/>.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Input, out FeatureBitmask256 result)
    {
        utf8Input = TrimAscii(utf8Input);
        result = default;
        if (utf8Input.IsEmpty)
            return false;

        if (System.Text.Ascii.EqualsIgnoreCase("None"u8, utf8Input))
        {
            result = Empty;
            return true;
        }

        if (utf8Input.Length == 67 && utf8Input[16] == (byte)'_' && utf8Input[33] == (byte)'_' && utf8Input[50] == (byte)'_')
        {
            if (!Utf8Parser.TryParse(utf8Input.Slice(0, 16), out ulong p3, out int c1, 'X') || c1 != 16 ||
                !Utf8Parser.TryParse(utf8Input.Slice(17, 16), out ulong p2, out int c2, 'X') || c2 != 16 ||
                !Utf8Parser.TryParse(utf8Input.Slice(34, 16), out ulong p1, out int c3, 'X') || c3 != 16 ||
                !Utf8Parser.TryParse(utf8Input.Slice(51, 16), out ulong p0, out int c4, 'X') || c4 != 16)
            {
                return false;
            }

            result = new FeatureBitmask256(p0, p1, p2, p3);
            return true;
        }

        FeatureBitmask256 acc = Empty;
        int pos = 0;
        while (pos < utf8Input.Length)
        {
            int sep = utf8Input.Slice(pos).IndexOfAny((byte)',', (byte)'|', (byte)'+');
            ReadOnlySpan<byte> token = TrimAscii(sep < 0 ? utf8Input.Slice(pos) : utf8Input.Slice(pos, sep));
            if (token.IsEmpty || token.Length > 64 || !TryParseFeatureUtf8(token, out SimdFeature feature))
            {
                result = default;
                return false;
            }

            acc |= Create(feature);
            if (sep < 0)
                break;
            pos += sep + 1;
            if (pos >= utf8Input.Length)
            {
                result = default;
                return false;
            }
        }

        result = acc;
        return true;
    }

    private bool TryFormatListChar(Span<char> destination, out int charsWritten)
    {
        if (IsEmpty)
        {
            if (destination.Length < 4)
            {
                charsWritten = 0;
                return false;
            }

            "None".CopyTo(destination);
            charsWritten = 4;
            return true;
        }

        int pos = 0;
        for (int partition = 0; partition < 4; partition++)
        {
            ulong word = PartitionOf(partition);
            while (word != 0)
            {
                int bit = BitOperations.TrailingZeroCount(word);
                word &= word - 1;
                ReadOnlySpan<char> name = ((SimdFeature)(partition * 64 + bit)).ToFeatureName().AsSpan();
                int sepLen = pos > 0 ? 2 : 0;
                if (destination.Length - pos < sepLen + name.Length)
                {
                    charsWritten = 0;
                    return false;
                }

                if (sepLen != 0)
                {
                    destination[pos++] = ',';
                    destination[pos++] = ' ';
                }

                name.CopyTo(destination.Slice(pos));
                pos += name.Length;
            }
        }

        charsWritten = pos;
        return pos > 0;
    }

    private bool TryFormatListUtf8(Span<byte> destination, out int bytesWritten)
    {
        if (IsEmpty)
        {
            if (destination.Length < 4)
            {
                bytesWritten = 0;
                return false;
            }

            "None"u8.CopyTo(destination);
            bytesWritten = 4;
            return true;
        }

        int pos = 0;
        for (int partition = 0; partition < 4; partition++)
        {
            ulong word = PartitionOf(partition);
            while (word != 0)
            {
                int bit = BitOperations.TrailingZeroCount(word);
                word &= word - 1;
                string name = ((SimdFeature)(partition * 64 + bit)).ToFeatureName();
                int sepLen = pos > 0 ? 2 : 0;
                if (destination.Length - pos < sepLen + name.Length)
                {
                    bytesWritten = 0;
                    return false;
                }

                if (sepLen != 0)
                {
                    destination[pos++] = (byte)',';
                    destination[pos++] = (byte)' ';
                }

                foreach (char c in name)
                    destination[pos++] = (byte)c;
            }
        }

        bytesWritten = pos;
        return pos > 0;
    }

    private bool TryFormatHexChar(Span<char> destination, out int charsWritten, bool upper)
    {
        const int totalChars = 67;
        if (destination.Length < totalChars)
        {
            charsWritten = 0;
            return false;
        }

        ReadOnlySpan<byte> digits = upper ? "0123456789ABCDEF"u8 : "0123456789abcdef"u8;
        int pos = 0;
        for (int p = 3; p >= 0; p--)
        {
            if (p != 3)
                destination[pos++] = '_';
            ulong part = PartitionOf(p);
            for (int d = 15; d >= 0; d--)
                destination[pos++] = (char)digits[(int)((part >> (d * 4)) & 0xFu)];
        }

        charsWritten = pos;
        return true;
    }

    private bool TryFormatHexUtf8(Span<byte> destination, out int bytesWritten, bool upper)
    {
        const int totalBytes = 67;
        if (destination.Length < totalBytes)
        {
            bytesWritten = 0;
            return false;
        }

        ReadOnlySpan<byte> digits = upper ? "0123456789ABCDEF"u8 : "0123456789abcdef"u8;
        int pos = 0;
        for (int p = 3; p >= 0; p--)
        {
            if (p != 3)
                destination[pos++] = (byte)'_';
            ulong part = PartitionOf(p);
            for (int d = 15; d >= 0; d--)
                destination[pos++] = digits[(int)((part >> (d * 4)) & 0xFu)];
        }

        bytesWritten = pos;
        return true;
    }

    private ulong PartitionOf(int partition) => partition switch
    {
        0 => Partition0,
        1 => Partition1,
        2 => Partition2,
        _ => Partition3,
    };

    private static bool TryParseFeature(ReadOnlySpan<char> token, out SimdFeature feature)
    {
        bool allDigits = token.Length > 0;
        int value = 0;
        foreach (char c in token)
        {
            if (c < '0' || c > '9')
            {
                allDigits = false;
                break;
            }

            value = (value * 10) + (c - '0');
            if (value > 255)
            {
                feature = default;
                return false;
            }
        }

        if (allDigits)
        {
            feature = (SimdFeature)value;
            return true;
        }

        foreach (SimdFeature candidate in s_allFeatures)
        {
            if (EqualsIgnoreCaseAscii(token, candidate.ToFeatureName().AsSpan()))
            {
                feature = candidate;
                return true;
            }
        }

        feature = default;
        return false;
    }

    private static bool TryParseFeatureUtf8(ReadOnlySpan<byte> token, out SimdFeature feature)
    {
        Span<char> chars = stackalloc char[64];
        for (int i = 0; i < token.Length; i++)
        {
            byte b = token[i];
            if (b > 127)
            {
                feature = default;
                return false;
            }

            chars[i] = (char)b;
        }

        return TryParseFeature(chars.Slice(0, token.Length), out feature);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool EqualsIgnoreCaseAscii(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        if (left.Length != right.Length)
            return false;

        for (int i = 0; i < left.Length; i++)
        {
            char a = left[i];
            char b = right[i];
            if (a >= 'A' && a <= 'Z') a = (char)(a + 32);
            if (b >= 'A' && b <= 'Z') b = (char)(b + 32);
            if (a != b)
                return false;
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<char> TrimAscii(ReadOnlySpan<char> span)
    {
        int start = 0;
        int end = span.Length;
        while (start < end && span[start] <= ' ') start++;
        while (end > start && span[end - 1] <= ' ') end--;
        return span.Slice(start, end - start);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<byte> TrimAscii(ReadOnlySpan<byte> span)
    {
        int start = 0;
        int end = span.Length;
        while (start < end && span[start] <= (byte)' ') start++;
        while (end > start && span[end - 1] <= (byte)' ') end--;
        return span.Slice(start, end - start);
    }
}

/// <summary>Feature queries over a probed capability set.</summary>
public interface IFeatureQuery
{
    /// <summary>Tests a single feature.</summary>
    bool HasFeature(SimdFeature feature);

    /// <summary>Tests that every masked feature is present.</summary>
    bool Satisfies(FeatureBitmask256 mask);

    /// <summary>Tests a feature list without allocating a mask.</summary>
    bool HasAll(params ReadOnlySpan<SimdFeature> features);
}

/// <summary>Topology description: architecture, ISA level, register width, alignment.</summary>
public interface ITopologyDescriptor
{
    /// <summary>Processor architecture.</summary>
    SimdArchitecture Architecture { get; }

    /// <summary>ISA baseline level.</summary>
    SimdIsaLevel IsaLevel { get; }

    /// <summary>Widest available register.</summary>
    SimdRegisterWidth MaxRegisterWidth { get; }

    /// <summary>Preferred load/store alignment.</summary>
    SimdAlignment PreferredAlignment { get; }
}

/// <summary>Compile-time dispatch policy: required features plus minimum register width.</summary>
public interface ISimdPolicy
{
    /// <summary>Features the tier needs.</summary>
    static abstract FeatureBitmask256 RequiredFeatures { get; }

    /// <summary>Narrowest register the tier tolerates.</summary>
    static abstract SimdRegisterWidth MinimumWidth { get; }

    /// <summary>Stable policy name for diagnostics.</summary>
    static abstract string PolicyIdentifier { get; }
}
