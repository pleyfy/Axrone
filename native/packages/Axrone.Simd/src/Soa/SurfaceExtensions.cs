namespace Axrone.Simd;

/// <summary>
/// C# 14 extension members over the SoA surfaces: float-column convenience
/// accessors plus SIMD-backed in-place column operations. Works on tables,
/// views and any other <see cref="ISoaReadOnlySurface"/> /
/// <see cref="ISoaMutableSurface"/> implementation, including ref structs.
/// </summary>
public static class SoaSurfaceExtensions
{
    extension<TSurface>(TSurface surface)
        where TSurface : ISoaReadOnlySurface, allows ref struct
    {
        /// <summary>Returns the read-only span of a float column.</summary>
        public ReadOnlySpan<float> FloatColumnReadOnly(SoaColumn<float> column)
            => surface.GetColumnReadOnly<float>(column);

        /// <summary>Returns the read-only span of the float column at <paramref name="columnIndex"/>.</summary>
        public ReadOnlySpan<float> FloatColumnReadOnly(int columnIndex)
            => surface.GetColumnReadOnly<float>(columnIndex);
    }

    extension<TSurface>(TSurface surface)
        where TSurface : ISoaMutableSurface, allows ref struct
    {
        /// <summary>Returns the writable span of a float column.</summary>
        public Span<float> FloatColumn(SoaColumn<float> column)
            => surface.GetColumn<float>(column);

        /// <summary>Assigns <paramref name="value"/> to every row of a float column (SIMD).</summary>
        public void FillFloat(SoaColumn<float> column, float value)
            => SimdColumnKernels.Fill(surface.GetColumn<float>(column), value);

        /// <summary><c>destination[i] += source[i]</c> over two float columns (SIMD).</summary>
        public void AddFloat(SoaColumn<float> destination, SoaColumn<float> source)
            => SimdColumnKernels.AddInPlace(surface.GetColumn<float>(destination), surface.GetColumnReadOnly<float>(source));

        /// <summary><c>column[i] *= scale</c> for every row of a float column (SIMD).</summary>
        public void ScaleFloat(SoaColumn<float> column, float scale)
            => SimdColumnKernels.ScaleInPlace(surface.GetColumn<float>(column), scale);

        /// <summary>Copies one column into another of the same surface.</summary>
        public void CopyFloat(SoaColumn<float> destination, SoaColumn<float> source)
            => SimdColumnKernels.Copy(surface.GetColumnReadOnly<float>(source), surface.GetColumn<float>(destination));
    }
}
