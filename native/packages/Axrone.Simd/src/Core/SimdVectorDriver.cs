namespace Axrone.Simd;

/// <summary>
/// Policy-driven span driver: one tier ladder (512 → 256 → 128 → scalar)
/// executes every operation shape through static-abstract op structs, so the
/// monomorphized bodies are shared instead of copy-pasted per element type.
/// Tier selection is the conjunction of the compile-time width policy and the
/// active <see cref="SimdRuntime"/> capabilities — a forced-scalar custom
/// runtime therefore always wins, exactly as in <see cref="SimdFloatingPointOps{T}"/>.
/// Overlapping destinations that are not forward-alias-safe fall back to a
/// reverse scalar pass with identical results.
/// </summary>
internal static class SimdVectorDriver
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use512<TWidth, T>()
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        => TWidth.AllowVector512 && SimdRuntime.IsSupported(SimdFeature.Vector512HardwareAccelerated) && Vector512<T>.IsSupported;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use256<TWidth, T>()
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        => TWidth.AllowVector256 && SimdRuntime.IsSupported(SimdFeature.Vector256HardwareAccelerated) && Vector256<T>.IsSupported;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Use128<TWidth, T>()
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        => TWidth.AllowVector128 && SimdRuntime.IsSupported(SimdFeature.Vector128HardwareAccelerated) && Vector128<T>.IsSupported;

    public static void Unary<TWidth, T, TOp>(ReadOnlySpan<T> source, Span<T> destination)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        where TOp : struct, IUnaryOp<T>
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);
        nuint len = (nuint)source.Length;
        if (len == 0)
            return;

        ref T srcRef = ref MemoryMarshal.GetReference(source);
        ref T dstRef = ref MemoryMarshal.GetReference(destination);

        if (!SimdMemoryAbi.IsForwardAliasSafe(ref srcRef, ref dstRef, len))
        {
            for (nint k = (nint)len - 1; k >= 0; k--)
                Unsafe.Add(ref dstRef, k) = TOp.Invoke(Unsafe.Add(ref srcRef, k));
            return;
        }

        nuint i = 0;
        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                Unsafe.Add(ref dstRef, i) = TOp.Invoke(Unsafe.Add(ref srcRef, i));
            return;
        }

        if (Use512<TWidth, T>())
        {
            nuint v = (nuint)Vector512<T>.Count;
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i)), ref dstRef, i);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + v)), ref dstRef, i + v);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + (v * 2))), ref dstRef, i + (v * 2));
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + (v * 3))), ref dstRef, i + (v * 3));
            }

            for (; i + v <= len; i += v)
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i)), ref dstRef, i);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            for (; i + v <= len; i += v)
                Vector256.StoreUnsafe(TOp.Invoke(Vector256.LoadUnsafe(ref srcRef, i)), ref dstRef, i);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            for (; i + v <= len; i += v)
                Vector128.StoreUnsafe(TOp.Invoke(Vector128.LoadUnsafe(ref srcRef, i)), ref dstRef, i);
        }

        for (; i < len; i++)
            Unsafe.Add(ref dstRef, i) = TOp.Invoke(Unsafe.Add(ref srcRef, i));
    }

    public static void UnaryScalar<TWidth, T, TOp>(ReadOnlySpan<T> source, T s0, T s1, Span<T> destination)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        where TOp : struct, IUnaryScalarOp<T>
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);
        nuint len = (nuint)source.Length;
        if (len == 0)
            return;

        ref T srcRef = ref MemoryMarshal.GetReference(source);
        ref T dstRef = ref MemoryMarshal.GetReference(destination);

        if (!SimdMemoryAbi.IsForwardAliasSafe(ref srcRef, ref dstRef, len))
        {
            for (nint k = (nint)len - 1; k >= 0; k--)
                Unsafe.Add(ref dstRef, k) = TOp.Invoke(Unsafe.Add(ref srcRef, k), s0, s1);
            return;
        }

        nuint i = 0;
        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                Unsafe.Add(ref dstRef, i) = TOp.Invoke(Unsafe.Add(ref srcRef, i), s0, s1);
            return;
        }

        if (Use512<TWidth, T>())
        {
            nuint v = (nuint)Vector512<T>.Count;
            Vector512<T> vs0 = Vector512.Create(s0);
            Vector512<T> vs1 = Vector512.Create(s1);
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i), vs0, vs1), ref dstRef, i);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + v), vs0, vs1), ref dstRef, i + v);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + (v * 2)), vs0, vs1), ref dstRef, i + (v * 2));
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i + (v * 3)), vs0, vs1), ref dstRef, i + (v * 3));
            }

            for (; i + v <= len; i += v)
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref srcRef, i), vs0, vs1), ref dstRef, i);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            Vector256<T> vs0 = Vector256.Create(s0);
            Vector256<T> vs1 = Vector256.Create(s1);
            for (; i + v <= len; i += v)
                Vector256.StoreUnsafe(TOp.Invoke(Vector256.LoadUnsafe(ref srcRef, i), vs0, vs1), ref dstRef, i);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            Vector128<T> vs0 = Vector128.Create(s0);
            Vector128<T> vs1 = Vector128.Create(s1);
            for (; i + v <= len; i += v)
                Vector128.StoreUnsafe(TOp.Invoke(Vector128.LoadUnsafe(ref srcRef, i), vs0, vs1), ref dstRef, i);
        }

        for (; i < len; i++)
            Unsafe.Add(ref dstRef, i) = TOp.Invoke(Unsafe.Add(ref srcRef, i), s0, s1);
    }

    public static void Binary<TWidth, T, TOp>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        where TOp : struct, IBinaryOp<T>
    {
        ThrowHelper.ValidateBinarySpans(left, right, destination);
        nuint len = (nuint)left.Length;
        if (len == 0)
            return;

        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        ref T dRef = ref MemoryMarshal.GetReference(destination);

        if (!SimdMemoryAbi.IsForwardAliasSafe(ref lRef, ref dRef, len) ||
            !SimdMemoryAbi.IsForwardAliasSafe(ref rRef, ref dRef, len))
        {
            for (nint k = (nint)len - 1; k >= 0; k--)
                Unsafe.Add(ref dRef, k) = TOp.Invoke(Unsafe.Add(ref lRef, k), Unsafe.Add(ref rRef, k));
            return;
        }

        nuint i = 0;
        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref lRef, i), Unsafe.Add(ref rRef, i));
            return;
        }

        if (Use512<TWidth, T>())
        {
            nuint v = (nuint)Vector512<T>.Count;
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref lRef, i), Vector512.LoadUnsafe(ref rRef, i)), ref dRef, i);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref lRef, i + v), Vector512.LoadUnsafe(ref rRef, i + v)), ref dRef, i + v);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref lRef, i + (v * 2)), Vector512.LoadUnsafe(ref rRef, i + (v * 2))), ref dRef, i + (v * 2));
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref lRef, i + (v * 3)), Vector512.LoadUnsafe(ref rRef, i + (v * 3))), ref dRef, i + (v * 3));
            }

            for (; i + v <= len; i += v)
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref lRef, i), Vector512.LoadUnsafe(ref rRef, i)), ref dRef, i);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            for (; i + v <= len; i += v)
                Vector256.StoreUnsafe(TOp.Invoke(Vector256.LoadUnsafe(ref lRef, i), Vector256.LoadUnsafe(ref rRef, i)), ref dRef, i);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            for (; i + v <= len; i += v)
                Vector128.StoreUnsafe(TOp.Invoke(Vector128.LoadUnsafe(ref lRef, i), Vector128.LoadUnsafe(ref rRef, i)), ref dRef, i);
        }

        for (; i < len; i++)
            Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref lRef, i), Unsafe.Add(ref rRef, i));
    }

    public static void BinaryScalar<TWidth, T, TOp>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, T scalar, Span<T> destination)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        where TOp : struct, IBinaryScalarOp<T>
    {
        ThrowHelper.ValidateBinarySpans(x, y, destination);
        nuint len = (nuint)x.Length;
        if (len == 0)
            return;

        ref T xRef = ref MemoryMarshal.GetReference(x);
        ref T yRef = ref MemoryMarshal.GetReference(y);
        ref T dRef = ref MemoryMarshal.GetReference(destination);

        if (!SimdMemoryAbi.IsForwardAliasSafe(ref xRef, ref dRef, len) ||
            !SimdMemoryAbi.IsForwardAliasSafe(ref yRef, ref dRef, len))
        {
            for (nint k = (nint)len - 1; k >= 0; k--)
                Unsafe.Add(ref dRef, k) = TOp.Invoke(Unsafe.Add(ref xRef, k), Unsafe.Add(ref yRef, k), scalar);
            return;
        }

        nuint i = 0;
        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref xRef, i), Unsafe.Add(ref yRef, i), scalar);
            return;
        }

        if (Use512<TWidth, T>())
        {
            nuint v = (nuint)Vector512<T>.Count;
            Vector512<T> vs = Vector512.Create(scalar);
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref xRef, i), Vector512.LoadUnsafe(ref yRef, i), vs), ref dRef, i);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref xRef, i + v), Vector512.LoadUnsafe(ref yRef, i + v), vs), ref dRef, i + v);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref xRef, i + (v * 2)), Vector512.LoadUnsafe(ref yRef, i + (v * 2)), vs), ref dRef, i + (v * 2));
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref xRef, i + (v * 3)), Vector512.LoadUnsafe(ref yRef, i + (v * 3)), vs), ref dRef, i + (v * 3));
            }

            for (; i + v <= len; i += v)
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref xRef, i), Vector512.LoadUnsafe(ref yRef, i), vs), ref dRef, i);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            Vector256<T> vs = Vector256.Create(scalar);
            for (; i + v <= len; i += v)
                Vector256.StoreUnsafe(TOp.Invoke(Vector256.LoadUnsafe(ref xRef, i), Vector256.LoadUnsafe(ref yRef, i), vs), ref dRef, i);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            Vector128<T> vs = Vector128.Create(scalar);
            for (; i + v <= len; i += v)
                Vector128.StoreUnsafe(TOp.Invoke(Vector128.LoadUnsafe(ref xRef, i), Vector128.LoadUnsafe(ref yRef, i), vs), ref dRef, i);
        }

        for (; i < len; i++)
            Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref xRef, i), Unsafe.Add(ref yRef, i), scalar);
    }

    public static void Ternary<TWidth, T, TOp>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ReadOnlySpan<T> c, Span<T> destination)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged
        where TOp : struct, ITernaryOp<T>
    {
        ThrowHelper.ValidateTernarySpans(a, b, c, destination);
        nuint len = (nuint)a.Length;
        if (len == 0)
            return;

        ref T aRef = ref MemoryMarshal.GetReference(a);
        ref T bRef = ref MemoryMarshal.GetReference(b);
        ref T cRef = ref MemoryMarshal.GetReference(c);
        ref T dRef = ref MemoryMarshal.GetReference(destination);

        if (!SimdMemoryAbi.IsForwardAliasSafe(ref aRef, ref dRef, len) ||
            !SimdMemoryAbi.IsForwardAliasSafe(ref bRef, ref dRef, len) ||
            !SimdMemoryAbi.IsForwardAliasSafe(ref cRef, ref dRef, len))
        {
            for (nint k = (nint)len - 1; k >= 0; k--)
                Unsafe.Add(ref dRef, k) = TOp.Invoke(Unsafe.Add(ref aRef, k), Unsafe.Add(ref bRef, k), Unsafe.Add(ref cRef, k));
            return;
        }

        nuint i = 0;
        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref aRef, i), Unsafe.Add(ref bRef, i), Unsafe.Add(ref cRef, i));
            return;
        }

        if (Use512<TWidth, T>())
        {
            nuint v = (nuint)Vector512<T>.Count;
            nuint v2 = v * 2;
            for (; i + v2 <= len; i += v2)
            {
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref aRef, i), Vector512.LoadUnsafe(ref bRef, i), Vector512.LoadUnsafe(ref cRef, i)), ref dRef, i);
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref aRef, i + v), Vector512.LoadUnsafe(ref bRef, i + v), Vector512.LoadUnsafe(ref cRef, i + v)), ref dRef, i + v);
            }

            for (; i + v <= len; i += v)
                Vector512.StoreUnsafe(TOp.Invoke(Vector512.LoadUnsafe(ref aRef, i), Vector512.LoadUnsafe(ref bRef, i), Vector512.LoadUnsafe(ref cRef, i)), ref dRef, i);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            for (; i + v <= len; i += v)
                Vector256.StoreUnsafe(TOp.Invoke(Vector256.LoadUnsafe(ref aRef, i), Vector256.LoadUnsafe(ref bRef, i), Vector256.LoadUnsafe(ref cRef, i)), ref dRef, i);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            for (; i + v <= len; i += v)
                Vector128.StoreUnsafe(TOp.Invoke(Vector128.LoadUnsafe(ref aRef, i), Vector128.LoadUnsafe(ref bRef, i), Vector128.LoadUnsafe(ref cRef, i)), ref dRef, i);
        }

        for (; i < len; i++)
            Unsafe.Add(ref dRef, i) = TOp.Invoke(Unsafe.Add(ref aRef, i), Unsafe.Add(ref bRef, i), Unsafe.Add(ref cRef, i));
    }

    public static T ReduceUnary<TWidth, T, TOp>(ReadOnlySpan<T> source)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged, INumber<T>
        where TOp : struct, IAggregateUnaryOp<T>
    {
        nuint len = (nuint)source.Length;
        if (len == 0)
        {
            if (TOp.UsesElementSeed)
                SimdThrowHelper.ThrowEmptySpan(nameof(source));
            return TOp.Identity;
        }

        ref T srcRef = ref MemoryMarshal.GetReference(source);
        T accScalar;
        nuint i;
        if (TOp.UsesElementSeed)
        {
            accScalar = srcRef;
            i = 1;
        }
        else
        {
            accScalar = TOp.Identity;
            i = 0;
        }

        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                accScalar = TOp.Accumulate(accScalar, Unsafe.Add(ref srcRef, i));
            return accScalar;
        }

        if (Use512<TWidth, T>() && i + (nuint)Vector512<T>.Count <= len)
        {
            nuint v = (nuint)Vector512<T>.Count;
            Vector512<T> acc0 = TOp.UsesElementSeed ? Vector512.Create(accScalar) : Vector512.Create(TOp.Identity);
            Vector512<T> acc1 = acc0;
            Vector512<T> acc2 = acc0;
            Vector512<T> acc3 = acc0;
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                acc0 = TOp.Accumulate(acc0, Vector512.LoadUnsafe(ref srcRef, i));
                acc1 = TOp.Accumulate(acc1, Vector512.LoadUnsafe(ref srcRef, i + v));
                acc2 = TOp.Accumulate(acc2, Vector512.LoadUnsafe(ref srcRef, i + (v * 2)));
                acc3 = TOp.Accumulate(acc3, Vector512.LoadUnsafe(ref srcRef, i + (v * 3)));
            }

            for (; i + v <= len; i += v)
                acc0 = TOp.Accumulate(acc0, Vector512.LoadUnsafe(ref srcRef, i));

            accScalar = TOp.Combine(accScalar, TOp.Horizontal(TOp.Combine(TOp.Combine(acc0, acc1), TOp.Combine(acc2, acc3))));
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            Vector256<T> acc = TOp.UsesElementSeed ? Vector256.Create(accScalar) : Vector256.Create(TOp.Identity);
            for (; i + v <= len; i += v)
                acc = TOp.Accumulate(acc, Vector256.LoadUnsafe(ref srcRef, i));
            accScalar = TOp.Combine(accScalar, TOp.Horizontal(acc));
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            Vector128<T> acc = TOp.UsesElementSeed ? Vector128.Create(accScalar) : Vector128.Create(TOp.Identity);
            for (; i + v <= len; i += v)
                acc = TOp.Accumulate(acc, Vector128.LoadUnsafe(ref srcRef, i));
            accScalar = TOp.Combine(accScalar, TOp.Horizontal(acc));
        }

        for (; i < len; i++)
            accScalar = TOp.Accumulate(accScalar, Unsafe.Add(ref srcRef, i));

        return accScalar;
    }

    public static T ReduceBinary<TWidth, T, TOp>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged, INumber<T>
        where TOp : struct, IAggregateBinaryOp<T>
    {
        if (left.Length != right.Length)
            SimdThrowHelper.ThrowLengthMismatch(nameof(right));

        nuint len = (nuint)left.Length;
        if (len == 0)
            return T.Zero;

        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        nuint i = 0;
        T sum = T.Zero;

        if (!TOp.SupportsVector)
        {
            for (; i < len; i++)
                sum = TOp.Accumulate(sum, Unsafe.Add(ref lRef, i), Unsafe.Add(ref rRef, i));
            return sum;
        }

        if (Use512<TWidth, T>() && len >= (nuint)Vector512<T>.Count)
        {
            nuint v = (nuint)Vector512<T>.Count;
            Vector512<T> a0 = Vector512<T>.Zero;
            Vector512<T> a1 = Vector512<T>.Zero;
            Vector512<T> a2 = Vector512<T>.Zero;
            Vector512<T> a3 = Vector512<T>.Zero;
            nuint v4 = v * 4;
            for (; i + v4 <= len; i += v4)
            {
                a0 = TOp.Accumulate(a0, Vector512.LoadUnsafe(ref lRef, i), Vector512.LoadUnsafe(ref rRef, i));
                a1 = TOp.Accumulate(a1, Vector512.LoadUnsafe(ref lRef, i + v), Vector512.LoadUnsafe(ref rRef, i + v));
                a2 = TOp.Accumulate(a2, Vector512.LoadUnsafe(ref lRef, i + (v * 2)), Vector512.LoadUnsafe(ref rRef, i + (v * 2)));
                a3 = TOp.Accumulate(a3, Vector512.LoadUnsafe(ref lRef, i + (v * 3)), Vector512.LoadUnsafe(ref rRef, i + (v * 3)));
            }

            for (; i + v <= len; i += v)
                a0 = TOp.Accumulate(a0, Vector512.LoadUnsafe(ref lRef, i), Vector512.LoadUnsafe(ref rRef, i));

            sum += TOp.Horizontal((a0 + a1) + (a2 + a3));
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            Vector256<T> a0 = Vector256<T>.Zero;
            Vector256<T> a1 = Vector256<T>.Zero;
            nuint v2 = v * 2;
            for (; i + v2 <= len; i += v2)
            {
                a0 = TOp.Accumulate(a0, Vector256.LoadUnsafe(ref lRef, i), Vector256.LoadUnsafe(ref rRef, i));
                a1 = TOp.Accumulate(a1, Vector256.LoadUnsafe(ref lRef, i + v), Vector256.LoadUnsafe(ref rRef, i + v));
            }

            for (; i + v <= len; i += v)
                a0 = TOp.Accumulate(a0, Vector256.LoadUnsafe(ref lRef, i), Vector256.LoadUnsafe(ref rRef, i));

            sum += TOp.Horizontal(a0 + a1);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            Vector128<T> a0 = Vector128<T>.Zero;
            for (; i + v <= len; i += v)
                a0 = TOp.Accumulate(a0, Vector128.LoadUnsafe(ref lRef, i), Vector128.LoadUnsafe(ref rRef, i));

            sum += TOp.Horizontal(a0);
        }

        for (; i < len; i++)
            sum = TOp.Accumulate(sum, Unsafe.Add(ref lRef, i), Unsafe.Add(ref rRef, i));

        return sum;
    }

    public static T CosineSimilarity<TWidth, T, TMath>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
        where TWidth : struct, ISimdWidthPolicy
        where T : unmanaged, IFloatingPointIeee754<T>
        where TMath : struct, ISimdMathPolicy
    {
        if (left.Length != right.Length)
            SimdThrowHelper.ThrowLengthMismatch(nameof(right));

        nuint len = (nuint)left.Length;
        if (len == 0)
            return T.Zero;

        ref T lRef = ref MemoryMarshal.GetReference(left);
        ref T rRef = ref MemoryMarshal.GetReference(right);
        nuint i = 0;

        T dot = T.Zero;
        T normL = T.Zero;
        T normR = T.Zero;

        if (Use512<TWidth, T>() && len >= (nuint)Vector512<T>.Count)
        {
            nuint v = (nuint)Vector512<T>.Count;
            Vector512<T> d = Vector512<T>.Zero;
            Vector512<T> l = Vector512<T>.Zero;
            Vector512<T> r = Vector512<T>.Zero;
            for (; i + v <= len; i += v)
            {
                Vector512<T> x = Vector512.LoadUnsafe(ref lRef, i);
                Vector512<T> y = Vector512.LoadUnsafe(ref rRef, i);
                d = VectorPrimitives.Fma512<T, TMath>(x, y, d);
                l = VectorPrimitives.Fma512<T, TMath>(x, x, l);
                r = VectorPrimitives.Fma512<T, TMath>(y, y, r);
            }

            dot += Vector512.Sum(d);
            normL += Vector512.Sum(l);
            normR += Vector512.Sum(r);
        }

        if (Use256<TWidth, T>() && i + (nuint)Vector256<T>.Count <= len)
        {
            nuint v = (nuint)Vector256<T>.Count;
            Vector256<T> d = Vector256<T>.Zero;
            Vector256<T> l = Vector256<T>.Zero;
            Vector256<T> r = Vector256<T>.Zero;
            for (; i + v <= len; i += v)
            {
                Vector256<T> x = Vector256.LoadUnsafe(ref lRef, i);
                Vector256<T> y = Vector256.LoadUnsafe(ref rRef, i);
                d = VectorPrimitives.Fma256<T, TMath>(x, y, d);
                l = VectorPrimitives.Fma256<T, TMath>(x, x, l);
                r = VectorPrimitives.Fma256<T, TMath>(y, y, r);
            }

            dot += Vector256.Sum(d);
            normL += Vector256.Sum(l);
            normR += Vector256.Sum(r);
        }

        if (Use128<TWidth, T>() && i + (nuint)Vector128<T>.Count <= len)
        {
            nuint v = (nuint)Vector128<T>.Count;
            Vector128<T> d = Vector128<T>.Zero;
            Vector128<T> l = Vector128<T>.Zero;
            Vector128<T> r = Vector128<T>.Zero;
            for (; i + v <= len; i += v)
            {
                Vector128<T> x = Vector128.LoadUnsafe(ref lRef, i);
                Vector128<T> y = Vector128.LoadUnsafe(ref rRef, i);
                d = VectorPrimitives.Fma128<T, TMath>(x, y, d);
                l = VectorPrimitives.Fma128<T, TMath>(x, x, l);
                r = VectorPrimitives.Fma128<T, TMath>(y, y, r);
            }

            dot += Vector128.Sum(d);
            normL += Vector128.Sum(l);
            normR += Vector128.Sum(r);
        }

        for (; i < len; i++)
        {
            T x = Unsafe.Add(ref lRef, i);
            T y = Unsafe.Add(ref rRef, i);
            dot = VectorPrimitives.FmaScalar<T, TMath>(x, y, dot);
            normL = VectorPrimitives.FmaScalar<T, TMath>(x, x, normL);
            normR = VectorPrimitives.FmaScalar<T, TMath>(y, y, normR);
        }

        T denom = T.Sqrt(normL) * T.Sqrt(normR);
        return denom == T.Zero ? T.Zero : dot / denom;
    }
}
