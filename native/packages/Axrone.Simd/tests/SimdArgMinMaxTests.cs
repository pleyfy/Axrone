using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Regression tests for the ArgMin/ArgMax vector-region index bug: the lane
/// accumulator does not carry indices, so the extremum index must be resolved
/// back to its first occurrence (with the scalar tail winning only when it is
/// strictly better). Expected values come from a plain scalar reference loop.
/// </summary>
public sealed class SimdArgMinMaxTests
{
    private static nuint ScalarArgMin(ReadOnlySpan<float> source)
    {
        nuint best = 0;
        for (nuint i = 1; i < (nuint)source.Length; i++)
        {
            if (source[(int)i] < source[(int)best])
                best = i;
        }

        return best;
    }

    private static nuint ScalarArgMax(ReadOnlySpan<float> source)
    {
        nuint best = 0;
        for (nuint i = 1; i < (nuint)source.Length; i++)
        {
            if (source[(int)i] > source[(int)best])
                best = i;
        }

        return best;
    }

    [Theory]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(100)]
    [InlineData(131)]
    public void ArgMinArgMax_MatchScalarReference(int length)
    {
        float[] data = new float[length];
        for (int i = 0; i < length; i++)
            data[i] = ((i * 37) % 101) - 50f;

        SimdFloat32.ComputeArgMin(data).Should().Be(ScalarArgMin(data));
        SimdFloat32.ComputeArgMax(data).Should().Be(ScalarArgMax(data));
    }

    [Fact]
    public void ArgMin_ExtremumInsideVectorRegion()
    {
        float[] data = new float[100];
        Array.Fill(data, 5f);
        data[37] = -3f;
        data[73] = 99f;

        SimdFloat32.ComputeArgMin(data).Should().Be(37);
        SimdFloat32.ComputeArgMax(data).Should().Be(73);
    }

    [Fact]
    public void ArgMin_TailExtremumWins()
    {
        float[] data = new float[100];
        Array.Fill(data, 5f);
        data[99] = -1f;
        data[98] = 42f;

        SimdFloat32.ComputeArgMin(data).Should().Be(99);
        SimdFloat32.ComputeArgMax(data).Should().Be(98);
    }

    [Fact]
    public void ArgMin_TieKeepsFirstOccurrence()
    {
        float[] data = new float[100];
        Array.Fill(data, 5f);
        data[10] = -3f;
        data[50] = -3f;
        data[20] = 9f;
        data[60] = 9f;

        SimdFloat32.ComputeArgMin(data).Should().Be(10);
        SimdFloat32.ComputeArgMax(data).Should().Be(20);
    }

    [Fact]
    public void ArgMin_AtBoundaries()
    {
        float[] ascending = new float[100];
        float[] descending = new float[100];
        for (int i = 0; i < 100; i++)
        {
            ascending[i] = i;
            descending[i] = 100 - i;
        }

        SimdFloat32.ComputeArgMin(ascending).Should().Be(0);
        SimdFloat32.ComputeArgMax(ascending).Should().Be(99);
        SimdFloat32.ComputeArgMin(descending).Should().Be(99);
        SimdFloat32.ComputeArgMax(descending).Should().Be(0);
    }

    [Fact]
    public void ArgMin_AllEqualReturnsZero()
    {
        float[] data = new float[100];
        Array.Fill(data, 7f);

        SimdFloat32.ComputeArgMin(data).Should().Be(0);
        SimdFloat32.ComputeArgMax(data).Should().Be(0);
    }

    [Fact]
    public void ArgMin_NaNFirstElementKeepsLegacyZero()
    {
        float[] data = new float[100];
        data[0] = float.NaN;
        for (int i = 1; i < 100; i++)
            data[i] = i;

        SimdFloat32.ComputeArgMin(data).Should().Be(0);
    }

    [Fact]
    public void ArgMinArgMax_EmptyThrows()
    {
        Action argMin = () => SimdFloat32.ComputeArgMin(ReadOnlySpan<float>.Empty);
        argMin.Should().Throw<InvalidOperationException>();
        Action argMax = () => SimdFloat32.ComputeArgMax(ReadOnlySpan<float>.Empty);
        argMax.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ArgMin_DoubleFacade()
    {
        double[] data = new double[100];
        Array.Fill(data, 5.0);
        data[55] = -2.0;
        data[71] = 44.0;

        SimdFloat64.ComputeArgMin(data).Should().Be(55);
        SimdFloat64.ComputeArgMax(data).Should().Be(71);
    }
}
