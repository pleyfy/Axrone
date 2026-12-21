namespace Axrone.Simd;

using System.Collections.Generic;
using System.Text;

/// <summary>Probed platform capabilities: feature mask plus topology.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly struct SimdCapabilities : IFeatureQuery, ITopologyDescriptor, IEquatable<SimdCapabilities>
{
    private readonly FeatureBitmask256 _mask;
    private readonly SimdAlignment _alignment;
    private readonly SimdRegisterWidth _maxRegisterWidth;
    private readonly SimdIsaLevel _isaLevel;
    private readonly SimdArchitecture _architecture;
    private readonly string _cpuVendorId;
    private readonly string _cpuBrand;
    private readonly SimdCpuHybridKind _cpuHybridKind;
    private readonly ulong _xcr0Mask;

    /// <summary>Creates a capability snapshot.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public SimdCapabilities(
        FeatureBitmask256 mask,
        SimdArchitecture architecture,
        SimdIsaLevel isaLevel,
        SimdRegisterWidth maxRegisterWidth,
        SimdAlignment alignment)
    {
        _mask = mask;
        _architecture = architecture;
        _isaLevel = isaLevel;
        _maxRegisterWidth = maxRegisterWidth;
        _alignment = alignment;
        _cpuVendorId = string.Empty;
        _cpuBrand = string.Empty;
        _cpuHybridKind = SimdCpuHybridKind.None;
        _xcr0Mask = 0;
    }

    /// <summary>Creates a capability snapshot with CPU identity diagnostics attached.</summary>
    internal SimdCapabilities(
        FeatureBitmask256 mask,
        SimdArchitecture architecture,
        SimdIsaLevel isaLevel,
        SimdRegisterWidth maxRegisterWidth,
        SimdAlignment alignment,
        string cpuVendorId,
        string cpuBrand,
        SimdCpuHybridKind cpuHybridKind,
        ulong xcr0Mask)
        : this(mask, architecture, isaLevel, maxRegisterWidth, alignment)
    {
        _cpuVendorId = cpuVendorId;
        _cpuBrand = cpuBrand;
        _cpuHybridKind = cpuHybridKind;
        _xcr0Mask = xcr0Mask;
    }

    /// <summary>Feature mask, returned by copy (32 bytes, register-friendly).</summary>
    public FeatureBitmask256 Mask
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => _mask;
    }

    /// <inheritdoc/>
    public SimdArchitecture Architecture
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => _architecture;
    }

    /// <inheritdoc/>
    public SimdIsaLevel IsaLevel
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => _isaLevel;
    }

    /// <inheritdoc/>
    public SimdRegisterWidth MaxRegisterWidth
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => _maxRegisterWidth;
    }

    /// <inheritdoc/>
    public SimdAlignment PreferredAlignment
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
        get => _alignment;
    }

    /// <summary>CPU vendor identification string (CPUID leaf 0), or empty when not probed.</summary>
    public string CpuVendorId => _cpuVendorId ?? string.Empty;

    /// <summary>CPU brand string (CPUID leaves 0x80000002-4, trimmed), or empty when not probed.</summary>
    public string CpuBrand => _cpuBrand ?? string.Empty;

    /// <summary>Hybrid core kind of the probing core; diagnostics only, never dispatch input.</summary>
    public SimdCpuHybridKind CpuHybridKind => _cpuHybridKind;

    /// <summary>XCR0 state mask from CPUID leaf 0xD, or 0 when unavailable. Diagnostics only.</summary>
    public ulong Xcr0Mask => _xcr0Mask;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool HasFeature(SimdFeature feature) => _mask.Contains(feature);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool Satisfies(FeatureBitmask256 mask) => _mask.ContainsAll(mask);

    /// <summary>Tests a dispatch policy: features plus minimum width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool SatisfiesPolicy<TPolicy>() where TPolicy : ISimdPolicy
    {
        return _mask.ContainsAll(TPolicy.RequiredFeatures) && (_maxRegisterWidth >= TPolicy.MinimumWidth);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool HasAll(params ReadOnlySpan<SimdFeature> features)
    {
        ref SimdFeature ptr = ref MemoryMarshal.GetReference(features);
        nuint len = (nuint)features.Length;
        ulong p0 = 0, p1 = 0, p2 = 0, p3 = 0;

        for (nuint i = 0; i < len; i++)
        {
            byte index = (byte)Unsafe.Add(ref ptr, i);
            nuint partition = (nuint)(index >>> 6);
            ulong bit = 1UL << (index & 63);

            switch (partition)
            {
                case 0: p0 |= bit; break;
                case 1: p1 |= bit; break;
                case 2: p2 |= bit; break;
                case 3: p3 |= bit; break;
            }
        }

        return ((_mask.Partition0 & p0) == p0) &&
               ((_mask.Partition1 & p1) == p1) &&
               ((_mask.Partition2 & p2) == p2) &&
               ((_mask.Partition3 & p3) == p3);
    }

    /// <summary>Enumerates set features with zero-allocating bit manipulation.</summary>
    public IEnumerable<SimdFeature> EnumerateFeatures()
    {
        ulong p0 = _mask.Partition0;
        while (p0 != 0)
        {
            int bit = BitOperations.TrailingZeroCount(p0);
            yield return (SimdFeature)(byte)bit;
            p0 &= p0 - 1;
        }

        ulong p1 = _mask.Partition1;
        while (p1 != 0)
        {
            int bit = BitOperations.TrailingZeroCount(p1);
            yield return (SimdFeature)(byte)(64 + bit);
            p1 &= p1 - 1;
        }

        ulong p2 = _mask.Partition2;
        while (p2 != 0)
        {
            int bit = BitOperations.TrailingZeroCount(p2);
            yield return (SimdFeature)(byte)(128 + bit);
            p2 &= p2 - 1;
        }

        ulong p3 = _mask.Partition3;
        while (p3 != 0)
        {
            int bit = BitOperations.TrailingZeroCount(p3);
            yield return (SimdFeature)(byte)(192 + bit);
            p3 &= p3 - 1;
        }
    }

    /// <summary>Human-readable multi-line capability report (cold diagnostic path).</summary>
    public string ToDiagnosticReport()
    {
        var sb = new StringBuilder(512);
        sb.AppendLine("=== SIMD Platform Capabilities Diagnostic Report ===");
        sb.Append("Architecture        : ").AppendLine(_architecture.ToString());
        sb.Append("ISA Baseline Level  : ").AppendLine(_isaLevel.ToString());
        sb.Append("Max Register Width  : ").Append(_maxRegisterWidth.BitWidth).Append("-bit (").Append(_maxRegisterWidth.ByteWidth).AppendLine(" bytes)");
        sb.Append("Preferred Alignment : ").Append(_alignment.BoundaryBytes).AppendLine(" bytes");
        sb.Append("Total Active Flags  : ").Append(_mask.PopCount()).AppendLine(" features");
        sb.Append("Active Features     : ");
        bool first = true;
        foreach (SimdFeature feature in EnumerateFeatures())
        {
            if (!first)
            {
                sb.Append(", ");
            }

            sb.Append(feature.ToFeatureName());
            first = false;
        }

        return sb.ToString();
    }

    /// <inheritdoc/>
    public override string ToString() =>
        $"{_architecture} [{_isaLevel}] (Width: {_maxRegisterWidth.BitWidth}-bit, Align: {_alignment.BoundaryBytes}B, Active: {_mask.PopCount()})";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public bool Equals(SimdCapabilities other)
    {
        return _mask.Equals(other._mask) &&
               (_architecture == other._architecture) &&
               (_isaLevel == other._isaLevel) &&
               (_maxRegisterWidth == other._maxRegisterWidth) &&
               (_alignment == other._alignment);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SimdCapabilities cap && Equals(cap);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(_mask);
        hash.Add((byte)_architecture);
        hash.Add((byte)_isaLevel);
        hash.Add(_maxRegisterWidth.BitWidth);
        hash.Add(_alignment.BoundaryBytes);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public static bool operator ==(SimdCapabilities left, SimdCapabilities right) => left.Equals(right);

    /// <inheritdoc/>
    public static bool operator !=(SimdCapabilities left, SimdCapabilities right) => !left.Equals(right);
}

/// <summary>Point-in-time dispatch counters.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly record struct SimdTelemetrySnapshot(
    long Avx512Dispatches,
    long Avx2Dispatches,
    long Vector128Dispatches,
    long ScalarDispatches)
{
    /// <summary>All dispatches.</summary>
    public long TotalDispatches => Avx512Dispatches + Avx2Dispatches + Vector128Dispatches + ScalarDispatches;

    /// <inheritdoc/>
    public override string ToString() =>
        $"AVX-512: {Avx512Dispatches}, AVX2: {Avx2Dispatches}, Vector128: {Vector128Dispatches}, Scalar: {ScalarDispatches} (Total: {TotalDispatches})";
}

