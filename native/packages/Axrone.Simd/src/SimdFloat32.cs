namespace Axrone.Simd;

public static unsafe partial class SimdFloat32
{
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorAdd(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorAdd(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorSubtract(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorSubtract(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorMultiply(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorMultiply(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorDivide(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorDivide(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorNegate(ReadOnlySpan<float> source, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorNegate(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorAbs(ReadOnlySpan<float> source, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorAbs(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void TransformLinear(ReadOnlySpan<float> source, float multiplier, float offset, Span<float> destination)
        => SimdFloatingPointOps<float>.TransformLinear(source, multiplier, offset, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorFma(ReadOnlySpan<float> a, ReadOnlySpan<float> b, ReadOnlySpan<float> c, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorFma(a, b, c, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorFms(ReadOnlySpan<float> a, ReadOnlySpan<float> b, ReadOnlySpan<float> c, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorFms(a, b, c, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorLerp(ReadOnlySpan<float> a, ReadOnlySpan<float> b, float t, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorLerp(a, b, t, destination);

    /// <summary>
    /// <c>destination = alpha * x + y</c> element-wise, as a separate multiply-add.
    /// Capped at the 256-bit tier by measurement: contiguous 512-bit passes
    /// clocked ~2x slower than 256-bit on the AVX-512 test machine (frequency
    /// downclock; see the Batching IntegrateVelocity notes in Axrone.Batching).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Axpy(float alpha, ReadOnlySpan<float> x, ReadOnlySpan<float> y, Span<float> destination)
        => SimdVectorDriver.BinaryScalar<Avx2WidthPolicy, float, AxpyOp<float, FastMathPolicy>>(x, y, alpha, destination);

    /// <summary>Multiplies every element by <paramref name="scale"/> in place.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Scale(Span<float> source, float scale)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, float, ScaleOp<float>>(source, scale, 0f, source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorClamp(ReadOnlySpan<float> source, float min, float max, Span<float> destination)
        => SimdFloatingPointOps<float>.VectorClamp(source, min, max, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeSum(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeSum(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMax(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.ElementWiseMax(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMin(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
        => SimdFloatingPointOps<float>.ElementWiseMin(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeMean(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeMean(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeVariance(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeVariance(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeStdDev(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeStdDev(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeSumOfSquares(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeSumOfSquares(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ComputeProduct(ReadOnlySpan<float> source)
        => SimdFloatingPointOps<float>.ComputeProduct(source);
}
