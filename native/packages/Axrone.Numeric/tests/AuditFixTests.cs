namespace Axrone.Numeric.Tests;

using FluentAssertions;
using Xunit;

public class AuditFixTests
{
    [Fact]
    public void Plane_Transform_WithSingularMatrix_Throws_AndTryReturnsFalse()
    {
        Plane plane = new(new Vec3(0f, 1f, 0f), -5f);
        Mat4 singular = Mat4.Zero;

        Plane.TryTransform(plane, singular, out Plane result).Should().BeFalse();
        result.Should().Be(default(Plane));

        Action transform = () => Plane.Transform(plane, singular);
        transform.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Plane_TryTransform_RoundTripsIdentity()
    {
        Plane plane = new(Vec3.Normalize(new Vec3(1f, 2f, 3f)), 4f);
        Plane.TryTransform(plane, Mat4.Identity, out Plane result).Should().BeTrue();
        result.Normal.X.Should().BeApproximately(plane.Normal.X, 1e-6f);
        result.Normal.Y.Should().BeApproximately(plane.Normal.Y, 1e-6f);
        result.Normal.Z.Should().BeApproximately(plane.Normal.Z, 1e-6f);
        result.D.Should().BeApproximately(4f, 1e-6f);
    }

    [Fact]
    public void Slerp_DirectPath_KeepsUnitLength_WhenDotIsNegative()
    {
        // 170-degree rotation about X, negated so both paths share the rotation
        // but the raw dot product with Identity is negative.
        float half = MathF.PI * (170f / 360f);
        Quat rotated = new(MathF.Sin(half), 0f, 0f, MathF.Cos(half));
        Quat negated = new(-rotated.X, -rotated.Y, -rotated.Z, -rotated.W);

        foreach (float t in new[] { 0.25f, 0.5f, 0.75f })
        {
            Quat direct = Quat.Slerp<DirectPathPolicy>(Quat.Identity, negated, t);
            direct.Length().Should().BeApproximately(1f, 1e-5f);

            Quat shortest = Quat.Slerp<ShortestPathPolicy>(Quat.Identity, negated, t);
            shortest.Length().Should().BeApproximately(1f, 1e-5f);
        }
    }

    [Fact]
    public void Blend_NonSeparableModes_FollowW3C()
    {
        Rgba128Float red = new(1f, 0f, 0f, 1f);
        Rgba128Float blue = new(0f, 0f, 1f, 1f);

        Rgba128Float hue = ColorBlending.Blend(red, blue, ColorBlendMode.Hue);
        hue.R.Should().BeApproximately(0.2135f, 1e-3f);
        hue.G.Should().BeApproximately(0.2135f, 1e-3f);
        hue.B.Should().BeApproximately(1f, 1e-3f);

        Rgba128Float luminosity = ColorBlending.Blend(red, blue, ColorBlendMode.Luminosity);
        luminosity.R.Should().BeApproximately(0.3667f, 1e-3f);
        luminosity.G.Should().BeApproximately(0f, 1e-3f);
        luminosity.B.Should().BeApproximately(0f, 1e-3f);

        ColorBlending.Blend(red, blue, ColorBlendMode.Saturation).Should().Be(red);
    }

    [Fact]
    public void NamedColors_MatchColorsPalette()
    {
        ColorOps.GetNamedColor("green").Should().Be(Colors.Green);
        ColorOps.GetNamedColor("lime").Should().Be(Colors.Lime);
        ColorOps.GetNamedColor("lightgray").Should().Be(Colors.LightGray);
        ColorOps.GetNamedColor("darkgray").Should().Be(Colors.DarkGray);
        ColorOps.GetNamedColor("orange").Should().Be(Colors.Orange);
    }

    [Fact]
    public void NamedColor_SpanLookup_IsAllocationFreeAndCaseInsensitive()
    {
        ColorOps.TryGetNamedColor("  Light Gray ".AsSpan(), out Rgba32 gray).Should().BeTrue();
        gray.Should().Be(Colors.LightGray);

        ColorOps.TryGetNamedColor("PURPLE".AsSpan(), out Rgba32 purple).Should().BeTrue();
        purple.Should().Be(Colors.Purple);

        ColorOps.TryGetNamedColor(new string('x', 200).AsSpan(), out _).Should().BeFalse();
    }

    [Fact]
    public void GenerateHarmony_SpanOverload_WritesAndValidates()
    {
        Rgba128Float[] destination = new Rgba128Float[3];
        int written = ColorOps.GenerateHarmony(new Rgba128Float(1f, 0f, 0f, 1f), ColorHarmonyType.Triadic, 5, destination);
        written.Should().Be(3);
        destination[0].Should().Be(new Rgba128Float(1f, 0f, 0f, 1f));

        Action tooSmall = () => ColorOps.GenerateHarmony(new Rgba128Float(1f, 0f, 0f, 1f), ColorHarmonyType.Triadic, 5, destination.AsSpan()[..2]);
        tooSmall.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Mat4_Invert_AcceptsTinyButWellConditionedScale()
    {
        Mat4 tiny = Mat4.CreateScale(1e-8f);
        tiny.Invert(out Mat4 inverse).Should().BeTrue();
        inverse.M11.Should().BeApproximately(1e8f, 1f);
    }

    [Fact]
    public void Mat4_Invert_RejectsNearSingularHugeScale()
    {
        // Row 1 is row 0 scaled by 1 (duplicate), blown up to huge magnitude:
        // determinant is exactly zero regardless of scale.
        Mat4 duplicate = new(
            1e20f, 2e20f, 3e20f, 4e20f,
            1e20f, 2e20f, 3e20f, 4e20f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f);
        duplicate.Invert(out _).Should().BeFalse();
    }

    [Fact]
    public void Vec3_ScalarIndexOf_MatchesVec2Semantics()
    {
        Vec3 v = new(10f, 20f, 30f);
        Vec3.IndexOf(v, 20f).Should().Be(1);
        Vec3.IndexOf(v, 99f).Should().Be(-1);
        Vec3.LastIndexOf(new Vec3(7f, 7f, 7f), 7f).Should().Be(2);
    }

    [Fact]
    public void Vec3_EqualityOperators_WorkThroughGenericConstraint()
    {
        AreEqual(new Vec3(1f, 2f, 3f), new Vec3(1f, 2f, 3f)).Should().BeTrue();
        AreEqual(new Vec3(1f, 2f, 3f), new Vec3(1f, 2f, 4f)).Should().BeFalse();

        static bool AreEqual<T>(T left, T right)
            where T : System.Numerics.IEqualityOperators<T, T, bool> =>
            left == right;
    }
}
