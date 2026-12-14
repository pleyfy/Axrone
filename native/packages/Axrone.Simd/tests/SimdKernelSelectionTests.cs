using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

public sealed class SimdKernelSelectionTests
{
    private static FeatureBitmask256 Mask(params SimdFeature[] features)
    {
        FeatureBitmask256 mask = FeatureBitmask256.Empty;
        foreach (SimdFeature feature in features)
            mask |= FeatureBitmask256.Create(feature);
        return mask;
    }

    private static FeatureBitmask256 SyntheticAvailable()
        => Mask(SimdFeature.Sse2, SimdFeature.Avx2, SimdFeature.Fma);

    [Fact]
    public void IndexOfFirstSupported_FindsFirstContainedCandidate()
    {
        FeatureBitmask256[] candidates =
        [
            Mask(SimdFeature.Avx512F),
            Mask(SimdFeature.Avx2, SimdFeature.Fma),
            Mask(SimdFeature.Sse2),
            FeatureBitmask256.Empty,
        ];

        SimdKernelSelection.IndexOfFirstSupported(SyntheticAvailable(), candidates).Should().Be(1);
        SimdKernelSelection.CountSupported(SyntheticAvailable(), candidates).Should().Be(3);
        SimdKernelSelection.IndexOfBestSupported(SyntheticAvailable(), candidates).Should().Be(1);
    }

    [Fact]
    public void SelectBestKernel_ReturnsFirstSupportedInPreferenceOrder()
    {
        SimdKernelCandidate<string>[] candidates =
        [
            new(Mask(SimdFeature.Avx512F), "avx512"),
            new(Mask(SimdFeature.Avx2, SimdFeature.Fma), "avx2fma"),
            new(Mask(SimdFeature.Sse2), "sse2"),
        ];

        SimdKernelSelection.SelectBestKernel(SyntheticAvailable(), candidates, "scalar").Should().Be("avx2fma");
        SimdKernelSelection.TrySelectKernel(SyntheticAvailable(), candidates, out string? selected).Should().BeTrue();
        selected.Should().Be("avx2fma");
    }

    [Fact]
    public void Selection_NoneSupportedUsesFallback()
    {
        SimdKernelCandidate<string>[] candidates =
        [
            new(Mask(SimdFeature.Avx512F), "avx512"),
        ];

        SimdKernelSelection.IndexOfFirstSupported(FeatureBitmask256.Empty, [candidates[0].Required]).Should().Be(-1);
        SimdKernelSelection.SelectBestKernel(FeatureBitmask256.Empty, candidates, "scalar").Should().Be("scalar");
        SimdKernelSelection.TrySelectKernel(FeatureBitmask256.Empty, candidates, out string? selected).Should().BeFalse();
        selected.Should().BeNull();
    }

    [Fact]
    public void Selection_EmptyCandidates()
    {
        SimdKernelSelection.IndexOfFirstSupported(SyntheticAvailable(), []).Should().Be(-1);
        SimdKernelSelection.CountSupported(SyntheticAvailable(), []).Should().Be(0);
        SimdKernelSelection.IndexOfBestSupported(SyntheticAvailable(), []).Should().Be(-1);
        SimdKernelSelection.SelectBestKernel<string>(SyntheticAvailable(), [], "scalar").Should().Be("scalar");
    }

    [Fact]
    public void Selection_RuntimeOverloadsUseCurrentCapabilities()
    {
        SimdKernelCandidate<string>[] candidates =
        [
            new(FeatureBitmask256.X86_64_V4, "v4"),
            new(FeatureBitmask256.X86_64_V1, "v1"),
        ];

        // The runtime guarantees the psABI v1 baseline; v4 depends on the host.
        SimdKernelSelection.SelectBestKernel(candidates, "scalar").Should().BeOneOf("v4", "v1");
        SimdKernelSelection.IndexOfFirstSupported([FeatureBitmask256.X86_64_V1]).Should().Be(0);
    }
}
