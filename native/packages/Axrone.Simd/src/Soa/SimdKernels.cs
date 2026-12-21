namespace Axrone.Simd;

/// <summary>
/// Column kernels operating on raw spans, delegated to the policy vector
/// driver so tier selection (including forced-scalar test overrides) lives in
/// exactly one place. Fill and zeroing use the runtime-optimized span
/// primitives; copies use memmove semantics.
/// </summary>
internal static class SimdColumnKernels
{
    /// <summary>Element-wise copy; lengths must match exactly.</summary>
    internal static void Copy<T>(ReadOnlySpan<T> source, Span<T> destination) where T : unmanaged
    {
        if (source.Length != destination.Length)
            SoaThrowHelper.ThrowArgument(nameof(destination), "Source and destination columns must have identical lengths.");

        source.CopyTo(destination);
    }

    /// <summary>Zeroes a column.</summary>
    internal static void Zero<T>(Span<T> column) where T : unmanaged
        => column.Clear();

    /// <summary><c>destination[i] += source[i]</c> for every row; lengths must match exactly.</summary>
    internal static void AddInPlace(Span<float> destination, ReadOnlySpan<float> source)
    {
        if (destination.Length != source.Length)
            SoaThrowHelper.ThrowArgument(nameof(source), "Source and destination columns must have identical lengths.");

        SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(destination, source, destination);
    }

    /// <summary><c>column[i] *= scale</c> for every row.</summary>
    internal static void ScaleInPlace(Span<float> column, float scale)
        => SimdVectorDriver.UnaryScalar<MaxWidthPolicy, float, ScaleOp<float>>(column, scale, 0f, column);

    /// <summary>Assigns <paramref name="value"/> to every row.</summary>
    internal static void Fill(Span<float> column, float value)
        => column.Fill(value);
}
