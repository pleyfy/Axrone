namespace Axrone.Animation;

using Axrone.Simd;

/// <summary>Branch-lean Quat and time math for the animation hot path.</summary>
public static class FastMath
{
    /// <summary>
    /// Squared length below which a vector is treated as degenerate, derived from
    /// the package epsilon so the floor means "shorter than one epsilon".
    /// </summary>
    private const float DegenerateVectorLengthSq = AnimationConstants.SoaEpsilon * AnimationConstants.SoaEpsilon;

    /// <summary>Clamps to the unit interval; NaN maps to zero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp01(float value)
    {
        // Written so NaN fails the first test and becomes 0 instead of
        // propagating into poses through Lerp/Slerp.
        if (!(value > 0.0f))
        {
            return 0.0f;
        }

        return value > 1.0f ? 1.0f : value;
    }

    /// <summary>Zero-safe normalization; degenerate Quats become identity.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Quat Normalize(in Quat q)
    {
        float lenSq = (q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W);
        if (lenSq < AnimationConstants.QuaternionDegenerateLengthSq)
        {
            return Quat.Identity;
        }

        return Quat.Normalize(q);
    }

    /// <summary>
    /// Zero-safe vector normalization; degenerate vectors become
    /// <see cref="Vec3.Zero"/>, mirroring the Quat overload's contract.
    /// The vector path goes through the SIMD runtime so forced-scalar test
    /// overrides apply here too, and both tiers accumulate the squared length in
    /// the same order (<c>(x² + y²) + z²</c>) with the same reciprocal scale, so
    /// switching tiers cannot move a single bit of the result.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Vec3 Normalize(in Vec3 v)
    {
        if (SimdRuntime.IsSupported(SimdFeature.Vector128HardwareAccelerated))
        {
            Vector128<float> value = Vector128.Create(v.X, v.Y, v.Z, 0.0f);
            Vector128<float> squares = value * value;
            float lenSq = (squares[0] + squares[1]) + squares[2];
            if (lenSq < DegenerateVectorLengthSq)
            {
                return Vec3.Zero;
            }

            float invLen = 1.0f / MathF.Sqrt(lenSq);
            Vector128<float> scaled = value * Vector128.Create(invLen);
            return new Vec3(scaled[0], scaled[1], scaled[2]);
        }

        float scalarLenSq = (v.X * v.X) + (v.Y * v.Y) + (v.Z * v.Z);
        if (scalarLenSq < DegenerateVectorLengthSq)
        {
            return Vec3.Zero;
        }

        float scalarInvLen = 1.0f / MathF.Sqrt(scalarLenSq);
        return new Vec3(v.X * scalarInvLen, v.Y * scalarInvLen, v.Z * scalarInvLen);
    }

    /// <summary>
    /// Spherical interpolation with antipodal fix and linear fallback. The
    /// implementation and its error budget live in <see cref="Quat.SlerpFast"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Quat Slerp(in Quat q1, in Quat q2, float t) => Quat.SlerpFast(q1, q2, t);

    /// <summary>Shortest-arc rotation from one direction to another.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Quat QuatFromTo(in Vec3 from, in Vec3 to)
    {
        Vec3 v0 = Vec3.Normalize(from);
        Vec3 v1 = Vec3.Normalize(to);
        float d = Vec3.Dot(v0, v1);

        if (d >= 1.0f - AnimationConstants.SoaEpsilon)
        {
            return Quat.Identity;
        }

        if (d <= -1.0f + AnimationConstants.SoaEpsilon)
        {
            Vec3 axis = Vec3.Cross(Vec3.UnitX, v0);
            if (axis.LengthSquared() < AnimationConstants.SoaEpsilon)
            {
                axis = Vec3.Cross(Vec3.UnitY, v0);
            }

            axis = Vec3.Normalize(axis);
            return Quat.CreateFromAxisAngle(axis, MathF.PI);
        }

        Vec3 a = Vec3.Cross(v0, v1);
        Quat q = new(a.X, a.Y, a.Z, 1.0f + d);
        return Quat.Normalize(q);
    }

