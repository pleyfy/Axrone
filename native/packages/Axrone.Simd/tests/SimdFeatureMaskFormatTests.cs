using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

public sealed class SimdFeatureMaskFormatTests
{
    private static FeatureBitmask256 SampleMask()
        => FeatureBitmask256.Create(SimdFeature.Sse2) |
           FeatureBitmask256.Create(SimdFeature.Avx2) |
           FeatureBitmask256.Create(SimdFeature.Fma) |
           FeatureBitmask256.Create(SimdFeature.Popcnt64) |
           FeatureBitmask256.Create(SimdFeature.Avx512FVL);

    [Fact]
    public void ListFormat_RoundTrips()
    {
        FeatureBitmask256 mask = SampleMask();
        Span<char> buffer = stackalloc char[256];

        mask.TryFormat(buffer, out int written).Should().BeTrue();
        string text = new(buffer.Slice(0, written));
        text.Should().Contain("SSE2");

        FeatureBitmask256.TryParse(buffer.Slice(0, written), out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Should().Be(mask);
    }

    [Fact]
    public void HexFormat_RoundTripsUpperAndLower()
    {
        FeatureBitmask256 mask = SampleMask();
        Span<char> buffer = stackalloc char[128];

        mask.TryFormat(buffer, out int written, "X").Should().BeTrue();
        written.Should().Be(67);
        FeatureBitmask256.TryParse(buffer.Slice(0, written), out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Should().Be(mask);

        mask.TryFormat(buffer, out written, "x").Should().BeTrue();
        FeatureBitmask256.TryParse(buffer.Slice(0, written), out parsed).Should().BeTrue();
        parsed.Should().Be(mask);
    }

    [Fact]
    public void Utf8Format_RoundTrips()
    {
        FeatureBitmask256 mask = SampleMask();
        Span<byte> buffer = stackalloc byte[256];

        mask.TryFormat(buffer, out int written).Should().BeTrue();
        FeatureBitmask256.TryParse(buffer.Slice(0, written), out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Should().Be(mask);

        mask.TryFormat(buffer, out written, "X").Should().BeTrue();
        written.Should().Be(67);
        FeatureBitmask256.TryParse(buffer.Slice(0, written), out parsed).Should().BeTrue();
        parsed.Should().Be(mask);
    }

    [Fact]
    public void EmptyMask_FormatsAsNoneAndParsesBack()
    {
        Span<char> buffer = stackalloc char[16];
        FeatureBitmask256.Empty.TryFormat(buffer, out int written).Should().BeTrue();
        new string(buffer.Slice(0, written)).Should().Be("None");

        FeatureBitmask256.TryParse("none", out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Should().Be(FeatureBitmask256.Empty);
    }

    [Fact]
    public void TryFormat_SmallDestinationReturnsFalse()
    {
        FeatureBitmask256 mask = SampleMask();
        Span<char> tiny = stackalloc char[4];
        mask.TryFormat(tiny, out int written).Should().BeFalse();
        written.Should().Be(0);

        Span<byte> tinyBytes = stackalloc byte[16];
        mask.TryFormat(tinyBytes, out int bytesWritten, "X").Should().BeFalse();
        bytesWritten.Should().Be(0);
    }

    [Fact]
    public void TryFormat_InvalidFormatThrows()
    {
        char[] buffer = new char[64];
        Action format = () => SampleMask().TryFormat(buffer, out _, "Q");
        format.Should().Throw<FormatException>();
    }

    [Fact]
    public void TryParse_CaseInsensitiveListAndSeparators()
    {
        FeatureBitmask256.TryParse("sse4.1 | popcnt + FMA", out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Contains(SimdFeature.Sse41).Should().BeTrue();
        parsed.Contains(SimdFeature.Popcnt).Should().BeTrue();
        parsed.Contains(SimdFeature.Fma).Should().BeTrue();
    }

    [Fact]
    public void TryParse_NumericTokenRoundTripsUnnamedBit()
    {
        FeatureBitmask256 mask = FeatureBitmask256.Create((SimdFeature)57);
        FeatureBitmask256.TryParse("57", out FeatureBitmask256 parsed).Should().BeTrue();
        parsed.Should().Be(mask);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NotAFeature")]
    [InlineData("SSE2,")]
    [InlineData(",SSE2")]
    public void TryParse_GarbageReturnsFalse(string input)
    {
        FeatureBitmask256.TryParse(input, out FeatureBitmask256 parsed).Should().BeFalse();
        parsed.Should().Be(FeatureBitmask256.Empty);
    }

    [Fact]
    public void TryParse_BadHexReturnsFalse()
    {
        string badHex = new string('G', 16) + "_" + new string('0', 16) + "_" + new string('0', 16) + "_" + new string('0', 16);
        FeatureBitmask256.TryParse(badHex, out _).Should().BeFalse();
    }
}