/// <summary>
/// Dispatch counters with cache-line separation: wide-vector counters live on one line,
/// base/scalar counters on another, so heterogeneous multithreaded workloads never share.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 128)]
public struct SimdTelemetryCounters
{
    [FieldOffset(0)]
    private long _avx512Dispatches;

    [FieldOffset(8)]
    private long _avx2Dispatches;

    [FieldOffset(64)]
    private long _vector128Dispatches;

    [FieldOffset(72)]
    private long _scalarDispatches;

    /// <summary>Records one dispatch on the tier.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public void Increment(SimdDispatchTier tier)
    {
        switch (tier)
        {
            case SimdDispatchTier.Avx512:
                Interlocked.Increment(ref _avx512Dispatches);
                break;
            case SimdDispatchTier.Avx2:
                Interlocked.Increment(ref _avx2Dispatches);
                break;
            case SimdDispatchTier.Vector128:
                Interlocked.Increment(ref _vector128Dispatches);
                break;
            case SimdDispatchTier.Scalar:
                Interlocked.Increment(ref _scalarDispatches);
                break;
        }
    }

    /// <summary>Records one AVX-512 dispatch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public void IncrementAvx512() => Interlocked.Increment(ref _avx512Dispatches);

    /// <summary>Records one AVX2 dispatch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public void IncrementAvx2() => Interlocked.Increment(ref _avx2Dispatches);

