namespace Axrone.Numeric.Soa;

/// <summary>Allocation-free handle to one bone inside a <see cref="SoaPoseBuffer"/>.</summary>
public readonly struct SoaBoneHandle
{
    private readonly SoaPoseBuffer _pose;

    internal SoaBoneHandle(SoaPoseBuffer pose, int index)
    {
        _pose = pose;
        Index = index;
    }

    /// <summary>Gets the bone index.</summary>
    public int Index { get; }

    /// <summary>Gets the pose buffer.</summary>
    public SoaPoseBuffer Pose => _pose;

    /// <summary>Writes the local translation.</summary>
    public void SetTranslation(float x, float y, float z) => _pose.Translations[Index] = new Vec3(x, y, z);

    /// <summary>Writes the local rotation.</summary>
    public void SetRotation(float x, float y, float z, float w) => _pose.Rotations[Index] = new Quat(x, y, z, w);

    /// <summary>Writes the local scale.</summary>
    public void SetScale(float x, float y, float z) => _pose.Scales[Index] = new Vec3(x, y, z);

    /// <summary>Copies another bone's local transform.</summary>
    public void CopyFrom(in SoaBoneHandle source)
    {
        _pose.Translations[Index] = source._pose.Translations[source.Index];
        _pose.Rotations[Index] = source._pose.Rotations[source.Index];
        _pose.Scales[Index] = source._pose.Scales[source.Index];
    }
}

/// <summary>
/// Structure-of-arrays pose: translations, rotations and scales for a fixed
/// bone count, backed by a single <see cref="SoaTable{TAlignment,TZeroing,TGrowth}"/>
/// slab. The three columns share the bone index, so a bone handle addresses
/// all of them at once. Rest pose is identity rotation, unit scale and zero
/// translation (not a rig rest pose).
/// </summary>
public sealed class SoaPoseBuffer : IDisposable
{
    private const float SlerpEpsilon = 1e-6f;
    private const float SlerpThreshold = 0.9995f;

    private static readonly (SoaSchema Schema, SoaColumn<Vec3> Translation, SoaColumn<Quat> Rotation, SoaColumn<Vec3> Scale) s_layout = CreateLayout();
    private static readonly Quat s_identityRotation = new(0f, 0f, 0f, 1f);
    private static readonly Vec3 s_unitScale = new(1f, 1f, 1f);

    private readonly SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> _table;

    private static (SoaSchema Schema, SoaColumn<Vec3> Translation, SoaColumn<Quat> Rotation, SoaColumn<Vec3> Scale) CreateLayout()
    {
        var builder = new SoaSchemaBuilder();
        SoaColumn<Vec3> translation = builder.Add<Vec3>("translation");
        SoaColumn<Quat> rotation = builder.Add<Quat>("rotation");
        SoaColumn<Vec3> scale = builder.Add<Vec3>("scale");
        return (builder.Build(), translation, rotation, scale);
    }

    /// <summary>Creates a rest pose.</summary>
    /// <param name="boneCount">Number of bones.</param>
    public SoaPoseBuffer(int boneCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(boneCount);
        _table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(s_layout.Schema, boneCount);
        ResetToRest();
    }

    /// <summary>Gets the bone count.</summary>
    public int BoneCount => _table.Length;

    /// <summary>Gets the translation lane (3 floats per bone).</summary>
    public Span<Vec3> Translations => _table.GetColumnSpan(s_layout.Translation);

    /// <summary>Gets the rotation lane (4 floats per bone).</summary>
    public Span<Quat> Rotations => _table.GetColumnSpan(s_layout.Rotation);

    /// <summary>Gets the scale lane (3 floats per bone).</summary>
    public Span<Vec3> Scales => _table.GetColumnSpan(s_layout.Scale);

    /// <summary>Gets a bone handle.</summary>
    /// <param name="index">Bone index.</param>
    /// <returns>A stack-only handle.</returns>
    public SoaBoneHandle Bone(int index)
    {
        if ((uint)index >= (uint)BoneCount)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(index));
        return new SoaBoneHandle(this, index);
    }

    /// <summary>Resets every bone to the rest transform (zero translation, identity rotation, unit scale).</summary>
    public void ResetToRest()
    {
        Translations.Clear();
        Rotations.Fill(s_identityRotation);
        Scales.Fill(s_unitScale);
    }

    /// <summary>
    /// Interpolates three pose buffers over the overlapping bone range:
    /// translations and scales lerp component-wise, rotations slerp with
    /// shortest-path correction and a normalized linear fallback.
    /// </summary>
    public void LerpAll(SoaPoseBuffer left, SoaPoseBuffer right, float t)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        int count = Math.Min(BoneCount, Math.Min(left.BoneCount, right.BoneCount));
        float inverse = 1f - t;

        Span<Vec3> dT = Translations;
        ReadOnlySpan<Vec3> lT = left.Translations;
        ReadOnlySpan<Vec3> rT = right.Translations;
        Span<Vec3> dS = Scales;
        ReadOnlySpan<Vec3> lS = left.Scales;
        ReadOnlySpan<Vec3> rS = right.Scales;
        Span<Quat> dR = Rotations;
        ReadOnlySpan<Quat> lR = left.Rotations;
        ReadOnlySpan<Quat> rR = right.Rotations;

        for (int i = 0; i < count; i++)
        {
            dT[i] = (lT[i] * inverse) + (rT[i] * t);
            dS[i] = (lS[i] * inverse) + (rS[i] * t);
            dR[i] = SlerpBone(lR[i], rR[i], t);
        }
    }

    /// <summary>Copies another pose over the overlapping bone range.</summary>
    public void CopyFrom(SoaPoseBuffer source)
    {
        ArgumentNullException.ThrowIfNull(source);
        int count = Math.Min(BoneCount, source.BoneCount);
        source.Translations[..count].CopyTo(Translations);
        source.Rotations[..count].CopyTo(Rotations);
        source.Scales[..count].CopyTo(Scales);
    }

    /// <inheritdoc />
    public void Dispose() => _table.Dispose();

    private static Quat SlerpBone(Quat left, Quat right, float t)
    {
        float amount = Math.Clamp(t, 0f, 1f);
        float ax = left.X, ay = left.Y, az = left.Z, aw = left.W;
        float bx = right.X, by = right.Y, bz = right.Z, bw = right.W;
        float dot = (ax * bx) + (ay * by) + (az * bz) + (aw * bw);
        if (dot < 0f)
        {
            dot = -dot;
            bx = -bx;
            by = -by;
            bz = -bz;
            bw = -bw;
        }

        float scale0;
        float scale1;
        if (dot > SlerpThreshold)
        {
            scale0 = 1f - amount;
            scale1 = amount;
        }
        else
        {
            float theta = MathF.Acos(dot);
            float sinTheta = MathF.Sin(theta);
            scale0 = MathF.Sin((1f - amount) * theta) / sinTheta;
            scale1 = MathF.Sin(amount * theta) / sinTheta;
        }

        float x = (scale0 * ax) + (scale1 * bx);
        float y = (scale0 * ay) + (scale1 * by);
        float z = (scale0 * az) + (scale1 * bz);
        float w = (scale0 * aw) + (scale1 * bw);
        float lengthSquared = (x * x) + (y * y) + (z * z) + (w * w);
        if (lengthSquared <= SlerpEpsilon)
            return s_identityRotation;

        float inverse = 1f / MathF.Sqrt(lengthSquared);
        return new Quat(x * inverse, y * inverse, z * inverse, w * inverse);
    }
}
