using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Structural tests for the psABI requirement masks and the runtime
/// capabilities they are evaluated against.
/// </summary>
public sealed class SimdPsabiMaskTests
{
    [Fact]
    public void PsabiMasks_FormSupersetChain()
    {
        FeatureBitmask256 v2 = FeatureBitmask256.X86_64_V2;
        FeatureBitmask256 v3 = FeatureBitmask256.X86_64_V3;
        FeatureBitmask256 v4 = FeatureBitmask256.X86_64_V4;

        FeatureBitmask256.X86_64_V1.ContainsAll(FeatureBitmask256.X86_64_V1).Should().BeTrue();
        v2.ContainsAll(FeatureBitmask256.X86_64_V1).Should().BeTrue();
        v3.ContainsAll(v2).Should().BeTrue();
        v4.ContainsAll(v3).Should().BeTrue();
        FeatureBitmask256.Avx10_V2.ContainsAll(FeatureBitmask256.Avx10_V1).Should().BeTrue();
        FeatureBitmask256.Avx10_V1.ContainsAll(v3).Should().BeTrue();
    }

    [Fact]
    public void PsabiMasks_ContainDefiningFeatures()
    {
        FeatureBitmask256.X86_64_V1.Contains(SimdFeature.Sse2).Should().BeTrue();
        FeatureBitmask256.X86_64_V2.Contains(SimdFeature.Popcnt64).Should().BeTrue();
        FeatureBitmask256.X86_64_V3.Contains(SimdFeature.Avx2).Should().BeTrue();
        FeatureBitmask256.X86_64_V3.Contains(SimdFeature.Fma).Should().BeTrue();
        FeatureBitmask256.X86_64_V3.Contains(SimdFeature.Bmi2_64).Should().BeTrue();
        FeatureBitmask256.X86_64_V4.Contains(SimdFeature.Avx512FVL).Should().BeTrue();
        FeatureBitmask256.X86_64_V4.Contains(SimdFeature.Avx512BWVL).Should().BeTrue();
        FeatureBitmask256.Avx10_V2.Contains(SimdFeature.Avx10v2).Should().BeTrue();
    }

    [Fact]
    public void RuntimeCapabilities_SatisfyBaselineLevels()
    {
        // The .NET x64 runtime itself guarantees the psABI v1 baseline (SSE2);
        // v2 (SSE4.2 + POPCNT) is present on every supported CI/host profile.
        FeatureBitmask256 mask = SimdRuntime.Capabilities.Mask;
        mask.ContainsAll(FeatureBitmask256.X86_64_V1).Should().BeTrue();
        mask.ContainsAll(FeatureBitmask256.X86_64_V2).Should().BeTrue();
    }

    [Fact]
    public void WidthVariantBits_AreConsistentWithBaseFeatures()
    {
        FeatureBitmask256 mask = SimdRuntime.Capabilities.Mask;
        if (mask.Contains(SimdFeature.Avx512FVL))
            mask.Contains(SimdFeature.Avx512F).Should().BeTrue();
        if (mask.Contains(SimdFeature.Popcnt64))
            mask.Contains(SimdFeature.Popcnt).Should().BeTrue();
        if (mask.Contains(SimdFeature.GfniV512))
            mask.Contains(SimdFeature.Gfni).Should().BeTrue();
        if (mask.Contains(SimdFeature.Avx10v2V512))
            mask.Contains(SimdFeature.Avx10v2).Should().BeTrue();
    }
}
