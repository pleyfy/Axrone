using System.Runtime.Intrinsics;
using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Characterization tests for the policy-driven vector driver: every op is
/// checked against a plain scalar reference loop so tier selection, odd
/// lengths and aliasing fallbacks cannot silently change results.
/// </summary>
public sealed class SimdVectorDriverTests
{
    private static float[] FloatData(int length, int seed)
    {
        var data = new float[length];
        for (int i = 0; i < length; i++)
            data[i] = (((i * 37) + (seed * 101)) % 997) / 100f - 4.97f;
        return data;
    }

    private static float[] DivisorData(int length)
    {
        var data = new float[length];
        for (int i = 0; i < length; i++)
            data[i] = 0.5f + ((i * 53) % 89) / 10f;
        return data;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(100)]
    [InlineData(131)]
    public void BinaryOps_MatchScalarReference(int length)
    {
        float[] left = FloatData(length, 1);
        float[] right = FloatData(length, 2);
        float[] add = new float[length];
        float[] sub = new float[length];
        float[] mul = new float[length];
        float[] min = new float[length];
        float[] max = new float[length];

        SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(left, right, add);
        SimdVectorDriver.Binary<MaxWidthPolicy, float, SubtractOp<float>>(left, right, sub);
        SimdVectorDriver.Binary<MaxWidthPolicy, float, MultiplyOp<float>>(left, right, mul);
        SimdVectorDriver.Binary<MaxWidthPolicy, float, MinOp<float, StrictMathPolicy>>(left, right, min);
        SimdVectorDriver.Binary<MaxWidthPolicy, float, MaxOp<float, StrictMathPolicy>>(left, right, max);

        for (int i = 0; i < length; i++)
        {
            add[i].Should().Be(left[i] + right[i]);
            sub[i].Should().Be(left[i] - right[i]);
            mul[i].Should().Be(left[i] * right[i]);
            min[i].Should().Be(MathF.Min(left[i], right[i]));
            max[i].Should().Be(MathF.Max(left[i], right[i]));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(131)]
    public void DivideAndUnaryOps_MatchScalarReference(int length)
    {
        float[] data = FloatData(length, 3);
        float[] divisors = DivisorData(length);
        float[] quotient = new float[length];
        float[] abs = new float[length];
        float[] neg = new float[length];
        float[] scaled = new float[length];
        float[] clamped = new float[length];

        SimdVectorDriver.Binary<MaxWidthPolicy, float, DivideOp<float>>(data, divisors, quotient);
        SimdVectorDriver.Unary<MaxWidthPolicy, float, AbsOp<float>>(data, abs);
        SimdVectorDriver.Unary<MaxWidthPolicy, float, NegateOp<float>>(data, neg);
        SimdVectorDriver.UnaryScalar<MaxWidthPolicy, float, ScaleOp<float>>(data, 2.5f, 0f, scaled);
        SimdVectorDriver.UnaryScalar<MaxWidthPolicy, float, ClampOp<float, StrictMathPolicy>>(data, -1.25f, 1.75f, clamped);

        for (int i = 0; i < length; i++)
        {
            quotient[i].Should().Be(data[i] / divisors[i]);
            abs[i].Should().Be(MathF.Abs(data[i]));
            neg[i].Should().Be(-data[i]);
            scaled[i].Should().Be(data[i] * 2.5f);
            clamped[i].Should().Be(Math.Clamp(data[i], -1.25f, 1.75f));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(131)]
    public void FusedOps_MatchScalarReference(int length)
    {
        float[] a = FloatData(length, 4);
        float[] b = FloatData(length, 5);
        float[] c = FloatData(length, 6);
        float[] fma = new float[length];
        float[] fms = new float[length];
        float[] lerp = new float[length];
        float[] transform = new float[length];
        float[] axpy = new float[length];

        SimdVectorDriver.Ternary<MaxWidthPolicy, float, FmaOp<float, StrictMathPolicy>>(a, b, c, fma);
        SimdVectorDriver.Ternary<MaxWidthPolicy, float, FmsOp<float>>(a, b, c, fms);
        SimdVectorDriver.BinaryScalar<MaxWidthPolicy, float, LerpOp<float, FastMathPolicy>>(a, b, 0.37f, lerp);
        SimdVectorDriver.UnaryScalar<MaxWidthPolicy, float, MultiplyAddScalarOp<float, FastMathPolicy>>(a, 1.5f, -0.25f, transform);
        SimdVectorDriver.BinaryScalar<MaxWidthPolicy, float, AxpyOp<float, FastMathPolicy>>(a, b, 2f, axpy);

        bool fused = SimdRuntime.IsSupported(SimdFeature.Fma);
        for (int i = 0; i < length; i++)
        {
            float expectedFma = fused
                ? MathF.FusedMultiplyAdd(a[i], b[i], c[i])
                : (a[i] * b[i]) + c[i];
            fma[i].Should().BeApproximately(expectedFma, 1e-6f);
            fms[i].Should().Be((a[i] * b[i]) - c[i]);
            lerp[i].Should().Be(a[i] + ((b[i] - a[i]) * 0.37f));
            transform[i].Should().Be((a[i] * 1.5f) - 0.25f);
            axpy[i].Should().Be((2f * a[i]) + b[i]);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(100)]
    [InlineData(131)]
    public void Reductions_MatchScalarReference(int length)
    {
        float[] a = FloatData(length, 7);
        float[] b = FloatData(length, 8);

        float sum = 0f, sumSq = 0f, sumAbs = 0f, dot = 0f, distSq = 0f, manhattan = 0f;
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < length; i++)
        {
            sum += a[i];
            sumSq += a[i] * a[i];
            sumAbs += MathF.Abs(a[i]);
            dot += a[i] * b[i];
            float d = a[i] - b[i];
            distSq += d * d;
            manhattan += MathF.Abs(d);
            min = MathF.Min(min, a[i]);
            max = MathF.Max(max, a[i]);
        }

        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, SumAggregateOp<float>>(a)
            .Should().BeApproximately(sum, MathF.Max(1e-3f, MathF.Abs(sum) * 1e-5f));
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, SumOfSquaresAggregateOp<float, StrictMathPolicy>>(a)
            .Should().BeApproximately(sumSq, MathF.Max(1e-3f, sumSq * 1e-5f));
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, SumOfAbsAggregateOp<float>>(a)
            .Should().BeApproximately(sumAbs, MathF.Max(1e-3f, sumAbs * 1e-5f));
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, MinAggregateOp<float, StrictMathPolicy>>(a)
            .Should().Be(min);
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, MaxAggregateOp<float, StrictMathPolicy>>(a)
            .Should().Be(max);
        SimdVectorDriver.ReduceBinary<MaxWidthPolicy, float, DotAggregateOp<float, StrictMathPolicy>>(a, b)
            .Should().BeApproximately(dot, MathF.Max(1e-3f, MathF.Abs(dot) * 1e-5f));
        SimdVectorDriver.ReduceBinary<MaxWidthPolicy, float, DistanceSquaredAggregateOp<float, StrictMathPolicy>>(a, b)
            .Should().BeApproximately(distSq, MathF.Max(1e-3f, distSq * 1e-5f));
        SimdVectorDriver.ReduceBinary<MaxWidthPolicy, float, ManhattanDistanceAggregateOp<float>>(a, b)
            .Should().BeApproximately(manhattan, MathF.Max(1e-3f, manhattan * 1e-5f));
    }

    [Fact]
    public void Reductions_EmptySpanContract()
    {
        float[] empty = [];
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, SumAggregateOp<float>>(empty).Should().Be(0f);
        SimdVectorDriver.ReduceBinary<MaxWidthPolicy, float, DotAggregateOp<float, StrictMathPolicy>>(empty, empty).Should().Be(0f);
        Action min = () => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, float, MinAggregateOp<float, StrictMathPolicy>>(empty);
        min.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CosineSimilarity_KnownAngles()
    {
        SimdVectorDriver.CosineSimilarity<MaxWidthPolicy, float, StrictMathPolicy>([1f, 2f, 3f], [2f, 4f, 6f])
            .Should().BeApproximately(1f, 1e-5f);
        SimdVectorDriver.CosineSimilarity<MaxWidthPolicy, float, StrictMathPolicy>([1f, 0f], [0f, 1f])
            .Should().BeApproximately(0f, 1e-6f);
        SimdVectorDriver.CosineSimilarity<MaxWidthPolicy, float, StrictMathPolicy>([1f, 0f], [-1f, 0f])
            .Should().BeApproximately(-1f, 1e-5f);
        SimdVectorDriver.CosineSimilarity<MaxWidthPolicy, float, StrictMathPolicy>([0f, 0f], [1f, 1f])
            .Should().Be(0f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(131)]
    public void ScalarWidthPolicy_MatchesScalarReferenceExactly(int length)
    {
        float[] left = FloatData(length, 11);
        float[] right = FloatData(length, 12);
        float[] result = new float[length];

        SimdVectorDriver.Binary<ScalarWidthPolicy, float, AddOp<float>>(left, right, result);

        for (int i = 0; i < length; i++)
            result[i].Should().Be(left[i] + right[i]);
    }

    [Fact]
    public void Binary_ForwardUnsafeOverlap_ReadsOriginalValues()
    {
        float[] buffer = FloatData(65, 13);
        float[] snapshot = buffer.ToArray();
        float[] ones = new float[64];
        Array.Fill(ones, 1f);

        // Destination starts one element after the source: a forward pass would
        // read cells it already overwrote, so the driver must go backwards.
        SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(
            buffer.AsSpan(0, 64), ones, buffer.AsSpan(1, 64));

        for (int i = 0; i < 64; i++)
            buffer[i + 1].Should().Be(snapshot[i] + 1f);
    }

    [Fact]
    public void Validation_ThrowsOnBadShapes()
    {
        Action shortDestination = () => SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(
            new float[8], new float[8], new float[4]);
        shortDestination.Should().Throw<ArgumentException>();

        Action mismatched = () => SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(
            new float[8], new float[4], new float[8]);
        mismatched.Should().Throw<ArgumentException>();

        Action dotMismatch = () => SimdVectorDriver.ReduceBinary<MaxWidthPolicy, float, DotAggregateOp<float, StrictMathPolicy>>(
            new float[8], new float[4]);
        dotMismatch.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void DoubleAndInt_SpotChecks()
    {
        double[] dLeft = [1.5, -2.25, 3.0, 4.5, 5.25, 6.0, 7.5, 8.0, 9.25];
        double[] dRight = [0.5, 0.25, -1.0, 2.0, 0.75, 1.5, -0.5, 3.0, 1.25];
        double[] dSum = new double[9];
        SimdVectorDriver.Binary<MaxWidthPolicy, double, AddOp<double>>(dLeft, dRight, dSum);
        for (int i = 0; i < 9; i++)
            dSum[i].Should().Be(dLeft[i] + dRight[i]);

        int[] ints = [5, -3, 8, 1, 9, -2, 7, 4, 0, 6];
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, int, SumAggregateOp<int>>(ints).Should().Be(35);
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, int, MinAggregateOp<int, StrictMathPolicy>>(ints).Should().Be(-3);
        SimdVectorDriver.ReduceUnary<MaxWidthPolicy, int, MaxAggregateOp<int, StrictMathPolicy>>(ints).Should().Be(9);
    }

    [Fact]
    public void MemoryAbi_AlignOfMatchesNaturalAlignment()
    {
        SimdMemoryAbi.AlignOf<byte>().Should().Be(1);
        SimdMemoryAbi.AlignOf<float>().Should().Be(4);
        SimdMemoryAbi.AlignOf<double>().Should().Be(8);
        SimdMemoryAbi.AlignOf<Vector128<float>>().Should().Be(16);
        SimdMemoryAbi.TryAlignUp(nuint.MaxValue, 64, out _).Should().BeFalse();
        SimdMemoryAbi.TryAlignUp(65, 64, out nuint aligned).Should().BeTrue();
        aligned.Should().Be(128);
    }
}
