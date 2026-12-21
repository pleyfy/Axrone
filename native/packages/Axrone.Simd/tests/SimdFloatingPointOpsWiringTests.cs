using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Pins the semantics chosen when the remaining float ops were routed through
/// the vector driver: canonical sign-flip negation (including signed zero),
/// legacy scalar NaN formulas for short spans, hardware vector NaN behaviour
/// for wide spans, and reduction parity against scalar references.
/// </summary>
public sealed class SimdFloatingPointOpsWiringTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(100)]
    public void VectorNegate_SignedZeroIsCanonicalSignFlip(int length)
    {
        float[] positiveZero = new float[length];
        float[] negativeZero = new float[length];
        Array.Fill(negativeZero, -0f);
        float[] dst = new float[length];

        SimdFloat32.VectorNegate(positiveZero, dst);
        foreach (float value in dst)
            BitConverter.SingleToInt32Bits(value).Should().Be(int.MinValue, "-0f bit pattern: +0 negates to -0 in every tier");

        SimdFloat32.VectorNegate(negativeZero, dst);
        foreach (float value in dst)
            BitConverter.SingleToInt32Bits(value).Should().Be(0, "+0 bit pattern: -0 negates to +0 in every tier");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(100)]
    public void VectorFms_MatchesSeparateMultiplySubtract(int length)
    {
        float[] a = new float[length];
        float[] b = new float[length];
        float[] c = new float[length];
        float[] dst = new float[length];
        for (int i = 0; i < length; i++)
        {
            a[i] = i * 0.5f - 3f;
            b[i] = 1.25f + (i % 5);
            c[i] = i - length * 0.25f;
        }

        SimdFloat32.VectorFms(a, b, c, dst);

        for (int i = 0; i < length; i++)
            dst[i].Should().Be((a[i] * b[i]) - c[i]);
    }

    [Fact]
    public void ElementWiseMinMax_ShortSpanNaNFollowsLegacyScalarFormula()
    {
        float[] left = [float.NaN, 1f, 5f];
        float[] right = [2f, float.NaN, 3f];
        float[] max = new float[3];
        float[] min = new float[3];

        SimdFloat32.ElementWiseMax(left, right, max);
        SimdFloat32.ElementWiseMin(left, right, min);

        // Legacy scalar formulas: max = l > r ? l : r, min = l < r ? l : r.
        max[0].Should().Be(2f);
        float.IsNaN(max[1]).Should().BeTrue();
        max[2].Should().Be(5f);
        min[0].Should().Be(2f);
        float.IsNaN(min[1]).Should().BeTrue();
        min[2].Should().Be(3f);
    }

    [Fact]
    public void ElementWiseMinMax_LongSpanNaNPropagatesLikeLegacyVectorPath()
    {
        float[] left = new float[100];
        float[] right = new float[100];
        Array.Fill(left, float.NaN);
        Array.Fill(right, 2f);
        float[] max = new float[100];
        float[] min = new float[100];

        SimdFloat32.ElementWiseMax(left, right, max);
        SimdFloat32.ElementWiseMin(left, right, min);

        // The legacy vector tiers used the same Vector.Min/Max intrinsics, which
        // propagate NaN on this runtime; the driver preserves that behaviour
        // uniformly (the scalar tail's select formula also yields the right
        // operand only when the left is finite, and NaN here either way).
        foreach (float v in max)
            float.IsNaN(v).Should().BeTrue();
        foreach (float v in min)
            float.IsNaN(v).Should().BeTrue();
    }

    [Fact]
    public void VectorClamp_NaNByTierMatchesLegacyBehaviour()
    {
        float[] shortInput = [float.NaN, 0.5f, 99f];
        float[] shortDst = new float[3];
        SimdFloat32.VectorClamp(shortInput, -1f, 2f, shortDst);
        float.IsNaN(shortDst[0]).Should().BeTrue("scalar formula preserves NaN");
        shortDst[1].Should().Be(0.5f);
        shortDst[2].Should().Be(2f);

        float[] longInput = new float[100];
        Array.Fill(longInput, float.NaN);
        float[] longDst = new float[100];
        SimdFloat32.VectorClamp(longInput, -1f, 2f, longDst);
        foreach (float v in longDst)
            float.IsNaN(v).Should().BeTrue("Vector.Clamp propagates NaN on this runtime, in vector tiers and scalar tail alike (legacy behaviour, preserved)");
    }

    [Fact]
    public void WiredReductions_MatchScalarReferences()
    {
        float[] data = [1f, -2f, 3.5f, 4f, -5.5f, 6f, 7.25f, -8f, 9f, 10.5f, -11f, 12f, 13.5f, -14f, 15f, 16.25f, -17f, 18f, 19.5f, -20f];

        float sum = 0f;
        float sumSq = 0f;
        foreach (float v in data)
        {
            sum += v;
            sumSq += v * v;
        }

        float mean = sum / data.Length;
        float variance = 0f;
        foreach (float v in data)
        {
            float d = v - mean;
            variance += d * d;
        }
        variance /= data.Length;

        SimdFloat32.ComputeSum(data).Should().BeApproximately(sum, 1e-4f);
        SimdFloat32.ComputeSumOfSquares(data).Should().BeApproximately(sumSq, sumSq * 1e-5f);
        SimdFloat32.ComputeMean(data).Should().BeApproximately(mean, 1e-5f);
        SimdFloat32.ComputeVariance(data).Should().BeApproximately(variance, variance * 1e-4f);
        SimdFloat32.ComputeStdDev(data).Should().BeApproximately(MathF.Sqrt(variance), MathF.Sqrt(variance) * 1e-4f);
    }

    [Fact]
    public void ComputeProduct_ExactAndEmptyContracts()
    {
        SimdFloat32.ComputeProduct([]).Should().Be(1f);
        SimdFloat32.ComputeSum([]).Should().Be(0f);
        SimdFloat32.ComputeMean([]).Should().Be(0f);
        SimdFloat32.ComputeVariance([]).Should().Be(0f);

        float[] smallInts = [1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f];
        SimdFloat32.ComputeProduct(smallInts).Should().Be(3628800f);

        float[] powers = new float[16];
        Array.Fill(powers, 2f);
        SimdFloat32.ComputeProduct(powers).Should().Be(65536f);
    }

    [Fact]
    public void ComputeLinfNorm_FiniteParityAndNaNPropagation()
    {
        SimdFloat32.ComputeLinfNorm([1f, -7.5f, 3f, -2f]).Should().Be(7.5f);
        SimdFloat32.ComputeLinfNorm(ReadOnlySpan<float>.Empty).Should().Be(0f);

        // Decision: NaN propagates (consistent with Min/Max reductions), where
        // the legacy ladder silently ignored NaN via > comparisons.
        float.IsNaN(SimdFloat32.ComputeLinfNorm([1f, float.NaN, 3f])).Should().BeTrue();

        float[] longData = new float[100];
        Array.Fill(longData, 2f);
        longData[50] = float.NaN;
        float.IsNaN(SimdFloat32.ComputeLinfNorm(longData)).Should().BeTrue();
    }
}
