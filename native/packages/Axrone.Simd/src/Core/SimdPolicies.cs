namespace Axrone.Simd;

/// <summary>
/// Compile-time width cap for driver loops. The driver additionally gates
/// every tier on <see cref="SimdRuntime"/> capabilities, so a custom runtime
/// (for example a forced-scalar test runtime) always wins over the policy.
/// Named with the <c>Width</c> suffix to stay distinct from the
/// <see cref="ISimdPolicy"/> capability tiers.
/// </summary>
public interface ISimdWidthPolicy
{
    /// <summary>Gets a value indicating whether 512-bit tiers are allowed.</summary>
    static abstract bool AllowVector512 { get; }

    /// <summary>Gets a value indicating whether 256-bit tiers are allowed.</summary>
    static abstract bool AllowVector256 { get; }

    /// <summary>Gets a value indicating whether 128-bit tiers are allowed.</summary>
    static abstract bool AllowVector128 { get; }

    /// <summary>Gets the preferred slab alignment in bytes.</summary>
    static abstract int PreferredAlignment { get; }
}

/// <summary>Memory behaviour policy for aligned storage and stores.</summary>
public interface ISimdMemoryPolicy
{
    /// <summary>Gets a value indicating whether aligned loads/stores are preferred.</summary>
    static abstract bool PreferAligned { get; }

    /// <summary>Gets a value indicating whether non-temporal stores are preferred.</summary>
    static abstract bool NonTemporal { get; }

    /// <summary>Gets a value indicating whether allocations are zero-filled.</summary>
    static abstract bool ZeroOnAllocate { get; }
}

/// <summary>Math semantics policy (native minima/maxima, FMA estimation).</summary>
public interface ISimdMathPolicy
{
    /// <summary>Gets a value indicating whether native (IEEE minNum/maxNum style) operations are used.</summary>
    static abstract bool UseFastNative { get; }

    /// <summary>Gets a value indicating whether FMA is evaluated as a separate multiply-add estimate instead of a fused operation.</summary>
    static abstract bool UseFmaEstimate { get; }
}

/// <summary>Widest policy: every hardware tier the runtime enables is allowed.</summary>
public readonly struct MaxWidthPolicy : ISimdWidthPolicy
{
    /// <inheritdoc />
    public static bool AllowVector512 => true;

    /// <inheritdoc />
    public static bool AllowVector256 => true;

    /// <inheritdoc />
    public static bool AllowVector128 => true;

    /// <inheritdoc />
    public static int PreferredAlignment => 64;
}

/// <summary>256-bit ceiling (AVX2-class hosts).</summary>
public readonly struct Avx2WidthPolicy : ISimdWidthPolicy
{
    /// <inheritdoc />
    public static bool AllowVector512 => false;

    /// <inheritdoc />
    public static bool AllowVector256 => true;

    /// <inheritdoc />
    public static bool AllowVector128 => true;

    /// <inheritdoc />
    public static int PreferredAlignment => 32;
}

/// <summary>128-bit ceiling (NEON / portable tier).</summary>
public readonly struct Vector128WidthPolicy : ISimdWidthPolicy
{
    /// <inheritdoc />
    public static bool AllowVector512 => false;

    /// <inheritdoc />
    public static bool AllowVector256 => false;

    /// <inheritdoc />
    public static bool AllowVector128 => true;

    /// <inheritdoc />
    public static int PreferredAlignment => 16;
}

/// <summary>Scalar-only policy: no vector tier is ever taken.</summary>
public readonly struct ScalarWidthPolicy : ISimdWidthPolicy
{
    /// <inheritdoc />
    public static bool AllowVector512 => false;

    /// <inheritdoc />
    public static bool AllowVector256 => false;

    /// <inheritdoc />
    public static bool AllowVector128 => false;

    /// <inheritdoc />
    public static int PreferredAlignment => 16;
}

/// <summary>Default memory behaviour: unaligned tolerance, no zeroing guarantee.</summary>
public readonly struct DefaultMemoryPolicy : ISimdMemoryPolicy
{
    /// <inheritdoc />
    public static bool PreferAligned => false;

    /// <inheritdoc />
    public static bool NonTemporal => false;

    /// <inheritdoc />
    public static bool ZeroOnAllocate => false;
}

/// <summary>Aligned loads/stores preferred.</summary>
public readonly struct AlignedMemoryPolicy : ISimdMemoryPolicy
{
    /// <inheritdoc />
    public static bool PreferAligned => true;

    /// <inheritdoc />
    public static bool NonTemporal => false;

    /// <inheritdoc />
    public static bool ZeroOnAllocate => false;
}

/// <summary>Aligned loads with non-temporal streaming stores.</summary>
public readonly struct StreamingMemoryPolicy : ISimdMemoryPolicy
{
    /// <inheritdoc />
    public static bool PreferAligned => true;

    /// <inheritdoc />
    public static bool NonTemporal => true;

    /// <inheritdoc />
    public static bool ZeroOnAllocate => false;
}

/// <summary>Aligned storage with zero-filled allocations.</summary>
public readonly struct ZeroedAlignedMemoryPolicy : ISimdMemoryPolicy
{
    /// <inheritdoc />
    public static bool PreferAligned => true;

    /// <inheritdoc />
    public static bool NonTemporal => false;

    /// <inheritdoc />
    public static bool ZeroOnAllocate => true;
}

/// <summary>Strict IEEE semantics: no native min/max shortcuts, true fused FMA.</summary>
public readonly struct StrictMathPolicy : ISimdMathPolicy
{
    /// <inheritdoc />
    public static bool UseFastNative => false;

    /// <inheritdoc />
    public static bool UseFmaEstimate => false;
}

/// <summary>Fast semantics: native min/max ops and multiply-add estimation.</summary>
public readonly struct FastMathPolicy : ISimdMathPolicy
{
    /// <inheritdoc />
    public static bool UseFastNative => true;

    /// <inheritdoc />
    public static bool UseFmaEstimate => true;
}

/// <summary>Byte-source surface shared by aligned buffers and span views (extension-method target).</summary>
public interface ISimdByteSource
{
    /// <summary>Gets the total byte length.</summary>
    int ByteLength { get; }

    /// <summary>Gets the element count.</summary>
    int ElementCount { get; }

    /// <summary>Gets a value indicating whether the storage is 64-byte aligned.</summary>
    bool IsAligned64 { get; }

    /// <summary>Returns the bytes.</summary>
    ReadOnlySpan<byte> AsBytes();
}
