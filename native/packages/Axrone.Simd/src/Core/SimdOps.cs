namespace Axrone.Simd;

/// <summary>Unary element operation with scalar and 512/256/128-bit forms.</summary>
internal interface IUnaryOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Invoke(Vector512<T> x);
    static abstract Vector256<T> Invoke(Vector256<T> x);
    static abstract Vector128<T> Invoke(Vector128<T> x);
    static abstract T Invoke(T x);
}

/// <summary>Unary operation with two scalar parameters (scale/bias, clamp bounds).</summary>
internal interface IUnaryScalarOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Invoke(Vector512<T> x, Vector512<T> s0, Vector512<T> s1);
    static abstract Vector256<T> Invoke(Vector256<T> x, Vector256<T> s0, Vector256<T> s1);
    static abstract Vector128<T> Invoke(Vector128<T> x, Vector128<T> s0, Vector128<T> s1);
    static abstract T Invoke(T x, T s0, T s1);
}

/// <summary>Binary element operation.</summary>
internal interface IBinaryOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Invoke(Vector512<T> x, Vector512<T> y);
    static abstract Vector256<T> Invoke(Vector256<T> x, Vector256<T> y);
    static abstract Vector128<T> Invoke(Vector128<T> x, Vector128<T> y);
    static abstract T Invoke(T x, T y);
}

/// <summary>Binary operation with one scalar parameter (scale, lerp factor).</summary>
internal interface IBinaryScalarOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Invoke(Vector512<T> x, Vector512<T> y, Vector512<T> scalar);
    static abstract Vector256<T> Invoke(Vector256<T> x, Vector256<T> y, Vector256<T> scalar);
    static abstract Vector128<T> Invoke(Vector128<T> x, Vector128<T> y, Vector128<T> scalar);
    static abstract T Invoke(T x, T y, T scalar);
}

/// <summary>Ternary operation (fused multiply-add/subtract).</summary>
internal interface ITernaryOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Invoke(Vector512<T> a, Vector512<T> b, Vector512<T> c);
    static abstract Vector256<T> Invoke(Vector256<T> a, Vector256<T> b, Vector256<T> c);
    static abstract Vector128<T> Invoke(Vector128<T> a, Vector128<T> b, Vector128<T> c);
    static abstract T Invoke(T a, T b, T c);
}

/// <summary>Unary reduction with per-width accumulation and horizontal finalization.</summary>
internal interface IAggregateUnaryOp<T> where T : unmanaged
{
    /// <summary>Gets the identity element used to seed accumulators (empty-input result for non-seeded ops).</summary>
    static abstract T Identity { get; }
    static abstract bool UsesElementSeed { get; }
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x);
    static abstract Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x);
    static abstract Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x);
    static abstract T Accumulate(T acc, T x);
    static abstract Vector512<T> Combine(Vector512<T> left, Vector512<T> right);
    static abstract Vector256<T> Combine(Vector256<T> left, Vector256<T> right);
    static abstract Vector128<T> Combine(Vector128<T> left, Vector128<T> right);
    static abstract T Combine(T left, T right);
    static abstract T Horizontal(Vector512<T> acc);
    static abstract T Horizontal(Vector256<T> acc);
    static abstract T Horizontal(Vector128<T> acc);
}

/// <summary>Binary reduction (dot product family) with per-width accumulation.</summary>
internal interface IAggregateBinaryOp<T> where T : unmanaged
{
    static abstract bool SupportsVector { get; }
    static abstract Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x, Vector512<T> y);
    static abstract Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x, Vector256<T> y);
    static abstract Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x, Vector128<T> y);
    static abstract T Accumulate(T acc, T x, T y);
    static abstract T Horizontal(Vector512<T> acc);
    static abstract T Horizontal(Vector256<T> acc);
    static abstract T Horizontal(Vector128<T> acc);
}

internal readonly struct AbsOp<T> : IUnaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x)
        => VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector512.Abs(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x)
        => VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector256.Abs(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x)
        => VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector128.Abs(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x)
    {
        // Float/double keep T.Abs (signed zero clears to +0); integers use the
        // legacy select formula, which wraps int.MinValue in unchecked contexts
        // exactly like the previous SimdInt32.Abs scalar tail did.
        if (typeof(T) == typeof(float))
        {
            float r = MathF.Abs(Unsafe.As<T, float>(ref x));
            return Unsafe.As<float, T>(ref r);
        }

        if (typeof(T) == typeof(double))
        {
            double r = Math.Abs(Unsafe.As<T, double>(ref x));
            return Unsafe.As<double, T>(ref r);
        }

        return x < T.Zero ? -x : x;
    }
}