    /// <summary>Records one 128-bit dispatch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public void IncrementVector128() => Interlocked.Increment(ref _vector128Dispatches);

    /// <summary>Records one scalar dispatch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public void IncrementScalar() => Interlocked.Increment(ref _scalarDispatches);

    /// <summary>AVX-512 dispatches.</summary>
    public long Avx512Dispatches
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _avx512Dispatches);
    }

    /// <summary>AVX2 dispatches.</summary>
    public long Avx2Dispatches
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _avx2Dispatches);
    }

    /// <summary>128-bit dispatches.</summary>
    public long Vector128Dispatches
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _vector128Dispatches);
    }

    /// <summary>Scalar dispatches.</summary>
    public long ScalarDispatches
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(ref _scalarDispatches);
    }

    /// <summary>Captures a snapshot.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SimdTelemetrySnapshot CreateSnapshot() =>
        new(Avx512Dispatches, Avx2Dispatches, Vector128Dispatches, ScalarDispatches);
}

/// <summary>Display names for SIMD features.</summary>
public static class SimdFeatureExtensions
{
    /// <summary>Human-readable feature name.</summary>
    public static string ToFeatureName(this SimdFeature feature) => feature switch
    {
        SimdFeature.Sse => "SSE",
        SimdFeature.Sse2 => "SSE2",
        SimdFeature.Sse3 => "SSE3",
        SimdFeature.Ssse3 => "SSSE3",
        SimdFeature.Sse41 => "SSE4.1",
        SimdFeature.Sse42 => "SSE4.2",
        SimdFeature.Avx => "AVX",
        SimdFeature.Avx2 => "AVX2",
        SimdFeature.Fma => "FMA",
        SimdFeature.Bmi1 => "BMI1",
        SimdFeature.Bmi2 => "BMI2",
        SimdFeature.Popcnt => "POPCNT",
        SimdFeature.Lzcnt => "LZCNT",
        SimdFeature.Aes => "AES-NI",
        SimdFeature.Pclmulqdq => "PCLMULQDQ",
        SimdFeature.Avx512F => "AVX-512F",
        SimdFeature.Avx512BW => "AVX-512BW",
        SimdFeature.Avx512CD => "AVX-512CD",
        SimdFeature.Avx512DQ => "AVX-512DQ",
        SimdFeature.Avx512VL => "AVX-512VL",
        SimdFeature.Avx512Vbmi => "AVX-512VBMI",
        SimdFeature.Avx512Vbmi2 => "AVX-512VBMI2",
        SimdFeature.Avx512Vnni => "AVX-512VNNI",
        SimdFeature.Avx512Bitalg => "AVX-512BITALG",
        SimdFeature.Avx512Vpopcntdq => "AVX-512VPOPCNTDQ",
        SimdFeature.Avx512Fp16 => "AVX-512FP16",
        SimdFeature.Avx512Bf16 => "AVX-512BF16",
        SimdFeature.Avx512Vp2Intersect => "AVX-512VP2INTERSECT",
        SimdFeature.AvxIfma => "AVX-IFMA",
        SimdFeature.AvxVnni => "AVX-VNNI",
        SimdFeature.AvxVnniInt8 => "AVX-VNNI-INT8",
        SimdFeature.AvxVnniInt16 => "AVX-VNNI-INT16",
        SimdFeature.Gfni => "GFNI",
        SimdFeature.Vpclmulqdq => "VPCLMULQDQ",
        SimdFeature.X86Serialize => "SERIALIZE",
        SimdFeature.X86Base => "X86-Base",
        SimdFeature.Avx10v1 => "AVX10.1",
        SimdFeature.Avx10v2 => "AVX10.2",
        SimdFeature.Avx512FVL => "AVX-512F.VL",
        SimdFeature.Avx512CDVL => "AVX-512CD.VL",
        SimdFeature.Avx512BWVL => "AVX-512BW.VL",
        SimdFeature.Avx512DQVL => "AVX-512DQ.VL",
        SimdFeature.Avx512VbmiVL => "AVX-512VBMI.VL",
        SimdFeature.Avx512Vbmi2VL => "AVX-512VBMI2.VL",
        SimdFeature.AvxVnniInt8V512 => "AVX-VNNI-INT8.V512",
        SimdFeature.AvxVnniInt16V512 => "AVX-VNNI-INT16.V512",
        SimdFeature.GfniV256 => "GFNI.V256",
        SimdFeature.GfniV512 => "GFNI.V512",
        SimdFeature.PclmulqdqV256 => "PCLMULQDQ.V256",
        SimdFeature.PclmulqdqV512 => "PCLMULQDQ.V512",
        SimdFeature.Avx10v1V512 => "AVX10.1.V512",
        SimdFeature.Avx10v2V512 => "AVX10.2.V512",
        SimdFeature.Popcnt64 => "POPCNT.X64",
        SimdFeature.Lzcnt64 => "LZCNT.X64",
        SimdFeature.Bmi1_64 => "BMI1.X64",
        SimdFeature.Bmi2_64 => "BMI2.X64",
        SimdFeature.X86Base64 => "X86-Base.X64",
        SimdFeature.ArmBase => "ARM-Base",
        SimdFeature.AdvSimd => "ARM AdvSIMD (NEON)",
        SimdFeature.ArmAes => "ARM AES",
        SimdFeature.ArmCrc32 => "ARM CRC32",
        SimdFeature.ArmDp => "ARM DotProduct",
        SimdFeature.ArmRdm => "ARM RDM",
        SimdFeature.ArmSha1 => "ARM SHA1",
        SimdFeature.ArmSha256 => "ARM SHA256",
        SimdFeature.ArmAtomics => "ARM Atomics (LSE)",
        SimdFeature.ArmSve => "ARM SVE",
        SimdFeature.ArmSve2 => "ARM SVE2",
        SimdFeature.ArmSha512 => "ARM SHA512",
        SimdFeature.ArmSm3 => "ARM SM3",
        SimdFeature.ArmSm4 => "ARM SM4",
        SimdFeature.ArmRcpc => "ARM LRCPC",
        SimdFeature.WasmPackedSimd => "WebAssembly 128-bit SIMD",
        SimdFeature.RiscVVector => "RISC-V Vector (RVV)",
        SimdFeature.LoongArchLsx => "LoongArch LSX (128-bit)",
        SimdFeature.LoongArchLasx => "LoongArch LASX (256-bit)",
        SimdFeature.VectorHardwareAccelerated => "Vector (Hardware Accelerated)",
        SimdFeature.Vector64HardwareAccelerated => "Vector64 (Hardware Accelerated)",
        SimdFeature.Vector128HardwareAccelerated => "Vector128 (Hardware Accelerated)",
        SimdFeature.Vector256HardwareAccelerated => "Vector256 (Hardware Accelerated)",
        SimdFeature.Vector512HardwareAccelerated => "Vector512 (Hardware Accelerated)",
        _ => feature.ToString(),
    };
}
