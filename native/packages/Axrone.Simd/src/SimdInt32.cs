namespace Axrone.Simd;

public static unsafe class SimdInt32
{
    // ── Arithmetic ──────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Add(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, AddOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Subtract(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, SubtractOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Multiply(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, MultiplyOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Negate(ReadOnlySpan<int> source, Span<int> destination)
        => SimdVectorDriver.Unary<MaxWidthPolicy, int, NegateOp<int>>(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Abs(ReadOnlySpan<int> source, Span<int> destination)
        => SimdVectorDriver.Unary<MaxWidthPolicy, int, AbsOp<int>>(source, destination);

    // ── Clamping ────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Clamp(ReadOnlySpan<int> source, int min, int max, Span<int> destination)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, int, ClampOp<int, StrictMathPolicy>>(source, min, max, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMax(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, MaxOp<int, StrictMathPolicy>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ElementWiseMin(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, MinOp<int, StrictMathPolicy>>(left, right, destination);

    // ── Reductions ──────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int ComputeSum(ReadOnlySpan<int> source)
        => SimdVectorDriver.ReduceUnary<MaxWidthPolicy, int, SumAggregateOp<int>>(source);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int ComputeDotProduct(ReadOnlySpan<int> left, ReadOnlySpan<int> right)
    {
        if (left.Length != right.Length) ThrowHelper.ThrowMismatchedSpans();
        return SimdVectorDriver.ReduceBinary<MaxWidthPolicy, int, DotAggregateOp<int, StrictMathPolicy>>(left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ExtremaPair<int> ComputeExtrema(ReadOnlySpan<int> source)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) ThrowHelper.ThrowEmptySequence();
        ref int src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> vmin = Vector512.LoadUnsafe(in src, 0), vmax = vmin;
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector512<int> v = Vector512.LoadUnsafe(in src, i);
                vmin = Vector512.Min(vmin, v);
                vmax = Vector512.Max(vmax, v);
            }
            int* minBuf = stackalloc int[Vector512<int>.Count];
            int* maxBuf = stackalloc int[Vector512<int>.Count];
            vmin.Store(minBuf);
            vmax.Store(maxBuf);
            int min = int.MaxValue, max = int.MinValue;
            for (int k = 0; k < Vector512<int>.Count; k++)
            {
                if (minBuf[k] < min) min = minBuf[k];
                if (maxBuf[k] > max) max = maxBuf[k];
            }
            for (nuint j = i; j < length; ++j)
            {
                int v = Unsafe.Add(ref src, (nint)j);
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return new ExtremaPair<int>(min, max);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> vmin = Vector256.LoadUnsafe(in src, 0), vmax = vmin;
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector256<int> v = Vector256.LoadUnsafe(in src, i);
                vmin = Vector256.Min(vmin, v);
                vmax = Vector256.Max(vmax, v);
            }
            int* minBuf = stackalloc int[Vector256<int>.Count];
            int* maxBuf = stackalloc int[Vector256<int>.Count];
            vmin.Store(minBuf);
            vmax.Store(maxBuf);
            int min = int.MaxValue, max = int.MinValue;
            for (int k = 0; k < Vector256<int>.Count; k++)
            {
                if (minBuf[k] < min) min = minBuf[k];
                if (maxBuf[k] > max) max = maxBuf[k];
            }
            for (nuint j = i; j < length; ++j)
            {
                int v = Unsafe.Add(ref src, (nint)j);
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return new ExtremaPair<int>(min, max);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> vmin = Vector128.LoadUnsafe(in src, 0), vmax = vmin;
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector128<int> v = Vector128.LoadUnsafe(in src, i);
                vmin = Vector128.Min(vmin, v);
                vmax = Vector128.Max(vmax, v);
            }
            int* minBuf = stackalloc int[Vector128<int>.Count];
            int* maxBuf = stackalloc int[Vector128<int>.Count];
            vmin.Store(minBuf);
            vmax.Store(maxBuf);
            int min = int.MaxValue, max = int.MinValue;
            for (int k = 0; k < Vector128<int>.Count; k++)
            {
                if (minBuf[k] < min) min = minBuf[k];
                if (maxBuf[k] > max) max = maxBuf[k];
            }
            for (nuint j = i; j < length; ++j)
            {
                int v = Unsafe.Add(ref src, (nint)j);
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return new ExtremaPair<int>(min, max);
        }
        int sMin = Unsafe.Add(ref src, 0), sMax = sMin;
        for (nuint j = 1; j < length; ++j)
        {
            int v = Unsafe.Add(ref src, (nint)j);
            if (v < sMin) sMin = v;
            if (v > sMax) sMax = v;
        }
        return new ExtremaPair<int>(sMin, sMax);
    }

