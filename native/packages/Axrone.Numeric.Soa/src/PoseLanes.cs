namespace Axrone.Numeric.Soa;

/// <summary>
/// Allocation-free lane view over pose storage: translation, rotation, scale and
/// curve blocks sharing one bone index. Storage backings lay those blocks out
/// as interleaved floats (3 per translation/scale, 4 per rotation), so a view
/// is four slice headers and no copy. Kernel code operates on lanes; pose
/// storage and interchange storage share this one contract without either
/// side owning the other's representation.
/// </summary>
public readonly ref struct PoseLanes
{
    private readonly Span<float> _translations;
    private readonly Span<float> _rotations;
    private readonly Span<float> _scales;
    private readonly Span<float> _curves;

    /// <summary>Wraps existing lane storage; lengths must cover <paramref name="boneCount"/> bones.</summary>
    public PoseLanes(Span<float> translations, Span<float> rotations, Span<float> scales, Span<float> curves, int boneCount)
    {
        if (boneCount < 0
            || translations.Length < boneCount * 3
            || rotations.Length < boneCount * 4
            || scales.Length < boneCount * 3)
        {
            SoaThrowHelper.ThrowArgument(
                "Pose lane spans do not cover the declared bone count.",
                nameof(boneCount));
        }

        _translations = translations;
        _rotations = rotations;
        _scales = scales;
        _curves = curves;
        BoneCount = boneCount;
    }

    /// <summary>Bone count addressed by every lane.</summary>
    public int BoneCount { get; }

    /// <summary>Translation lane (3 floats per bone).</summary>
    public Span<Vec3> Translations => MemoryMarshal.Cast<float, Vec3>(_translations);

    /// <summary>Rotation lane (4 floats per bone).</summary>
    public Span<Quat> Rotations => MemoryMarshal.Cast<float, Quat>(_rotations);

    /// <summary>Scale lane (3 floats per bone).</summary>
    public Span<Vec3> Scales => MemoryMarshal.Cast<float, Vec3>(_scales);

    /// <summary>Curve channels; empty for curve-less storage such as <see cref="SoaPoseBuffer"/>.</summary>
    public Span<float> Curves => _curves;

    /// <summary>Read-only view over the same storage.</summary>
    public ReadOnlyPoseLanes AsReadOnly() => new(_translations, _rotations, _scales, _curves, BoneCount);

    /// <summary>Views a SoA pose buffer's lanes without copying (curves are empty).</summary>
    public static PoseLanes FromSoa(SoaPoseBuffer pose)
    {
        ArgumentNullException.ThrowIfNull(pose);
        return new PoseLanes(
            MemoryMarshal.Cast<Vec3, float>(pose.Translations),
            MemoryMarshal.Cast<Quat, float>(pose.Rotations),
            MemoryMarshal.Cast<Vec3, float>(pose.Scales),
            default,
            pose.BoneCount);
    }
}

/// <summary>Read-only counterpart of <see cref="PoseLanes"/> for kernel sources.</summary>
public readonly ref struct ReadOnlyPoseLanes
{
    private readonly ReadOnlySpan<float> _translations;
    private readonly ReadOnlySpan<float> _rotations;
    private readonly ReadOnlySpan<float> _scales;
    private readonly ReadOnlySpan<float> _curves;

    /// <summary>Wraps existing lane storage; lengths must cover <paramref name="boneCount"/> bones.</summary>
    public ReadOnlyPoseLanes(ReadOnlySpan<float> translations, ReadOnlySpan<float> rotations, ReadOnlySpan<float> scales, ReadOnlySpan<float> curves, int boneCount)
    {
        if (boneCount < 0
            || translations.Length < boneCount * 3
            || rotations.Length < boneCount * 4
            || scales.Length < boneCount * 3)
        {
            SoaThrowHelper.ThrowArgument(
                "Pose lane spans do not cover the declared bone count.",
                nameof(boneCount));
        }

        _translations = translations;
        _rotations = rotations;
        _scales = scales;
        _curves = curves;
        BoneCount = boneCount;
    }

    /// <summary>Bone count addressed by every lane.</summary>
    public int BoneCount { get; }

    /// <summary>Translation lane (3 floats per bone).</summary>
    public ReadOnlySpan<Vec3> Translations => MemoryMarshal.Cast<float, Vec3>(_translations);

    /// <summary>Rotation lane (4 floats per bone).</summary>
    public ReadOnlySpan<Quat> Rotations => MemoryMarshal.Cast<float, Quat>(_rotations);

    /// <summary>Scale lane (3 floats per bone).</summary>
    public ReadOnlySpan<Vec3> Scales => MemoryMarshal.Cast<float, Vec3>(_scales);

    /// <summary>Curve channels; empty for curve-less storage such as <see cref="SoaPoseBuffer"/>.</summary>
    public ReadOnlySpan<float> Curves => _curves;

    /// <summary>Views a Soa pose buffer's lanes without copying (curves are empty).</summary>
    public static ReadOnlyPoseLanes FromSoa(SoaPoseBuffer pose)
    {
        ArgumentNullException.ThrowIfNull(pose);
        return new ReadOnlyPoseLanes(
            MemoryMarshal.Cast<Vec3, float>(pose.Translations),
            MemoryMarshal.Cast<Quat, float>(pose.Rotations),
            MemoryMarshal.Cast<Vec3, float>(pose.Scales),
            default,
            pose.BoneCount);
    }
}