internal readonly struct NegateOp<T> : IUnaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x) => Vector512.Negate(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x) => Vector256.Negate(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x) => Vector128.Negate(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x) => -x;
}

internal readonly struct SqrtOp<T> : IUnaryOp<T> where T : unmanaged, IRootFunctions<T>
{
    public static bool SupportsVector => VectorPrimitives.IsFloatingPoint<T>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x) => Vector512.Sqrt(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x) => Vector256.Sqrt(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x) => Vector128.Sqrt(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x) => T.Sqrt(x);
}

internal readonly struct ScaleOp<T> : IUnaryScalarOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> s0, Vector512<T> s1) => x * s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> s0, Vector256<T> s1) => x * s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> s0, Vector128<T> s1) => x * s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T s0, T s1) => x * s0;
}

internal readonly struct AddScalarOp<T> : IUnaryScalarOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> s0, Vector512<T> s1) => x + s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> s0, Vector256<T> s1) => x + s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> s0, Vector128<T> s1) => x + s0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T s0, T s1) => x + s0;
}

internal readonly struct ClampOp<T, TMath> : IUnaryScalarOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> s0, Vector512<T> s1)
        => TMath.UseFastNative ? Vector512.ClampNative(x, s0, s1) : Vector512.Clamp(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> s0, Vector256<T> s1)
        => TMath.UseFastNative ? Vector256.ClampNative(x, s0, s1) : Vector256.Clamp(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> s0, Vector128<T> s1)
        => TMath.UseFastNative ? Vector128.ClampNative(x, s0, s1) : Vector128.Clamp(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T s0, T s1)
        => TMath.UseFastNative
            ? VectorPrimitives.MinNativeValue(VectorPrimitives.MaxNativeValue(x, s0), s1)
            : (x < s0 ? s0 : (x > s1 ? s1 : x));
}

internal readonly struct MultiplyAddScalarOp<T, TMath> : IUnaryScalarOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> s0, Vector512<T> s1)
        => VectorPrimitives.Fma512<T, TMath>(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> s0, Vector256<T> s1)
        => VectorPrimitives.Fma256<T, TMath>(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> s0, Vector128<T> s1)
        => VectorPrimitives.Fma128<T, TMath>(x, s0, s1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T s0, T s1)
        => VectorPrimitives.FmaScalar<T, TMath>(x, s0, s1);
}

internal readonly struct AddOp<T> : IBinaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x + y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x + y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x + y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x + y;
}

internal readonly struct SubtractOp<T> : IBinaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x - y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x - y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x - y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x - y;
}

internal readonly struct MultiplyOp<T> : IBinaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x * y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x * y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x * y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x * y;
}

internal readonly struct DivideOp<T> : IBinaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => VectorPrimitives.IsFloatingPoint<T>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x / y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x / y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x / y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x / y;
}

internal readonly struct MinOp<T, TMath> : IBinaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y)
        => TMath.UseFastNative ? Vector512.MinNative(x, y) : Vector512.Min(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y)
        => TMath.UseFastNative ? Vector256.MinNative(x, y) : Vector256.Min(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y)
        => TMath.UseFastNative ? Vector128.MinNative(x, y) : Vector128.Min(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y)
        => TMath.UseFastNative ? VectorPrimitives.MinNativeValue(x, y) : (x < y ? x : y);
}

internal readonly struct MaxOp<T, TMath> : IBinaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y)
        => TMath.UseFastNative ? Vector512.MaxNative(x, y) : Vector512.Max(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y)
        => TMath.UseFastNative ? Vector256.MaxNative(x, y) : Vector256.Max(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y)
        => TMath.UseFastNative ? Vector128.MaxNative(x, y) : Vector128.Max(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y)
        => TMath.UseFastNative ? VectorPrimitives.MaxNativeValue(x, y) : (x > y ? x : y);
}

internal readonly struct AxpyOp<T, TMath> : IBinaryScalarOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y, Vector512<T> scalar)
        => VectorPrimitives.Fma512<T, TMath>(scalar, x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y, Vector256<T> scalar)
        => VectorPrimitives.Fma256<T, TMath>(scalar, x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y, Vector128<T> scalar)
        => VectorPrimitives.Fma128<T, TMath>(scalar, x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y, T scalar)
        => VectorPrimitives.FmaScalar<T, TMath>(scalar, x, y);
}