    /// <summary>Wraps time into [0, duration).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float WrapTime(float time, float duration)
    {
        if (duration <= 0.0f)
        {
            return 0.0f;
        }

        float m = time % duration;
        return m < 0.0f ? m + duration : m;
    }

    /// <summary>
    /// Finds the key segment a time falls into: the index <c>i</c> with
    /// <c>times[i] &lt;= time</c> and <c>time &lt; times[i + 1]</c>, clamped into
    /// <c>[0, times.Length - 2]</c> so the result always names a readable pair of
    /// adjacent keys. Out-of-range times therefore clamp to the first or last
    /// segment instead of faulting, which is what lets callers sample without
    /// pre-clamping. Binary search, logarithmic in the key count.
    /// </summary>
    /// <param name="times">Ascending key times, as validated by the channel ctor.</param>
    /// <param name="time">Time to locate.</param>
    /// <returns>The segment index holding <paramref name="time"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FindSegment(ReadOnlySpan<float> times, float time)
    {
        int low = 0;
        int high = times.Length - 1;
        while (low <= high)
        {
            int mid = (low + high) >> 1;
            if (times[mid] <= time)
            {
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return Math.Clamp(low - 1, 0, times.Length - 2);
    }

    /// <summary>
    /// Hinted <see cref="FindSegment(ReadOnlySpan{float}, float)"/>: same result,
    /// but a repeated walk through one channel in playback order resolves in a
    /// constant number of comparisons instead of a fresh binary search per frame.
    /// The hint is only ever a starting guess — the candidate is verified against
    /// the key times before it is returned, so a stale or wrong hint costs one
    /// binary search and can never change the answer. That verification is also
    /// what makes the hint safe to share across threads: a racing writer costs
    /// speed, never correctness.
    /// </summary>
    /// <param name="times">Ascending key times, as validated by the channel ctor.</param>
    /// <param name="time">Time to locate.</param>
    /// <param name="hint">
    /// Previous result for this channel, and the slot the new result is written
    /// back to. A hint outside the valid range is discarded.
    /// </param>
    /// <returns>The segment index holding <paramref name="time"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FindSegment(ReadOnlySpan<float> times, float time, ref int hint)
    {
        int lastSegment = times.Length - 2;
        if (lastSegment < 0)
        {
            // Fewer than two keys: no segment pair exists to name, so there is
            // nothing a hint could ever improve on. Callers sample single-key and
            // empty channels before reaching the search.
            hint = 0;
            return 0;
        }

        int candidate = (uint)hint <= (uint)lastSegment ? hint : 0;
        if (IsSegment(times, time, candidate, lastSegment))
        {
            hint = candidate;
            return candidate;
        }

        if (candidate < lastSegment && IsSegment(times, time, candidate + 1, lastSegment))
        {
            hint = candidate + 1;
            return candidate + 1;
        }

        int segment = FindSegment(times, time);
        hint = segment;
        return segment;
    }

    /// <summary>
    /// Tests whether <paramref name="segment"/> is the segment holding
    /// <paramref name="time"/>. Because the key times ascend, a segment that
    /// brackets the time is uniquely the right answer; the last segment also
    /// absorbs every time past its start, which is what the clamp in the
    /// unhinted search encodes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSegment(ReadOnlySpan<float> times, float time, int segment, int lastSegment) =>
        times[segment] <= time && (segment == lastSegment || time < times[segment + 1]);

    /// <summary>Rotates a vector without building a matrix.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Vec3 RotateVector(in Quat q, in Vec3 v)
    {
        Vec3 qv = new(q.X, q.Y, q.Z);
        Vec3 t = 2.0f * Vec3.Cross(qv, v);
        return v + (q.W * t) + Vec3.Cross(qv, t);
    }

    /// <summary>Hamilton product.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Quat Multiply(in Quat a, in Quat b) => a * b;

    /// <summary>Conjugate (unit-Quat inverse).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Quat Invert(in Quat q) => q.Conjugate();

    /// <summary>
    /// Zero-safe general inverse: unit inputs match <see cref="Invert"/> bit-for-bit
    /// (multiplication by exactly 1.0), while degenerate inputs yield identity
    /// instead of NaN. For authoring data that may not be normalized.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static Quat InvertSafe(in Quat q)
    {
        float lenSq = (q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W);
        if (lenSq < AnimationConstants.QuaternionDegenerateLengthSq)
        {
            return Quat.Identity;
        }

        return Quat.Inverse<ReturnIdentityPolicy>(q);
    }

    /// <summary>
    /// Concatenates a local transform onto its parent world transform: the single
    /// home for hierarchy composition (forward kinematics, subtree refresh, pose
    /// evaluation all route here, so the math cannot drift between call sites).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ConcatenateLocal(
        in Vec3 parentTranslation,
        in Quat parentRotation,
        in Vec3 parentScale,
        in Vec3 localTranslation,
        in Quat localRotation,
        in Vec3 localScale,
        out Vec3 outTranslation,
        out Quat outRotation,
        out Vec3 outScale)
    {
        outScale = parentScale * localScale;
        outRotation = Normalize(parentRotation * localRotation);
        outTranslation = parentTranslation + Vec3.Transform(localTranslation * parentScale, parentRotation);
    }

    /// <summary>Composes a column-major TRS matrix.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void ComposeTransformMatrix(in Vec3 translation, in Quat rotation, in Vec3 scale, Span<float> output)
    {
        float xx = rotation.X * rotation.X;
        float yy = rotation.Y * rotation.Y;
        float zz = rotation.Z * rotation.Z;
        float xy = rotation.X * rotation.Y;
        float xz = rotation.X * rotation.Z;
        float yz = rotation.Y * rotation.Z;
        float wx = rotation.W * rotation.X;
        float wy = rotation.W * rotation.Y;
        float wz = rotation.W * rotation.Z;

        output[0] = (1.0f - (2.0f * (yy + zz))) * scale.X;
        output[1] = (2.0f * (xy - wz)) * scale.Y;
        output[2] = (2.0f * (xz + wy)) * scale.Z;
        output[3] = translation.X;

        output[4] = (2.0f * (xy + wz)) * scale.X;
        output[5] = (1.0f - (2.0f * (xx + zz))) * scale.Y;
        output[6] = (2.0f * (yz - wx)) * scale.Z;
        output[7] = translation.Y;

        output[8] = (2.0f * (xz - wy)) * scale.X;
        output[9] = (2.0f * (yz + wx)) * scale.Y;
        output[10] = (1.0f - (2.0f * (xx + yy))) * scale.Z;
        output[11] = translation.Z;

        output[12] = 0.0f;
        output[13] = 0.0f;
        output[14] = 0.0f;
        output[15] = 1.0f;
    }

    /// <summary>
    /// Vector lerp through the shared SIMD driver, so forced-scalar test
    /// overrides apply here too. Bit-identical to the previous inline
    /// 256/128-bit ladder: both evaluate <c>from + (alpha * (to - from))</c>
    /// as a separate multiply-add.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void VectorizedLerp(ReadOnlySpan<float> from, ReadOnlySpan<float> to, float alpha, Span<float> destination)
        => SimdFloat32.VectorLerp(from, to, alpha, destination);

    /// <summary>Row-major 4x4 product via the SIMD/FMA path in <see cref="Mat4"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MultiplyMatrix4x4(ReadOnlySpan<float> a, ReadOnlySpan<float> b, Span<float> dest)
    {
        Mat4 left = MemoryMarshal.Cast<float, Mat4>(a)[0];
        Mat4 right = MemoryMarshal.Cast<float, Mat4>(b)[0];
        MemoryMarshal.Cast<float, Mat4>(dest)[0] = Mat4.Multiply(left, right);
    }
}
