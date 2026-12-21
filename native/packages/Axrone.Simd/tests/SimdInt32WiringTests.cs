using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Pins integer edge semantics after routing SimdInt32 through the driver:
/// two's-complement wrap in vector tiers, Abs/Negate of int.MinValue, and the
/// corrected destination-span validation order (legacy unary ops passed the
/// spans reversed, rejecting longer destinations and allowing short ones).
/// </summary>
public sealed class SimdInt32WiringTests
{
    [Fact]
    public void AddMultiply_OverflowWrapsInVectorTier()
    {
        int[] left = new int[128];
        int[] right = new int[128];
        left[0] = int.MaxValue;
        right[0] = 1;
        int[] sum = new int[128];
        SimdInt32.Add(left, right, sum);
        sum[0].Should().Be(int.MinValue);

        right[0] = 2;
        int[] product = new int[128];
        SimdInt32.Multiply(left, right, product);
        product[0].Should().Be(-2);
    }

    [Fact]
    public void SumAndDot_OverflowWrapsModulo256()
    {
        int[] data = new int[128];
        data[0] = int.MaxValue;
        data[1] = 1;
        SimdInt32.ComputeSum(data).Should().Be(int.MinValue);

        int[] right = new int[128];
        right[0] = 2;
        SimdInt32.ComputeDotProduct(data, right).Should().Be(-2);
    }

    [Fact]
    public void AbsAndNegate_IntMinValueWrapsInVectorTier()
    {
        int[] data = new int[100];
        Array.Fill(data, -5);
        data[0] = int.MinValue;
        int[] dst = new int[100];

        SimdInt32.Abs(data, dst);
        dst[0].Should().Be(int.MinValue, "PABSD wraps int.MinValue to itself");
        dst[1].Should().Be(5);

        SimdInt32.Negate(data, dst);
        dst[0].Should().Be(int.MinValue, "two's complement negation wraps int.MinValue to itself");
        dst[1].Should().Be(5);
    }

    [Fact]
    public void UnaryValidation_LongerDestinationAcceptedShorterRejected()
    {
        int[] source = [1, -2, 3];
        int[] longer = new int[5];
        SimdInt32.Negate(source, longer);
        longer.AsSpan(0, 3).ToArray().Should().Equal(-1, 2, -3);

        Action shortDestination = () => SimdInt32.Negate(source, new int[2]);
        shortDestination.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(100)]
    public void BitwiseOps_MatchScalarReference(int length)
    {
        int[] left = new int[length];
        int[] right = new int[length];
        int[] and = new int[length];
        int[] or = new int[length];
        int[] xor = new int[length];
        int[] not = new int[length];
        for (int i = 0; i < length; i++)
        {
            left[i] = (i * 37) - 50;
            right[i] = (i * 11) + 7;
        }

        SimdInt32.VectorAnd(left, right, and);
        SimdInt32.VectorOr(left, right, or);
        SimdInt32.VectorXor(left, right, xor);
        SimdInt32.BitwiseNot(left, not);

        for (int i = 0; i < length; i++)
        {
            and[i].Should().Be(left[i] & right[i]);
            or[i].Should().Be(left[i] | right[i]);
            xor[i].Should().Be(left[i] ^ right[i]);
            not[i].Should().Be(~left[i]);
        }
    }

    [Fact]
    public void TransformLinearAndFma_OverflowWrapsInVectorTier()
    {
        int[] data = new int[128];
        data[0] = int.MaxValue;
        int[] transformed = new int[128];
        SimdInt32.TransformLinear(data, 2, 1, transformed);
        transformed[0].Should().Be(-1);

        int[] onesTimesTwo = new int[128];
        Array.Fill(onesTimesTwo, 2);
        int[] ones = new int[128];
        Array.Fill(ones, 1);
        int[] fma = new int[128];
        SimdInt32.VectorFma(data, onesTimesTwo, ones, fma);
        fma[0].Should().Be(-1);
    }
}
