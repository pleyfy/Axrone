using System.Runtime.InteropServices;

namespace Axrone.AssetGltf.Codecs.Tests;

/// <summary>
/// Layout and handshake coverage for the <c>draco_aot</c> interop surface.
/// Struct sizes are pinned against the native header's static asserts so ABI
/// drift fails here instead of corrupting native memory at runtime.
/// </summary>
public sealed class DracoAotInteropTests
{
    [Fact]
    public void AbiStructLayouts_MatchNativeHeader()
    {
        Marshal.SizeOf<DracoAotAbiInfo>().Should().Be(32);
        Marshal.SizeOf<DracoAotGeometryHeader>().Should().Be(32);
        Marshal.SizeOf<DracoAotAttributeDesc>().Should().Be(40);
        Marshal.SizeOf<DracoAotDecodeOptions>().Should().Be(16);
        Marshal.SizeOf<DracoAotAttributeExtractChannel>().Should().Be(16);
        Marshal.SizeOf<DracoAotDirectExtractPlan>().Should().Be(56);
    }

    [Fact]
    public void Availability_IsConsistentWithAbiHandshake()
    {
        if (!DracoAotInterop.IsAvailable)
        {
            DracoAotInterop.IsAbiCompatible.Should().BeFalse();
            return;
        }

        DracoAotInterop.IsAbiCompatible.Should().BeTrue();
        DracoAotInterop.GetAbiInfo(out DracoAotAbiInfo info).Should().Be(DracoAotStatusCode.Ok);
        info.AbiVersion.Should().Be(DracoAotInterop.ExpectedAbiVersion);
        info.StructSize.Should().Be(32);
    }

    [Fact]
    public void Decoder_DecodesGridWhenLibraryAvailable()
    {
        if (!DracoAotInterop.IsAbiCompatible)
        {
            return;
        }

        byte[] encoded = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "TestData", "draco-grid-1k.drc"));

        DracoAotDecoder.TryCreate(out DracoAotDecoder? created).Should().BeTrue();
        using var decoder = created!;
        DracoAotDecodeOptions.CreateDefault().StructSize.Should().Be(16u);
        DracoAotStatusCode status = decoder.Decode(
            encoded, DracoAotDecodeOptions.CreateDefault(), out DracoAotGeometryHeader header);
        status.Should().Be(DracoAotStatusCode.Ok);
        header.NumPoints.Should().Be(625u);
        header.NumAttributes.Should().BeGreaterThan(0u);

        DracoAotAttributeDesc[] descs = new DracoAotAttributeDesc[header.NumAttributes];
        decoder.GetAttributes(descs, out uint written).Should().Be(DracoAotStatusCode.Ok);
        written.Should().Be(header.NumAttributes);

        decoder.Dispose();
        decoder.Dispose();
    }
}
