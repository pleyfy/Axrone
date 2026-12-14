using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

public sealed class SimdCpuDiagnosticsTests
{
    [Fact]
    public void Diagnostics_OnX86_HasVendorAndBrand()
    {
        SimdCapabilities caps = SimdRuntime.Capabilities;
        if (caps.Architecture is SimdArchitecture.X86 or SimdArchitecture.X64)
        {
            caps.CpuVendorId.Should().HaveLength(12);
            caps.CpuBrand.Should().NotBeEmpty();
        }
        else
        {
            caps.CpuVendorId.Should().BeEmpty();
            caps.CpuBrand.Should().BeEmpty();
        }
    }

    [Fact]
    public void Diagnostics_DefaultCapabilitiesAreEmpty()
    {
        var caps = new SimdCapabilities(
            FeatureBitmask256.Empty,
            SimdArchitecture.X64,
            default,
            SimdRegisterWidth.None,
            SimdAlignment.None);

        caps.CpuVendorId.Should().BeEmpty();
        caps.CpuBrand.Should().BeEmpty();
        caps.CpuHybridKind.Should().Be(SimdCpuHybridKind.None);
        caps.Xcr0Mask.Should().Be(0);
    }

    [Fact]
    public void Diagnostics_DoNotAffectEquality()
    {
        SimdCapabilities probed = SimdRuntime.ProbeSystemCapabilities();
        var manual = new SimdCapabilities(
            probed.Mask,
            probed.Architecture,
            probed.IsaLevel,
            probed.MaxRegisterWidth,
            probed.PreferredAlignment);

        manual.Equals(probed).Should().BeTrue("diagnostics fields are descriptive, not identity");
        manual.GetHashCode().Should().Be(probed.GetHashCode());
    }
}
