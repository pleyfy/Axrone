namespace Axrone.Simd;

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static class SimdFloatingPointOps<T> where T : unmanaged, IFloatingPoint<T>
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T AllBitsSet()
    {
        if (typeof(T) == typeof(float))
            return (T)(object)BitConverter.Int32BitsToSingle(-1);
        return (T)(object)BitConverter.Int64BitsToDouble(-1L);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAnyNonZero(Vector<T> v)
    {
        T dot = Vector.Dot(v, v);
        if (typeof(T) == typeof(float)) return (float)(object)dot != 0f;
        return (double)(object)dot != 0.0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nuint ToNuint(T value)
    {
        if (typeof(T) == typeof(float)) return (nuint)(int)(float)(object)value;
        return (nuint)(int)(double)(object)value;
    }

    // ── Arithmetic ──────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorAdd(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, AddOp<T>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorSubtract(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, SubtractOp<T>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorMultiply(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, MultiplyOp<T>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorDivide(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, DivideOp<T>>(left, right, destination);

    /// <summary>
    /// Canonical negation: sign flip in every tier, including signed zero
    /// (<c>-0</c> negates to <c>+0</c> and vice versa). The previous inline
    /// ladder negated via <c>Zero - x</c> in the vector tier, which mapped
    /// <c>+0</c> to <c>+0</c> and disagreed with its own scalar tail.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorNegate(ReadOnlySpan<T> source, Span<T> destination)
        => SimdVectorDriver.Unary<MaxWidthPolicy, T, NegateOp<T>>(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorAbs(ReadOnlySpan<T> source, Span<T> destination)
        => SimdVectorDriver.Unary<MaxWidthPolicy, T, AbsOp<T>>(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void TransformLinear(ReadOnlySpan<T> source, T multiplier, T offset, Span<T> destination)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, T, MultiplyAddScalarOp<T, FastMathPolicy>>(source, multiplier, offset, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorFma(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ReadOnlySpan<T> c, Span<T> destination)
        => SimdVectorDriver.Ternary<MaxWidthPolicy, T, FmaOp<T, StrictMathPolicy>>(a, b, c, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorFms(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ReadOnlySpan<T> c, Span<T> destination)
        => SimdVectorDriver.Ternary<MaxWidthPolicy, T, FmsOp<T>>(a, b, c, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorLerp(ReadOnlySpan<T> a, ReadOnlySpan<T> b, T t, Span<T> destination)
        => SimdVectorDriver.BinaryScalar<MaxWidthPolicy, T, LerpOp<T, FastMathPolicy>>(a, b, t, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorClamp(ReadOnlySpan<T> source, T min, T max, Span<T> destination)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, T, ClampOp<T, StrictMathPolicy>>(source, min, max, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMax(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, MaxOp<T, StrictMathPolicy>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMin(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, T, MinOp<T, StrictMathPolicy>>(left, right, destination);

    // ── Utility ─────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Fill(Span<T> destination, T value)
    {
        nuint length = (nuint)destination.Length;
        if (length == 0) return;
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            Vector<T> v = Vector.Create(value);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step) v.StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dst, (nint)i) = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void FillLinear(Span<T> destination, T start, T step)
    {
        nuint length = (nuint)destination.Length;
        if (length == 0) return;
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint vc = (nuint)Vector<T>.Count;
            Span<T> indices = stackalloc T[(int)vc];
            for (int k = 0; k < (int)vc; k++) indices[k] = T.CreateChecked(k);
            Vector<T> vIndices = Vector.Create(indices);
            Vector<T> vStep = Vector.Create(step);
            Vector<T> vBase = Vector.Create(start);
            Vector<T> vOffset = vStep * Vector.Create(T.CreateChecked((int)vc));
            Vector<T> current = vBase + vStep * vIndices;
            nuint limit = length - vc + 1;
            for (; i < limit; i += vc)
            {
                current.StoreUnsafe(ref dst, i);
                current += vOffset;
            }
        }
        T val = start + T.CreateChecked((long)i) * step;
        for (; i < length; ++i)
        {
            Unsafe.Add(ref dst, (nint)i) = val;
            val += step;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Gather(ReadOnlySpan<T> source, ReadOnlySpan<int> indices, Span<T> destination)
    {
        ThrowHelper.ValidateDestinationSpan(indices, destination);
        nuint count = (nuint)indices.Length;
        if (count == 0) return;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref int idx = ref MemoryMarshal.GetReference(indices);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        for (nuint i = 0; i < count; ++i)
            Unsafe.Add(ref dst, (nint)i) = Unsafe.Add(ref src, Unsafe.Add(ref idx, (nint)i));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Scatter(ReadOnlySpan<T> source, ReadOnlySpan<int> indices, Span<T> destination)
    {
        if (source.Length > destination.Length) ThrowHelper.ThrowDestinationTooSmall();
        nuint count = (nuint)indices.Length;
        if (count == 0) return;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref int idx = ref MemoryMarshal.GetReference(indices);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        for (nuint i = 0; i < count; ++i)
            Unsafe.Add(ref dst, Unsafe.Add(ref idx, (nint)i)) = Unsafe.Add(ref src, (nint)i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Swizzle(ReadOnlySpan<T> source, ReadOnlySpan<int> indices, Span<T> destination)
        => Gather(source, indices, destination);

    // ── Math ────────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorReLU(ReadOnlySpan<T> source, Span<T> destination)
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);
        nuint length = (nuint)source.Length;
        if (length == 0) return;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            Vector<T> zero = Vector<T>.Zero;
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.Max(Vector.LoadUnsafe(in src, i), zero).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            Unsafe.Add(ref dst, (nint)i) = v > T.Zero ? v : T.Zero;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorRSqrt(ReadOnlySpan<T> source, Span<T> destination)
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);
        nuint length = (nuint)source.Length;
        if (length == 0) return;

        if (typeof(T) == typeof(float))
        {
            ReadOnlySpan<float> src = System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(source);
            Span<float> dst = System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(destination);
            VectorRSqrtFloat(src, dst);
        }
        else if (typeof(T) == typeof(double))
        {
            ReadOnlySpan<double> src = System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(source);
            Span<double> dst = System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(destination);
            VectorRSqrtDouble(src, dst);
        }
        else
        {
            VectorRSqrtScalar(source, destination);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void VectorRSqrtFloat(ReadOnlySpan<float> source, Span<float> destination)
    {
        nuint length = (nuint)source.Length;
        ref float src = ref MemoryMarshal.GetReference(source);
        ref float dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;

        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<float>.Count)
        {
            Vector512<float> one = Vector512<float>.One;
            nuint step = (nuint)Vector512<float>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector512.Sqrt(Vector512.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<float>.Count)
        {
            Vector256<float> one = Vector256<float>.One;
            nuint step = (nuint)Vector256<float>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector256.Sqrt(Vector256.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<float>.Count)
        {
            Vector128<float> one = Vector128<float>.One;
            nuint step = (nuint)Vector128<float>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector128.Sqrt(Vector128.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dst, (nint)i) = 1f / MathF.Sqrt(Unsafe.Add(ref src, (nint)i));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void VectorRSqrtDouble(ReadOnlySpan<double> source, Span<double> destination)
    {
        nuint length = (nuint)source.Length;
        ref double src = ref MemoryMarshal.GetReference(source);
        ref double dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;

        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<double>.Count)
        {
            Vector512<double> one = Vector512<double>.One;
            nuint step = (nuint)Vector512<double>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector512.Sqrt(Vector512.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<double>.Count)
        {
            Vector256<double> one = Vector256<double>.One;
            nuint step = (nuint)Vector256<double>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector256.Sqrt(Vector256.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<double>.Count)
        {
            Vector128<double> one = Vector128<double>.One;
            nuint step = (nuint)Vector128<double>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                (one / Vector128.Sqrt(Vector128.LoadUnsafe(in src, i))).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dst, (nint)i) = 1.0 / Math.Sqrt(Unsafe.Add(ref src, (nint)i));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void VectorRSqrtScalar(ReadOnlySpan<T> source, Span<T> destination)
    {
        if (typeof(T) == typeof(float))
        {
            var fSrc = MemoryMarshal.Cast<T, float>(source);
            var fDst = MemoryMarshal.Cast<T, float>(destination);
            for (int i = 0; i < fSrc.Length; i++)
                fDst[i] = 1f / MathF.Sqrt(fSrc[i]);
        }
        else
        {
            var dSrc = MemoryMarshal.Cast<T, double>(source);
            var dDst = MemoryMarshal.Cast<T, double>(destination);
            for (int i = 0; i < dSrc.Length; i++)
                dDst[i] = 1.0 / Math.Sqrt(dSrc[i]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Softmax(ReadOnlySpan<T> source, Span<T> destination)
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);
        nuint length = (nuint)source.Length;
        if (length == 0) return;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref T dst = ref MemoryMarshal.GetReference(destination);

        T maxVal = ComputeMax(ref src, length);

        if (typeof(T) == typeof(float))
        {
            var fSrc = MemoryMarshal.Cast<T, float>(source);
            var fDst = MemoryMarshal.Cast<T, float>(destination);
            float fMax = (float)(object)maxVal!;
            float sum = 0f;
            for (int i = 0; i < fSrc.Length; i++)
            {
                float e = MathF.Exp(fSrc[i] - fMax);
                fDst[i] = e;
                sum += e;
            }
            float invSum = 1f / sum;
            for (int i = 0; i < fDst.Length; i++)
                fDst[i] *= invSum;
        }
        else
        {
            var dSrc = MemoryMarshal.Cast<T, double>(source);
            var dDst = MemoryMarshal.Cast<T, double>(destination);
            double dMax = (double)(object)maxVal!;
            double sum = 0.0;
            for (int i = 0; i < dSrc.Length; i++)
            {
                double e = Math.Exp(dSrc[i] - dMax);
                dDst[i] = e;
                sum += e;
            }
            double invSum = 1.0 / sum;
            for (int i = 0; i < dDst.Length; i++)
                dDst[i] *= invSum;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T ComputeMax(ref T src, nuint length)
    {
        T maxVal = Unsafe.Add(ref src, 0);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            Vector<T> vmax = Vector.LoadUnsafe(in src, 0);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step) vmax = Vector.Max(vmax, Vector.LoadUnsafe(in src, i));
            Span<T> buf = stackalloc T[(int)step];
            vmax.CopyTo(buf);
            for (int k = 0; k < (int)step; k++) if (buf[k] > maxVal) maxVal = buf[k];
            i = step;
        }
        for (; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v > maxVal) maxVal = v;
        }
        return maxVal;
    }

    // ── Reductions ──────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeSum(ReadOnlySpan<T> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, T, SumAggregateOp<T>>(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeProduct(ReadOnlySpan<T> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, T, ProductAggregateOp<T>>(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeSumOfSquares(ReadOnlySpan<T> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, T, SumOfSquaresAggregateOp<T, FastMathPolicy>>(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeMean(ReadOnlySpan<T> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return T.Zero;
        return ComputeSum(source) / T.CreateChecked(length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeVariance(ReadOnlySpan<T> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return T.Zero;
        if (length == 1) return T.Zero;

        T mean = ComputeMean(source);
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        Vector<T> meanVec = Vector.Create(mean);

        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count * 2)
        {
            Vector<T> accQ = Vector<T>.Zero;
            nuint step = (nuint)Vector<T>.Count, limit = length - (step * 2) + 1;
            for (; i < limit; i += step * 2)
            {
                Vector<T> d0 = Vector.LoadUnsafe(in src, i) - meanVec;
                Vector<T> d1 = Vector.LoadUnsafe(in src, i + step) - meanVec;
                accQ += d0 * d0 + d1 * d1;
            }
            nuint singleLimit = length - step + 1;
            for (; i < singleLimit; i += step)
            {
                Vector<T> d = Vector.LoadUnsafe(in src, i) - meanVec;
                accQ += d * d;
            }
            T sumSqDev = Vector.Sum(accQ);
            for (nuint j = i; j < length; ++j)
            {
                T d = Unsafe.Add(ref src, (nint)j) - mean;
                sumSqDev += d * d;
            }
            return sumSqDev / T.CreateChecked(length);
        }

        T acc = T.Zero;
        for (nuint j = 0; j < length; ++j)
        {
            T d = Unsafe.Add(ref src, (nint)j) - mean;
            acc += d * d;
        }
        return acc / T.CreateChecked(length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeStdDev(ReadOnlySpan<T> source)
    {
        T variance = ComputeVariance(source);
        return typeof(T) == typeof(float)
            ? (T)(object)MathF.Sqrt((float)(object)variance!)
            : (T)(object)Math.Sqrt((double)(object)variance!);
    }

    // ── Norms ───────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeDotProduct(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
    {
        ThrowHelper.ValidateBinarySpans(left, right, left);
        return SimdVectorDriver.ReduceBinary<MaxWidthPolicy, T, DotAggregateOp<T, FastMathPolicy>>(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeL2Norm(ReadOnlySpan<T> source)
    {
        T sumSq = ComputeSumOfSquares(source);
        return typeof(T) == typeof(float)
            ? (T)(object)MathF.Sqrt((float)(object)sumSq!)
            : (T)(object)Math.Sqrt((double)(object)sumSq!);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeL1Norm(ReadOnlySpan<T> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, T, SumOfAbsAggregateOp<T>>(source);

    /// <summary>
    /// Infinity norm (maximum absolute value). NaN inputs propagate, consistent
    /// with the Min/Max reductions; the previous inline ladder ignored NaN via
    /// <c>&gt;</c> comparisons.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static T ComputeLinfNorm(ReadOnlySpan<T> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, T, AbsMaxAggregateOp<T, StrictMathPolicy>>(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ExtremaPair<T> ComputeExtrema(ReadOnlySpan<T> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) ThrowHelper.ThrowEmptySequence();
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            Vector<T> vmin = Vector.LoadUnsafe(in src, 0), vmax = vmin;
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> v = Vector.LoadUnsafe(in src, i);
                vmin = Vector.Min(vmin, v);
                vmax = Vector.Max(vmax, v);
            }
            Span<T> minBuf = stackalloc T[(int)step];
            Span<T> maxBuf = stackalloc T[(int)step];
            vmin.CopyTo(minBuf);
            vmax.CopyTo(maxBuf);
            T min = minBuf[0], max = maxBuf[0];
            for (int k = 1; k < (int)step; k++)
            {
                if (minBuf[k] < min) min = minBuf[k];
                if (maxBuf[k] > max) max = maxBuf[k];
            }
            for (nuint j = i; j < length; ++j)
            {
                T v = Unsafe.Add(ref src, (nint)j);
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return new ExtremaPair<T>(min, max);
        }
        T sMin = Unsafe.Add(ref src, 0), sMax = sMin;
        for (nuint j = 1; j < length; ++j)
        {
            T v = Unsafe.Add(ref src, (nint)j);
            if (v < sMin) sMin = v;
            if (v > sMax) sMax = v;
        }
        return new ExtremaPair<T>(sMin, sMax);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint ComputeArgMin(ReadOnlySpan<T> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) ThrowHelper.ThrowEmptySequence();
        ref T src = ref MemoryMarshal.GetReference(source);
        T minVal = Unsafe.Add(ref src, 0);
        nuint minIdx = 0;
        nuint i = 1;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            // Lane-wise running minimum over the vector region. Lane minima do
            // not carry indices, so after the pass we (a) let a strictly smaller
            // scalar-tail element win immediately, otherwise (b) rescan the
            // vector region for the first occurrence of the lane minimum.
            // (The previous implementation reported the post-loop cursor as the
            // index, which is wrong whenever the extremum sits in a vector block.)
            Vector<T> vmin = Vector.LoadUnsafe(in src, 0);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (i = step; i < limit; i += step)
                vmin = Vector.Min(vmin, Vector.LoadUnsafe(in src, i));
            Span<T> buf = stackalloc T[(int)step];
            vmin.CopyTo(buf);
            for (int k = 0; k < (int)step; k++)
            {
                if (buf[k] < minVal) minVal = buf[k];
            }

            nuint tailIdx = nuint.MaxValue;
            T tailVal = minVal;
            for (nuint j = i; j < length; ++j)
            {
                T v = Unsafe.Add(ref src, (nint)j);
                if (v < tailVal) { tailVal = v; tailIdx = j; }
            }

            if (tailIdx != nuint.MaxValue)
                return tailIdx;

            for (nuint j = 0; j < i; ++j)
            {
                if (Unsafe.Add(ref src, (nint)j) == minVal)
                    return j;
            }

            return 0;
        }
        for (; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v < minVal) { minVal = v; minIdx = i; }
        }
        return minIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint ComputeArgMax(ReadOnlySpan<T> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) ThrowHelper.ThrowEmptySequence();
        ref T src = ref MemoryMarshal.GetReference(source);
        T maxVal = Unsafe.Add(ref src, 0);
        nuint maxIdx = 0;
        nuint i = 1;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            // See ComputeArgMin: lane minima must be resolved back to the first
            // occurrence index; the scalar tail wins only when strictly greater.
            Vector<T> vmax = Vector.LoadUnsafe(in src, 0);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (i = step; i < limit; i += step)
                vmax = Vector.Max(vmax, Vector.LoadUnsafe(in src, i));
            Span<T> buf = stackalloc T[(int)step];
            vmax.CopyTo(buf);
            for (int k = 0; k < (int)step; k++)
            {
                if (buf[k] > maxVal) maxVal = buf[k];
            }

            nuint tailIdx = nuint.MaxValue;
            T tailVal = maxVal;
            for (nuint j = i; j < length; ++j)
            {
                T v = Unsafe.Add(ref src, (nint)j);
                if (v > tailVal) { tailVal = v; tailIdx = j; }
            }

            if (tailIdx != nuint.MaxValue)
                return tailIdx;

            for (nuint j = 0; j < i; ++j)
            {
                if (Unsafe.Add(ref src, (nint)j) == maxVal)
                    return j;
            }

            return 0;
        }
        for (; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v > maxVal) { maxVal = v; maxIdx = i; }
        }
        return maxIdx;
    }

    // ── Scan / Compare ──────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int FindFirstGreaterThan(ReadOnlySpan<T> source, T threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return -1;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vThreshold = new Vector<T>(threshold);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.GreaterThan(Vector.LoadUnsafe(in src, i), vThreshold);
                if (IsAnyNonZero(mask))
                {
                    for (nuint j = i; j < i + step; ++j)
                        if (Unsafe.Add(ref src, (nint)j) > threshold) return (int)j;
                }
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) > threshold) return (int)i;
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint CountGreaterThan(ReadOnlySpan<T> source, T threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return 0;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint count = 0;
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vThreshold = new Vector<T>(threshold);
            Vector<T> one = Vector<T>.One, zero = Vector<T>.Zero;
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.GreaterThan(Vector.LoadUnsafe(in src, i), vThreshold);
                count += ToNuint(Vector.Sum(Vector.ConditionalSelect(mask, one, zero)));
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) > threshold) ++count;
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ScanResult FilterGreaterThan(ReadOnlySpan<T> source, T threshold, Span<T> destination)
    {
        nuint length = (nuint)source.Length;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint written = 0;
        for (nuint i = 0; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v > threshold)
            {
                if (written >= (nuint)destination.Length) return ScanResult.Overflow(written);
                Unsafe.Add(ref dst, (nint)written) = v;
                ++written;
            }
        }
        return ScanResult.Success(written);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int FindFirstLessThan(ReadOnlySpan<T> source, T threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return -1;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vThreshold = new Vector<T>(threshold);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.LessThan(Vector.LoadUnsafe(in src, i), vThreshold);
                if (IsAnyNonZero(mask))
                {
                    for (nuint j = i; j < i + step; ++j)
                        if (Unsafe.Add(ref src, (nint)j) < threshold) return (int)j;
                }
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) < threshold) return (int)i;
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint CountLessThan(ReadOnlySpan<T> source, T threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return 0;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint count = 0;
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vThreshold = new Vector<T>(threshold);
            Vector<T> one = Vector<T>.One, zero = Vector<T>.Zero;
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.LessThan(Vector.LoadUnsafe(in src, i), vThreshold);
                count += ToNuint(Vector.Sum(Vector.ConditionalSelect(mask, one, zero)));
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) < threshold) ++count;
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ScanResult FilterLessThan(ReadOnlySpan<T> source, T threshold, Span<T> destination)
    {
        nuint length = (nuint)source.Length;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint written = 0;
        for (nuint i = 0; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v < threshold)
            {
                if (written >= (nuint)destination.Length) return ScanResult.Overflow(written);
                Unsafe.Add(ref dst, (nint)written) = v;
                ++written;
            }
        }
        return ScanResult.Success(written);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int FindFirstEqual(ReadOnlySpan<T> source, T value)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return -1;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vValue = new Vector<T>(value);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.Equals(Vector.LoadUnsafe(in src, i), vValue);
                if (IsAnyNonZero(mask))
                {
                    for (nuint j = i; j < i + step; ++j)
                        if (Unsafe.Add(ref src, (nint)j) == value) return (int)j;
                }
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) == value) return (int)i;
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint CountEqual(ReadOnlySpan<T> source, T value)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return 0;
        ref T src = ref MemoryMarshal.GetReference(source);
        nuint count = 0;
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            var vValue = new Vector<T>(value);
            Vector<T> one = Vector<T>.One, zero = Vector<T>.Zero;
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> mask = Vector.Equals(Vector.LoadUnsafe(in src, i), vValue);
                count += ToNuint(Vector.Sum(Vector.ConditionalSelect(mask, one, zero)));
            }
        }
        for (; i < length; ++i) if (Unsafe.Add(ref src, (nint)i) == value) ++count;
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ScanResult FilterEqual(ReadOnlySpan<T> source, T value, Span<T> destination)
    {
        nuint length = (nuint)source.Length;
        ref T src = ref MemoryMarshal.GetReference(source);
        ref T dst = ref MemoryMarshal.GetReference(destination);
        nuint written = 0;
        for (nuint i = 0; i < length; ++i)
        {
            T v = Unsafe.Add(ref src, (nint)i);
            if (v == value)
            {
                if (written >= (nuint)destination.Length) return ScanResult.Overflow(written);
                Unsafe.Add(ref dst, (nint)written) = v;
                ++written;
            }
        }
        return ScanResult.Success(written);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Select(ReadOnlySpan<T> condition, ReadOnlySpan<T> trueValues, ReadOnlySpan<T> falseValues, Span<T> destination)
    {
        ThrowHelper.ValidateTernarySpans(condition, trueValues, falseValues, destination);
        nuint length = (nuint)condition.Length;
        if (length == 0) return;
        ref T cRef = ref MemoryMarshal.GetReference(condition);
        ref T tRef = ref MemoryMarshal.GetReference(trueValues);
        ref T fRef = ref MemoryMarshal.GetReference(falseValues);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> cond = Vector.LoadUnsafe(in cRef, i);
                Vector.ConditionalSelect(cond, Vector.LoadUnsafe(in tRef, i), Vector.LoadUnsafe(in fRef, i)).StoreUnsafe(ref dRef, i);
            }
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref cRef, (nint)i) != T.Zero ? Unsafe.Add(ref tRef, (nint)i) : Unsafe.Add(ref fRef, (nint)i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Select(ReadOnlySpan<T> condition, T trueValue, T falseValue, Span<T> destination)
    {
        ThrowHelper.ValidateDestinationSpan(condition, destination);
        nuint length = (nuint)condition.Length;
        if (length == 0) return;
        ref T cRef = ref MemoryMarshal.GetReference(condition);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            Vector<T> vTrue = Vector.Create(trueValue), vFalse = Vector.Create(falseValue);
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector<T> cond = Vector.LoadUnsafe(in cRef, i);
                Vector.ConditionalSelect(cond, vTrue, vFalse).StoreUnsafe(ref dRef, i);
            }
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref cRef, (nint)i) != T.Zero ? trueValue : falseValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareLessThan(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.LessThan(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) < Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareGreaterThan(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.GreaterThan(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) > Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareEqual(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.Equals(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) == Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareNotEqual(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.OnesComplement(Vector.Equals(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i))).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) != Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareLessThanOrEqual(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.LessThanOrEqual(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) <= Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareGreaterThanOrEqual(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVectorPath && length >= (nuint)Vector<T>.Count)
        {
            nuint step = (nuint)Vector<T>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector.GreaterThanOrEqual(Vector.LoadUnsafe(in lRef, i), Vector.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        T mask = AllBitsSet();
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) >= Unsafe.Add(ref rRef, (nint)i) ? mask : T.Zero;
    }

    // ── Geometry ────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Mat4x4Multiply(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        if (left.Length < 16 || right.Length < 16 || destination.Length < 16) ThrowHelper.ThrowMismatchedSpans();

        if (typeof(T) == typeof(float))
        {
            Mat4x4MultiplyFloat(
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(left),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(right),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(destination));
        }
        else if (typeof(T) == typeof(double))
        {
            Mat4x4MultiplyDouble(
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(left),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(right),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(destination));
        }
        else
        {
            Mat4x4MultiplyScalar(left, right, destination);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Mat4x4MultiplyFloat(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
    {
        ref float l = ref MemoryMarshal.GetReference(left);
        ref float r = ref MemoryMarshal.GetReference(right);
        ref float d = ref MemoryMarshal.GetReference(destination);

        if (SimdRuntime.UseVector128Path)
        {
            Vector128<float> l0 = Vector128.LoadUnsafe(in l, 0);
            Vector128<float> l1 = Vector128.LoadUnsafe(in l, 4);
            Vector128<float> l2 = Vector128.LoadUnsafe(in l, 8);
            Vector128<float> l3 = Vector128.LoadUnsafe(in l, 12);

            for (int col = 0; col < 4; col++)
            {
                Vector128<float> rCol = Vector128.Create(
                    Unsafe.Add(ref r, col),
                    Unsafe.Add(ref r, 4 + col),
                    Unsafe.Add(ref r, 8 + col),
                    Unsafe.Add(ref r, 12 + col));

                Vector128<float> d0 = l0 * rCol;
                Vector128<float> d1 = l1 * rCol;
                Vector128<float> d2 = l2 * rCol;
                Vector128<float> d3 = l3 * rCol;

                Unsafe.Add(ref d, col) = d0.GetElement(0) + d0.GetElement(1) + d0.GetElement(2) + d0.GetElement(3);
                Unsafe.Add(ref d, 4 + col) = d1.GetElement(0) + d1.GetElement(1) + d1.GetElement(2) + d1.GetElement(3);
                Unsafe.Add(ref d, 8 + col) = d2.GetElement(0) + d2.GetElement(1) + d2.GetElement(2) + d2.GetElement(3);
                Unsafe.Add(ref d, 12 + col) = d3.GetElement(0) + d3.GetElement(1) + d3.GetElement(2) + d3.GetElement(3);
            }
        }
        else
        {
            Mat4x4MultiplyScalarFloat(left, right, destination);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Mat4x4MultiplyDouble(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> destination)
    {
        ref double l = ref MemoryMarshal.GetReference(left);
        ref double r = ref MemoryMarshal.GetReference(right);
        ref double d = ref MemoryMarshal.GetReference(destination);

        if (SimdRuntime.UseVector128Path)
        {
            Vector128<double> l0 = Vector128.LoadUnsafe(in l, 0);
            Vector128<double> l1 = Vector128.LoadUnsafe(in l, 2);
            Vector128<double> l2 = Vector128.LoadUnsafe(in l, 4);
            Vector128<double> l3 = Vector128.LoadUnsafe(in l, 6);
            Vector128<double> l4 = Vector128.LoadUnsafe(in l, 8);
            Vector128<double> l5 = Vector128.LoadUnsafe(in l, 10);
            Vector128<double> l6 = Vector128.LoadUnsafe(in l, 12);
            Vector128<double> l7 = Vector128.LoadUnsafe(in l, 14);

            for (int col = 0; col < 4; col++)
            {
                Vector128<double> rCol0 = Vector128.Create(Unsafe.Add(ref r, col), Unsafe.Add(ref r, 4 + col));
                Vector128<double> rCol1 = Vector128.Create(Unsafe.Add(ref r, 8 + col), Unsafe.Add(ref r, 12 + col));

                Vector128<double> t0 = l0 * rCol0;
                Vector128<double> t1 = l1 * rCol1;
                Vector128<double> t2 = l2 * rCol0;
                Vector128<double> t3 = l3 * rCol1;
                Vector128<double> t4 = l4 * rCol0;
                Vector128<double> t5 = l5 * rCol1;
                Vector128<double> t6 = l6 * rCol0;
                Vector128<double> t7 = l7 * rCol1;

                double d0 = t0.GetElement(0) + t0.GetElement(1) + t1.GetElement(0) + t1.GetElement(1);
                double d1 = t2.GetElement(0) + t2.GetElement(1) + t3.GetElement(0) + t3.GetElement(1);
                double d2 = t4.GetElement(0) + t4.GetElement(1) + t5.GetElement(0) + t5.GetElement(1);
                double d3 = t6.GetElement(0) + t6.GetElement(1) + t7.GetElement(0) + t7.GetElement(1);

                Unsafe.Add(ref d, col) = d0;
                Unsafe.Add(ref d, 4 + col) = d1;
                Unsafe.Add(ref d, 8 + col) = d2;
                Unsafe.Add(ref d, 12 + col) = d3;
            }
        }
        else
        {
            Mat4x4MultiplyScalarDouble(left, right, destination);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Mat4x4MultiplyScalarFloat(ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> destination)
    {
        ref float l = ref MemoryMarshal.GetReference(left);
        ref float r = ref MemoryMarshal.GetReference(right);
        ref float d = ref MemoryMarshal.GetReference(destination);

        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                float sum = 0f;
                for (int k = 0; k < 4; k++)
                    sum += Unsafe.Add(ref l, row * 4 + k) * Unsafe.Add(ref r, k * 4 + col);
                Unsafe.Add(ref d, row * 4 + col) = sum;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Mat4x4MultiplyScalarDouble(ReadOnlySpan<double> left, ReadOnlySpan<double> right, Span<double> destination)
    {
        ref double l = ref MemoryMarshal.GetReference(left);
        ref double r = ref MemoryMarshal.GetReference(right);
        ref double d = ref MemoryMarshal.GetReference(destination);

        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                double sum = 0.0;
                for (int k = 0; k < 4; k++)
                    sum += Unsafe.Add(ref l, row * 4 + k) * Unsafe.Add(ref r, k * 4 + col);
                Unsafe.Add(ref d, row * 4 + col) = sum;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Mat4x4MultiplyScalar(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                T sum = T.Zero;
                for (int k = 0; k < 4; k++)
                    sum += Unsafe.Add(ref lRef, row * 4 + k) * Unsafe.Add(ref rRef, k * 4 + col);
                Unsafe.Add(ref dRef, row * 4 + col) = sum;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CrossProduct(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        if (left.Length < 3 || right.Length < 3 || destination.Length < 3) ThrowHelper.ThrowMismatchedSpans();
        ref T l = ref MemoryMarshal.GetReference(left);
        ref T r = ref MemoryMarshal.GetReference(right);
        ref T d = ref MemoryMarshal.GetReference(destination);
        T l0 = Unsafe.Add(ref l, 0), l1 = Unsafe.Add(ref l, 1), l2 = Unsafe.Add(ref l, 2);
        T r0 = Unsafe.Add(ref r, 0), r1 = Unsafe.Add(ref r, 1), r2 = Unsafe.Add(ref r, 2);
        Unsafe.Add(ref d, 0) = l1 * r2 - l2 * r1;
        Unsafe.Add(ref d, 1) = l2 * r0 - l0 * r2;
        Unsafe.Add(ref d, 2) = l0 * r1 - l1 * r0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void QuaternionMultiply(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
    {
        if (left.Length < 4 || right.Length < 4 || destination.Length < 4) ThrowHelper.ThrowMismatchedSpans();
        ref T l = ref MemoryMarshal.GetReference(left);
        ref T r = ref MemoryMarshal.GetReference(right);
        ref T d = ref MemoryMarshal.GetReference(destination);
        T lx = Unsafe.Add(ref l, 0), ly = Unsafe.Add(ref l, 1), lz = Unsafe.Add(ref l, 2), lw = Unsafe.Add(ref l, 3);
        T rx = Unsafe.Add(ref r, 0), ry = Unsafe.Add(ref r, 1), rz = Unsafe.Add(ref r, 2), rw = Unsafe.Add(ref r, 3);
        Unsafe.Add(ref d, 0) = lw * rx + lx * rw + ly * rz - lz * ry;
        Unsafe.Add(ref d, 1) = lw * ry - lx * rz + ly * rw + lz * rx;
        Unsafe.Add(ref d, 2) = lw * rz + lx * ry - ly * rx + lz * rw;
        Unsafe.Add(ref d, 3) = lw * rw - lx * rx - ly * ry - lz * rz;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void QuaternionSlerp(ReadOnlySpan<T> start, ReadOnlySpan<T> end, T t, Span<T> destination)
    {
        if (start.Length < 4 || end.Length < 4 || destination.Length < 4) ThrowHelper.ThrowMismatchedSpans();
        ref T s = ref MemoryMarshal.GetReference(start);
        ref T d = ref MemoryMarshal.GetReference(destination);
        T e0 = Unsafe.Add(ref MemoryMarshal.GetReference(end), 0);
        T e1 = Unsafe.Add(ref MemoryMarshal.GetReference(end), 1);
        T e2 = Unsafe.Add(ref MemoryMarshal.GetReference(end), 2);
        T e3 = Unsafe.Add(ref MemoryMarshal.GetReference(end), 3);
        T dot = T.Zero;
        dot += Unsafe.Add(ref s, 0) * e0;
        dot += Unsafe.Add(ref s, 1) * e1;
        dot += Unsafe.Add(ref s, 2) * e2;
        dot += Unsafe.Add(ref s, 3) * e3;
        if (dot < T.Zero) { dot = -dot; e0 = -e0; e1 = -e1; e2 = -e2; e3 = -e3; }
        T scale0, scale1;
        if (dot < T.CreateChecked(0.9995))
        {
            if (typeof(T) == typeof(float))
            {
                float fDot = (float)(object)dot!;
                float fTheta = MathF.Acos(fDot);
                float fSinTheta = MathF.Sin(fTheta);
                float fOneMinusT = (1f - (float)(object)t!) * fTheta;
                float fT = (float)(object)t! * fTheta;
                float fSin0 = MathF.Sin(fOneMinusT);
                float fSin1 = MathF.Sin(fT);
                scale0 = (T)(object)(fSin0 / fSinTheta);
                scale1 = (T)(object)(fSin1 / fSinTheta);
            }
            else
            {
                double dDot = (double)(object)dot!;
                double dTheta = Math.Acos(dDot);
                double dSinTheta = Math.Sin(dTheta);
                double dOneMinusT = (1.0 - (double)(object)t!) * dTheta;
                double dT = (double)(object)t! * dTheta;
                double dSin0 = Math.Sin(dOneMinusT);
                double dSin1 = Math.Sin(dT);
                scale0 = (T)(object)(dSin0 / dSinTheta);
                scale1 = (T)(object)(dSin1 / dSinTheta);
            }
        }
        else
        {
            scale0 = T.One - t;
            scale1 = t;
        }
        Unsafe.Add(ref d, 0) = scale0 * Unsafe.Add(ref s, 0) + scale1 * e0;
        Unsafe.Add(ref d, 1) = scale0 * Unsafe.Add(ref s, 1) + scale1 * e1;
        Unsafe.Add(ref d, 2) = scale0 * Unsafe.Add(ref s, 2) + scale1 * e2;
        Unsafe.Add(ref d, 3) = scale0 * Unsafe.Add(ref s, 3) + scale1 * e3;
    }
}
