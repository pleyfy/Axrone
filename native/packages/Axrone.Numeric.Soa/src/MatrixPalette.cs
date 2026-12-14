namespace Axrone.Numeric.Soa;

/// <summary>
/// Structure-of-arrays palette of column-major 4x4 skinning matrices, backed
/// by a single-column <see cref="SoaTable{TElement}"/> of 16 floats per bone.
/// Matrix math itself lives in <see cref="SoaMat4Ops"/> (Axrone.Simd).
/// </summary>
public sealed class SoaMatrixPalette : IDisposable
{
    private readonly SoaTable<float> _table;

    /// <summary>Creates an identity palette.</summary>
    /// <param name="boneCount">Number of matrices.</param>
    public SoaMatrixPalette(int boneCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(boneCount);
        _table = new SoaTable<float>(checked(boneCount * 16));
        Span<float> data = _table.GetColumnSpan();
        for (int index = 0; index < boneCount; index++)
        {
            int offset = index * 16;
            data[offset] = 1f;
            data[offset + 5] = 1f;
            data[offset + 10] = 1f;
            data[offset + 15] = 1f;
        }
    }

    /// <summary>Gets the number of matrices.</summary>
    public int BoneCount => _table.Length / 16;

    /// <summary>Gets the number of matrices (alias of <see cref="BoneCount"/>).</summary>
    public int Count => BoneCount;

    private Span<float> Data => _table.GetColumnSpan();

    /// <summary>Gets one matrix as a writable slice of 16 floats.</summary>
    public Span<float> Slice(int index)
    {
        ValidateBone(index);
        return Data.Slice(index * 16, 16);
    }

    /// <summary>Composes every matrix from a pose's translation/rotation/scale lanes.</summary>
    public void ComposeFrom(SoaPoseBuffer pose)
    {
        ArgumentNullException.ThrowIfNull(pose);
        int count = Math.Min(BoneCount, pose.BoneCount);
        Span<float> target = Data;
        ReadOnlySpan<float> translations = MemoryMarshal.Cast<Vec3, float>(pose.Translations);
        ReadOnlySpan<float> rotations = MemoryMarshal.Cast<Quat, float>(pose.Rotations);
        ReadOnlySpan<float> scales = MemoryMarshal.Cast<Vec3, float>(pose.Scales);

        for (int index = 0; index < count; index++)
        {
            int vectorOffset = index * 3;
            int quaternionOffset = index * 4;
            SoaMat4Ops.Compose(
                target,
                index * 16,
                translations[vectorOffset],
                translations[vectorOffset + 1],
                translations[vectorOffset + 2],
                rotations[quaternionOffset],
                rotations[quaternionOffset + 1],
                rotations[quaternionOffset + 2],
                rotations[quaternionOffset + 3],
                scales[vectorOffset],
                scales[vectorOffset + 1],
                scales[vectorOffset + 2]);
        }
    }

    /// <summary>Multiplies every matrix by its parent matrix.</summary>
    public void MultiplyParent(SoaMatrixPalette parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        int count = Math.Min(Count, parent.Count);
        Span<float> target = Data;
        ReadOnlySpan<float> parentData = parent.Data;

        for (int index = 0; index < count; index++)
            SoaMat4Ops.Multiply(target, index * 16, parentData, index * 16, target, index * 16);
    }

    /// <inheritdoc />
    public void Dispose() => _table.Dispose();

    private void ValidateBone(int index)
    {
        if ((uint)index >= (uint)BoneCount)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(index));
    }
}