    // ── Scan ────────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int FindFirstGreaterThan(ReadOnlySpan<int> source, int threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return -1;
        ref int src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> vThresh = Vector512.Create(threshold);
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector512<int> mask = Vector512.GreaterThan(Vector512.LoadUnsafe(in src, i), vThresh);
                ulong bits = Vector512.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> vThresh = Vector256.Create(threshold);
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector256<int> mask = Vector256.GreaterThan(Vector256.LoadUnsafe(in src, i), vThresh);
                uint bits = Vector256.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> vThresh = Vector128.Create(threshold);
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector128<int> mask = Vector128.GreaterThan(Vector128.LoadUnsafe(in src, i), vThresh);
                uint bits = Vector128.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        for (; i < length; ++i)
        {
            if (Unsafe.Add(ref src, (nint)i) > threshold)
                return (int)i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint CountGreaterThan(ReadOnlySpan<int> source, int threshold)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return 0;
        ref int src = ref MemoryMarshal.GetReference(source);
        nuint count = 0;
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> vThresh = Vector512.Create(threshold);
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector512<int> mask = Vector512.GreaterThan(Vector512.LoadUnsafe(in src, i), vThresh);
                count += (nuint)BitOperations.PopCount(Vector512.ExtractMostSignificantBits(mask));
            }
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> vThresh = Vector256.Create(threshold);
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector256<int> mask = Vector256.GreaterThan(Vector256.LoadUnsafe(in src, i), vThresh);
                count += (nuint)BitOperations.PopCount(Vector256.ExtractMostSignificantBits(mask));
            }
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> vThresh = Vector128.Create(threshold);
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector128<int> mask = Vector128.GreaterThan(Vector128.LoadUnsafe(in src, i), vThresh);
                count += (nuint)BitOperations.PopCount(Vector128.ExtractMostSignificantBits(mask));
            }
        }
        for (; i < length; ++i)
        {
            if (Unsafe.Add(ref src, (nint)i) > threshold)
                ++count;
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int FindFirstEqual(ReadOnlySpan<int> source, int value)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return -1;
        ref int src = ref MemoryMarshal.GetReference(source);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> vVal = Vector512.Create(value);
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector512<int> mask = Vector512.Equals(Vector512.LoadUnsafe(in src, i), vVal);
                ulong bits = Vector512.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> vVal = Vector256.Create(value);
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector256<int> mask = Vector256.Equals(Vector256.LoadUnsafe(in src, i), vVal);
                uint bits = Vector256.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> vVal = Vector128.Create(value);
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector128<int> mask = Vector128.Equals(Vector128.LoadUnsafe(in src, i), vVal);
                uint bits = Vector128.ExtractMostSignificantBits(mask);
                if (bits != 0)
                    return (int)(i + (nuint)BitOperations.TrailingZeroCount(bits));
            }
        }
        for (; i < length; ++i)
        {
            if (Unsafe.Add(ref src, (nint)i) == value)
                return (int)i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static nuint CountEqual(ReadOnlySpan<int> source, int value)
    {
        nuint length = (nuint)source.Length;
        if (length == 0) return 0;
        ref int src = ref MemoryMarshal.GetReference(source);
        nuint count = 0;
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> vVal = Vector512.Create(value);
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector512<int> mask = Vector512.Equals(Vector512.LoadUnsafe(in src, i), vVal);
                count += (nuint)BitOperations.PopCount(Vector512.ExtractMostSignificantBits(mask));
            }
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> vVal = Vector256.Create(value);
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector256<int> mask = Vector256.Equals(Vector256.LoadUnsafe(in src, i), vVal);
                count += (nuint)BitOperations.PopCount(Vector256.ExtractMostSignificantBits(mask));
            }
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> vVal = Vector128.Create(value);
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
            {
                Vector128<int> mask = Vector128.Equals(Vector128.LoadUnsafe(in src, i), vVal);
                count += (nuint)BitOperations.PopCount(Vector128.ExtractMostSignificantBits(mask));
            }
        }
        for (; i < length; ++i)
        {
            if (Unsafe.Add(ref src, (nint)i) == value)
                ++count;
        }
        return count;
    }

    // ── Compare ─────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareEqual(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref int lRef = ref MemoryMarshal.GetReference(left);
        ref int rRef = ref MemoryMarshal.GetReference(right);
        ref int dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector512.Equals(Vector512.LoadUnsafe(in lRef, i), Vector512.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector256.Equals(Vector256.LoadUnsafe(in lRef, i), Vector256.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector128.Equals(Vector128.LoadUnsafe(in lRef, i), Vector128.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) == Unsafe.Add(ref rRef, (nint)i) ? -1 : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareGreaterThan(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref int lRef = ref MemoryMarshal.GetReference(left);
        ref int rRef = ref MemoryMarshal.GetReference(right);
        ref int dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector512.GreaterThan(Vector512.LoadUnsafe(in lRef, i), Vector512.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector256.GreaterThan(Vector256.LoadUnsafe(in lRef, i), Vector256.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step)
                Vector128.GreaterThan(Vector128.LoadUnsafe(in lRef, i), Vector128.LoadUnsafe(in rRef, i)).StoreUnsafe(ref dRef, i);
        }
        for (; i < length; ++i)
            Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) > Unsafe.Add(ref rRef, (nint)i) ? -1 : 0;
    }

    // ── Bitwise ─────────────────────────────────────────────────────────

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorAnd(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, BitwiseAndOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorOr(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, BitwiseOrOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorXor(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
        => SimdVectorDriver.Binary<MaxWidthPolicy, int, BitwiseXorOp<int>>(left, right, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ShiftLeft(ReadOnlySpan<int> source, int count, Span<int> destination)
    {
        ThrowHelper.ValidateDestinationSpan(destination, source);
        nuint length = (nuint)source.Length;
        if (length == 0) return;
        ref int src = ref MemoryMarshal.GetReference(source);
        ref int dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector512.LoadUnsafe(in src, i) << count).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector256.LoadUnsafe(in src, i) << count).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector128.LoadUnsafe(in src, i) << count).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dst, (nint)i) = Unsafe.Add(ref src, (nint)i) << count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ShiftRight(ReadOnlySpan<int> source, int count, Span<int> destination)
    {
        ThrowHelper.ValidateDestinationSpan(destination, source);
        nuint length = (nuint)source.Length;
        if (length == 0) return;
        ref int src = ref MemoryMarshal.GetReference(source);
        ref int dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector512.LoadUnsafe(in src, i) >> count).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector256.LoadUnsafe(in src, i) >> count).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) (Vector128.LoadUnsafe(in src, i) >> count).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dst, (nint)i) = Unsafe.Add(ref src, (nint)i) >> count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void CompareLessThan(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> destination)
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint length = (nuint)left.Length;
        if (length == 0) return;
        ref int lRef = ref MemoryMarshal.GetReference(left);
        ref int rRef = ref MemoryMarshal.GetReference(right);
        ref int dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector512.LessThan(Vector512.LoadUnsafe(in lRef, i), Vector512.LoadUnsafe(in rRef, i)).AsInt32().StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector256.LessThan(Vector256.LoadUnsafe(in lRef, i), Vector256.LoadUnsafe(in rRef, i)).AsInt32().StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector128.LessThan(Vector128.LoadUnsafe(in lRef, i), Vector128.LoadUnsafe(in rRef, i)).AsInt32().StoreUnsafe(ref dRef, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dRef, (nint)i) = Unsafe.Add(ref lRef, (nint)i) < Unsafe.Add(ref rRef, (nint)i) ? -1 : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void TransformLinear(ReadOnlySpan<int> source, int multiplier, int offset, Span<int> destination)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, int, MultiplyAddScalarOp<int, StrictMathPolicy>>(source, multiplier, offset, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorFma(ReadOnlySpan<int> a, ReadOnlySpan<int> b, ReadOnlySpan<int> c, Span<int> destination)
        => SimdVectorDriver.Ternary<MaxWidthPolicy, int, FmaOp<int, StrictMathPolicy>>(a, b, c, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void BitwiseNot(ReadOnlySpan<int> source, Span<int> destination)
        => SimdVectorDriver.Unary<MaxWidthPolicy, int, BitwiseNotOp<int>>(source, destination);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ConvertToFloat(ReadOnlySpan<int> source, Span<float> destination)
    {
        ThrowHelper.ValidateDestinationSpan(destination, source);
        nuint length = (nuint)source.Length;
        if (length == 0) return;
        ref int src = ref MemoryMarshal.GetReference(source);
        ref float dst = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector512.ConvertToSingle(Vector512.LoadUnsafe(in src, i)).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector256.ConvertToSingle(Vector256.LoadUnsafe(in src, i)).StoreUnsafe(ref dst, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) Vector128.ConvertToSingle(Vector128.LoadUnsafe(in src, i)).StoreUnsafe(ref dst, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dst, (nint)i) = (float)Unsafe.Add(ref src, (nint)i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Fill(Span<int> destination, int value)
    {
        nuint length = (nuint)destination.Length;
        if (length == 0) return;
        ref int dRef = ref MemoryMarshal.GetReference(destination);
        nuint i = 0;
        if (SimdRuntime.UseVector512Path && length >= (nuint)Vector512<int>.Count)
        {
            Vector512<int> v = Vector512.Create(value);
            nuint step = (nuint)Vector512<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) v.StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector256Path && length >= (nuint)Vector256<int>.Count)
        {
            Vector256<int> v = Vector256.Create(value);
            nuint step = (nuint)Vector256<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) v.StoreUnsafe(ref dRef, i);
        }
        else if (SimdRuntime.UseVector128Path && length >= (nuint)Vector128<int>.Count)
        {
            Vector128<int> v = Vector128.Create(value);
            nuint step = (nuint)Vector128<int>.Count, limit = length - step + 1;
            for (; i < limit; i += step) v.StoreUnsafe(ref dRef, i);
        }
        for (; i < length; ++i) Unsafe.Add(ref dRef, (nint)i) = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Gather(ReadOnlySpan<int> source, ReadOnlySpan<int> indices, Span<int> destination)
    {
        ThrowHelper.ValidateDestinationSpan(destination, indices);
        nuint count = (nuint)indices.Length;
        if (count == 0) return;
        int srcLen = source.Length;
        ref int src = ref MemoryMarshal.GetReference(source);
        ref int idx = ref MemoryMarshal.GetReference(indices);
        ref int dst = ref MemoryMarshal.GetReference(destination);
        for (nuint i = 0; i < count; ++i)
        {
            int index = Unsafe.Add(ref idx, (nint)i);
            if ((uint)index >= (uint)srcLen) ThrowHelper.ThrowIndexOutOfRange();
            Unsafe.Add(ref dst, (nint)i) = Unsafe.Add(ref src, (nint)index);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void Scatter(ReadOnlySpan<int> source, ReadOnlySpan<int> indices, Span<int> destination)
    {
        if (source.Length > destination.Length) ThrowHelper.ThrowDestinationTooSmall();
        nuint count = (nuint)indices.Length;
        if (count == 0) return;
        if (count > (nuint)source.Length) ThrowHelper.ThrowIndexOutOfRange();
        int dstLen = destination.Length;
        ref int src = ref MemoryMarshal.GetReference(source);
        ref int idx = ref MemoryMarshal.GetReference(indices);
        ref int dst = ref MemoryMarshal.GetReference(destination);
        for (nuint i = 0; i < count; ++i)
        {
            int index = Unsafe.Add(ref idx, (nint)i);
            if ((uint)index >= (uint)dstLen) ThrowHelper.ThrowIndexOutOfRange();
            Unsafe.Add(ref dst, (nint)index) = Unsafe.Add(ref src, (nint)i);
        }
    }
}