internal readonly struct LerpOp<T, TMath> : IBinaryScalarOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => VectorPrimitives.IsFloatingPoint<T>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y, Vector512<T> scalar)
        => VectorPrimitives.Fma512<T, TMath>(scalar, y - x, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y, Vector256<T> scalar)
        => VectorPrimitives.Fma256<T, TMath>(scalar, y - x, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y, Vector128<T> scalar)
        => VectorPrimitives.Fma128<T, TMath>(scalar, y - x, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y, T scalar)
        => VectorPrimitives.FmaScalar<T, TMath>(scalar, y - x, x);
}

internal readonly struct FmaOp<T, TMath> : ITernaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> a, Vector512<T> b, Vector512<T> c)
        => VectorPrimitives.Fma512<T, TMath>(a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> a, Vector256<T> b, Vector256<T> c)
        => VectorPrimitives.Fma256<T, TMath>(a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> a, Vector128<T> b, Vector128<T> c)
        => VectorPrimitives.Fma128<T, TMath>(a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T a, T b, T c)
        => VectorPrimitives.FmaScalar<T, TMath>(a, b, c);
}

internal readonly struct FmsOp<T> : ITernaryOp<T> where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> a, Vector512<T> b, Vector512<T> c) => (a * b) - c;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> a, Vector256<T> b, Vector256<T> c) => (a * b) - c;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> a, Vector128<T> b, Vector128<T> c) => (a * b) - c;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T a, T b, T c) => (a * b) - c;
}

internal readonly struct SumAggregateOp<T> : IAggregateUnaryOp<T> where T : unmanaged, INumber<T>
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => false;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x) => acc + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x) => acc + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x) => acc + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x) => acc + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct SumOfSquaresAggregateOp<T, TMath> : IAggregateUnaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => false;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x)
        => VectorPrimitives.Fma512<T, TMath>(x, x, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x)
        => VectorPrimitives.Fma256<T, TMath>(x, x, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x)
        => VectorPrimitives.Fma128<T, TMath>(x, x, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x)
        => VectorPrimitives.FmaScalar<T, TMath>(x, x, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct SumOfAbsAggregateOp<T> : IAggregateUnaryOp<T> where T : unmanaged, INumber<T>
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => false;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector512.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector256.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector128.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x) => acc + T.Abs(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right) => left + right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct MinAggregateOp<T, TMath> : IAggregateUnaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => true;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right)
        => TMath.UseFastNative ? Vector512.MinNative(left, right) : Vector512.Min(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right)
        => TMath.UseFastNative ? Vector256.MinNative(left, right) : Vector256.Min(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right)
        => TMath.UseFastNative ? Vector128.MinNative(left, right) : Vector128.Min(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right)
        => TMath.UseFastNative ? VectorPrimitives.MinNativeValue(left, right) : T.Min(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc)
        => VectorPrimitives.HorizontalMin<T, TMath>(acc);
}

internal readonly struct MaxAggregateOp<T, TMath> : IAggregateUnaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => true;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x) => Combine(acc, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right)
        => TMath.UseFastNative ? Vector512.MaxNative(left, right) : Vector512.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right)
        => TMath.UseFastNative ? Vector256.MaxNative(left, right) : Vector256.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right)
        => TMath.UseFastNative ? Vector128.MaxNative(left, right) : Vector128.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right)
        => TMath.UseFastNative ? VectorPrimitives.MaxNativeValue(left, right) : T.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc)
        => VectorPrimitives.HorizontalMax<T, TMath>(acc);
}

