namespace Axrone.Simd;

/// <summary>
/// Policy-parameterized FMA and horizontal primitives shared by every op.
/// FMA honouring is decided here, once: strict math fuses only when the
/// active <see cref="SimdRuntime"/> reports FMA support; otherwise the
/// operation degrades to a separate multiply-add with identical rounding to
/// the scalar reference loops it replaces.
/// </summary>
internal static class VectorPrimitives
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsUnsignedInteger<T>() where T : unmanaged
        => typeof(T) == typeof(byte)
            || typeof(T) == typeof(ushort)
            || typeof(T) == typeof(uint)
            || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(nuint);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsFloatingPoint<T>() where T : unmanaged
        => typeof(T) == typeof(float) || typeof(T) == typeof(double);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool CanFuse<TMath>() where TMath : struct, ISimdMathPolicy
        => !TMath.UseFmaEstimate && SimdRuntime.IsSupported(SimdFeature.Fma);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector512<T> Fma512<T, TMath>(Vector512<T> a, Vector512<T> b, Vector512<T> c)
        where T : unmanaged
        where TMath : struct, ISimdMathPolicy
    {
        if (typeof(T) == typeof(float))
        {
            Vector512<float> fa = a.AsSingle();
            Vector512<float> fb = b.AsSingle();
            Vector512<float> fc = c.AsSingle();
            return (CanFuse<TMath>()
                ? Vector512.FusedMultiplyAdd(fa, fb, fc)
                : (fa * fb) + fc).As<float, T>();
        }

        if (typeof(T) == typeof(double))
        {
            Vector512<double> da = a.AsDouble();
            Vector512<double> db = b.AsDouble();
            Vector512<double> dc = c.AsDouble();
            return (CanFuse<TMath>()
                ? Vector512.FusedMultiplyAdd(da, db, dc)
                : (da * db) + dc).As<double, T>();
        }

        return (a * b) + c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<T> Fma256<T, TMath>(Vector256<T> a, Vector256<T> b, Vector256<T> c)
        where T : unmanaged
        where TMath : struct, ISimdMathPolicy
    {
        if (typeof(T) == typeof(float))
        {
            Vector256<float> fa = a.AsSingle();
            Vector256<float> fb = b.AsSingle();
            Vector256<float> fc = c.AsSingle();
            return (CanFuse<TMath>()
                ? Vector256.FusedMultiplyAdd(fa, fb, fc)
                : (fa * fb) + fc).As<float, T>();
        }

        if (typeof(T) == typeof(double))
        {
            Vector256<double> da = a.AsDouble();
            Vector256<double> db = b.AsDouble();
            Vector256<double> dc = c.AsDouble();
            return (CanFuse<TMath>()
                ? Vector256.FusedMultiplyAdd(da, db, dc)
                : (da * db) + dc).As<double, T>();
        }

        return (a * b) + c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<T> Fma128<T, TMath>(Vector128<T> a, Vector128<T> b, Vector128<T> c)
        where T : unmanaged
        where TMath : struct, ISimdMathPolicy
    {
        if (typeof(T) == typeof(float))
        {
            Vector128<float> fa = a.AsSingle();
            Vector128<float> fb = b.AsSingle();
            Vector128<float> fc = c.AsSingle();
            return (CanFuse<TMath>()
                ? Vector128.FusedMultiplyAdd(fa, fb, fc)
                : (fa * fb) + fc).As<float, T>();
        }

        if (typeof(T) == typeof(double))
        {
            Vector128<double> da = a.AsDouble();
            Vector128<double> db = b.AsDouble();
            Vector128<double> dc = c.AsDouble();
            return (CanFuse<TMath>()
                ? Vector128.FusedMultiplyAdd(da, db, dc)
                : (da * db) + dc).As<double, T>();
        }

        return (a * b) + c;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T FmaScalar<T, TMath>(T a, T b, T c)
        where T : unmanaged, INumber<T>
        where TMath : struct, ISimdMathPolicy
    {
        if (CanFuse<TMath>())
        {
            if (typeof(T) == typeof(float))
            {
                float r = MathF.FusedMultiplyAdd(Unsafe.As<T, float>(ref a), Unsafe.As<T, float>(ref b), Unsafe.As<T, float>(ref c));
                return Unsafe.As<float, T>(ref r);
            }

            if (typeof(T) == typeof(double))
            {
                double r = Math.FusedMultiplyAdd(Unsafe.As<T, double>(ref a), Unsafe.As<T, double>(ref b), Unsafe.As<T, double>(ref c));
                return Unsafe.As<double, T>(ref r);
            }
        }

        return (a * b) + c;
    }

    /// <summary>Scalar minNum-style minimum: native floating semantics where defined, generic min otherwise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T MinNativeValue<T>(T a, T b) where T : unmanaged, INumber<T>
    {
        if (typeof(T) == typeof(float))
        {
            float r = MathF.Min(Unsafe.As<T, float>(ref a), Unsafe.As<T, float>(ref b));
            return Unsafe.As<float, T>(ref r);
        }

        if (typeof(T) == typeof(double))
        {
            double r = Math.Min(Unsafe.As<T, double>(ref a), Unsafe.As<T, double>(ref b));
            return Unsafe.As<double, T>(ref r);
        }

        return T.Min(a, b);
    }

    /// <summary>Scalar maxNum-style maximum: native floating semantics where defined, generic max otherwise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T MaxNativeValue<T>(T a, T b) where T : unmanaged, INumber<T>
    {
        if (typeof(T) == typeof(float))
        {
            float r = MathF.Max(Unsafe.As<T, float>(ref a), Unsafe.As<T, float>(ref b));
            return Unsafe.As<float, T>(ref r);
        }

        if (typeof(T) == typeof(double))
        {
            double r = Math.Max(Unsafe.As<T, double>(ref a), Unsafe.As<T, double>(ref b));
            return Unsafe.As<double, T>(ref r);
        }

        return T.Max(a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T HorizontalMin<T, TMath>(Vector128<T> v)
        where T : unmanaged, INumber<T>
        where TMath : struct, ISimdMathPolicy
    {
        T best = v.GetElement(0);
        for (int k = 1; k < Vector128<T>.Count; k++)
        {
            T elem = v.GetElement(k);
            best = TMath.UseFastNative ? MinNativeValue(elem, best) : T.Min(best, elem);
        }

        return best;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T HorizontalMax<T, TMath>(Vector128<T> v)
        where T : unmanaged, INumber<T>
        where TMath : struct, ISimdMathPolicy
    {
        T best = v.GetElement(0);
        for (int k = 1; k < Vector128<T>.Count; k++)
        {
            T elem = v.GetElement(k);
            best = TMath.UseFastNative ? MaxNativeValue(elem, best) : T.Max(best, elem);
        }

        return best;
    }
}
