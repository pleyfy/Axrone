namespace Axrone.Batching;

using Axrone.Simd;

/// <summary>
/// Batch geometry kernels over the <see cref="Axrone.Numeric"/> primitives.
/// </summary>
/// <remarks>
/// <c>Axrone.Simd</c> covers flat numeric spans; this layer adds the engine-typed shapes on
/// top — positions, directions, bounds. Everything here is span-in/span-out and writes results into
/// a caller-owned destination, so a kernel can target a slot handed over from a pool without an
/// intermediate copy.
/// </remarks>
public static unsafe partial class SimdBatchKernels
{
    /// <summary>
    /// Transforms positions by <paramref name="matrix"/>, ignoring the perspective row.
    /// </summary>
    /// <param name="source">Positions to transform.</param>
    /// <param name="destination">Receives the results; must be at least <paramref name="source"/>.Length.</param>
    /// <param name="matrix">Row-major transform.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
    /// <remarks>
    /// Deliberately scalar: the 8-wide AoS-gather version measured slower than this loop at every
    /// batch size (see <c>GeometryKernelBenchmarks</c>).
    /// <see cref="Vec3.Transform(Vec3, Mat4)"/> fuses the row multiply-add chain, so the loop
    /// already issues vector instructions.
    /// </remarks>
    public static void TransformPositions3D(ReadOnlySpan<Vec3> source, Span<Vec3> destination, in Mat4 matrix)
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);

        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = Vec3.Transform(source[i], matrix);
        }
    }

    /// <summary>
    /// Transforms homogeneous vectors by <paramref name="matrix"/>, including the perspective row.
    /// </summary>
    /// <param name="source">Vectors to transform.</param>
    /// <param name="destination">Receives the results; must be at least <paramref name="source"/>.Length.</param>
    /// <param name="matrix">Row-major transform.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
    /// <remarks>
    /// Deliberately scalar: the 2-wide vector version measured at best tied with this loop
    /// (see <c>GeometryKernelBenchmarks</c>), and the simpler code wins ties.
    /// </remarks>
    public static void TransformAffine(ReadOnlySpan<Vec4> source, Span<Vec4> destination, in Mat4 matrix)
    {
        ThrowHelper.ValidateDestinationSpan(source, destination);

        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = matrix * source[i];
        }
    }

    /// <summary>
    /// Advances positions by velocity: <c>position += velocity * deltaTime</c>.
    /// </summary>
    /// <param name="positions">Positions to advance in place.</param>
    /// <param name="velocities">Per-position velocity.</param>
    /// <param name="deltaTime">Elapsed time to integrate over.</param>
    /// <exception cref="ArgumentException"><paramref name="velocities"/> is shorter than <paramref name="positions"/>.</exception>
    /// <remarks>
    /// Both spans are contiguous in component order, so this runs as a flat Axpy pass over
    /// <c>count * 3</c> floats through <see cref="SimdFloat32.Axpy"/> (256-bit capped and
    /// separate multiply-add by measurement; see Axrone.Simd).
    /// </remarks>
    public static void IntegrateVelocity(Span<Vec3> positions, ReadOnlySpan<Vec3> velocities, float deltaTime)
    {
        if (velocities.Length < positions.Length)
        {
            ThrowHelper.ThrowMismatchedSpans();
        }

        var positionFloats = MemoryMarshal.Cast<Vec3, float>(positions);
        var velocityFloats = MemoryMarshal.Cast<Vec3, float>(velocities)[..positionFloats.Length];
        SimdFloat32.Axpy(deltaTime, velocityFloats, positionFloats, positionFloats);
    }
}