internal readonly struct DotAggregateOp<T, TMath> : IAggregateBinaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x, Vector512<T> y)
        => VectorPrimitives.Fma512<T, TMath>(x, y, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x, Vector256<T> y)
        => VectorPrimitives.Fma256<T, TMath>(x, y, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x, Vector128<T> y)
        => VectorPrimitives.Fma128<T, TMath>(x, y, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x, T y)
        => VectorPrimitives.FmaScalar<T, TMath>(x, y, acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct DistanceSquaredAggregateOp<T, TMath> : IAggregateBinaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x, Vector512<T> y)
    {
        Vector512<T> diff = x - y;
        return VectorPrimitives.Fma512<T, TMath>(diff, diff, acc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x, Vector256<T> y)
    {
        Vector256<T> diff = x - y;
        return VectorPrimitives.Fma256<T, TMath>(diff, diff, acc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x, Vector128<T> y)
    {
        Vector128<T> diff = x - y;
        return VectorPrimitives.Fma128<T, TMath>(diff, diff, acc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x, T y)
    {
        T diff = x - y;
        return VectorPrimitives.FmaScalar<T, TMath>(diff, diff, acc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct ManhattanDistanceAggregateOp<T> : IAggregateBinaryOp<T>
    where T : unmanaged, INumber<T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x, Vector512<T> y)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? Vector512.Max(x, y) - Vector512.Min(x, y) : Vector512.Abs(x - y));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x, Vector256<T> y)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? Vector256.Max(x, y) - Vector256.Min(x, y) : Vector256.Abs(x - y));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x, Vector128<T> y)
        => acc + (VectorPrimitives.IsUnsignedInteger<T>() ? Vector128.Max(x, y) - Vector128.Min(x, y) : Vector128.Abs(x - y));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x, T y)
        => acc + (x >= y ? x - y : y - x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc) => Vector512.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc) => Vector256.Sum(acc);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc) => Vector128.Sum(acc);
}

internal readonly struct ProductAggregateOp<T> : IAggregateUnaryOp<T> where T : unmanaged, INumber<T>
{
    public static T Identity => T.One;
    public static bool UsesElementSeed => false;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x) => acc * x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x) => acc * x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x) => acc * x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x) => acc * x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right) => left * right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right) => left * right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right) => left * right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right) => left * right;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc)
    {
        T result = T.One;
        for (int k = 0; k < Vector128<T>.Count; k++)
            result *= acc.GetElement(k);
        return result;
    }
}

internal readonly struct AbsMaxAggregateOp<T, TMath> : IAggregateUnaryOp<T>
    where T : unmanaged, INumber<T>
    where TMath : struct, ISimdMathPolicy
{
    public static T Identity => T.Zero;
    public static bool UsesElementSeed => false;
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Accumulate(Vector512<T> acc, Vector512<T> x)
        => Combine(acc, VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector512.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Accumulate(Vector256<T> acc, Vector256<T> x)
        => Combine(acc, VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector256.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Accumulate(Vector128<T> acc, Vector128<T> x)
        => Combine(acc, VectorPrimitives.IsUnsignedInteger<T>() ? x : Vector128.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Accumulate(T acc, T x)
        => Combine(acc, x < T.Zero ? -x : x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Combine(Vector512<T> left, Vector512<T> right)
        => TMath.UseFastNative ? Vector512.MaxNative(left, right) : Vector512.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Combine(Vector256<T> left, Vector256<T> right)
        => TMath.UseFastNative ? Vector256.MaxNative(left, right) : Vector256.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine(Vector128<T> left, Vector128<T> right)
        => TMath.UseFastNative ? Vector128.MaxNative(left, right) : Vector128.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Combine(T left, T right)
        => TMath.UseFastNative ? VectorPrimitives.MaxNativeValue(left, right) : T.Max(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector512<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector256<T> acc)
        => Horizontal(Combine(acc.GetLower(), acc.GetUpper()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Horizontal(Vector128<T> acc)
        => VectorPrimitives.HorizontalMax<T, TMath>(acc);
}

internal readonly struct BitwiseAndOp<T> : IBinaryOp<T> where T : unmanaged, IBitwiseOperators<T, T, T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x & y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x & y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x & y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x & y;
}

internal readonly struct BitwiseOrOp<T> : IBinaryOp<T> where T : unmanaged, IBitwiseOperators<T, T, T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x | y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x | y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x | y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x | y;
}

internal readonly struct BitwiseXorOp<T> : IBinaryOp<T> where T : unmanaged, IBitwiseOperators<T, T, T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x, Vector512<T> y) => x ^ y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x, Vector256<T> y) => x ^ y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x, Vector128<T> y) => x ^ y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x, T y) => x ^ y;
}

internal readonly struct BitwiseNotOp<T> : IUnaryOp<T> where T : unmanaged, IBitwiseOperators<T, T, T>
{
    public static bool SupportsVector => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector512<T> Invoke(Vector512<T> x) => ~x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<T> Invoke(Vector256<T> x) => ~x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Invoke(Vector128<T> x) => ~x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Invoke(T x) => ~x;
}
