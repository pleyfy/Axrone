namespace Axrone.Animation;

/// <summary>Single bone authoring input: name, parent, rest transform, optional bind matrix.</summary>
public sealed class BoneInfo
{
    /// <summary>Bone name, ordinal-compared.</summary>
    public required string Name { get; init; }

    /// <summary>Parent bone index, -1 for roots.</summary>
    public required int ParentIndex { get; init; }

    /// <summary>Rest translation.</summary>
    public Vec3 RestTranslation { get; init; } = Vec3.Zero;

    /// <summary>Rest rotation.</summary>
    public Quat RestRotation { get; init; } = Quat.Identity;

    /// <summary>Rest scale.</summary>
    public Vec3 RestScale { get; init; } = Vec3.One;

    /// <summary>Optional custom inverse bind matrix.</summary>
    public Mat4? InverseBindMatrix { get; init; }
}

/// <summary>
/// Validated skeleton: flat SoA rest pose, hierarchy topology, and parent-first
/// evaluation order. Immutable after construction; safe to share across threads.
/// Topology surfaces as spans, never arrays.
/// </summary>
public sealed class Rig
{
    private readonly string[] _boneNames;
    private readonly int[] _parents;
    private readonly int[] _evaluationOrder;
    private readonly int[] _rootIndices;
    private readonly int[] _childIndices;
    private readonly int[] _childOffsets;
    private readonly Dictionary<string, int> _nameToIndex;
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _spanLookup;

    internal readonly float[] RestPoseBuffer;
    internal readonly float[]? InverseBindMatrices;
    private readonly float[] _restWorldMatrices;

    /// <summary>Rig identity.</summary>
    public RigId Id { get; }

    /// <summary>Bone count.</summary>
    public int BoneCount { get; }

    /// <summary>Bone names by index.</summary>
    public ReadOnlySpan<string> BoneNames => _boneNames;

    /// <summary>Parent index per bone, -1 for roots.</summary>
    public ReadOnlySpan<int> Parents => _parents;

    /// <summary>Parent-first evaluation order.</summary>
    public ReadOnlySpan<int> EvaluationOrder => _evaluationOrder;

    /// <summary>Root bone indices.</summary>
    public ReadOnlySpan<int> RootIndices => _rootIndices;

    /// <summary>Packed rest pose: translations, rotations, scales.</summary>
    public ReadOnlySpan<float> RestPose => RestPoseBuffer;

    /// <summary>Packed inverse bind matrices, or empty when absent.</summary>
    public ReadOnlySpan<float> InverseBind => InverseBindMatrices;

    /// <summary>Precomputed rest-pose world matrices (16 floats per bone).</summary>
    public ReadOnlySpan<float> RestWorldMatrices => _restWorldMatrices;

    /// <summary>Children of a bone.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<int> GetChildren(BoneHandle bone)
    {
        if ((uint)bone.Index >= (uint)BoneCount)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, $"Bone index {bone.Index} out of range.");
        }

        int start = _childOffsets[bone.Index];
        return _childIndices.AsSpan(start, _childOffsets[bone.Index + 1] - start);
    }

    /// <summary>Validates and freezes a skeleton.</summary>
    public Rig(RigId id, params ReadOnlySpan<BoneInfo> bones)
    {
        Id = id;
        BoneCount = bones.Length;
        if (BoneCount <= 0)
        {
            AnimationThrowHelper.ThrowRigEmptyBones();
        }

        _boneNames = new string[BoneCount];
        _parents = new int[BoneCount];
        RestPoseBuffer = new float[BoneCount * 10];
        _nameToIndex = new Dictionary<string, int>(BoneCount, StringComparer.Ordinal);
        _spanLookup = _nameToIndex.GetAlternateLookup<ReadOnlySpan<char>>();

        for (int i = 0; i < BoneCount; i++)
        {
            BoneInfo bone = bones[i];
            if (string.IsNullOrEmpty(bone.Name))
            {
                AnimationThrowHelper.ThrowRigEmptyBoneName(i);
            }

            if (!_nameToIndex.TryAdd(bone.Name, i))
            {
                AnimationThrowHelper.ThrowRigDuplicateBoneName(bone.Name);
            }

            _boneNames[i] = bone.Name;
            _parents[i] = bone.ParentIndex;

            if (bone.ParentIndex >= BoneCount || bone.ParentIndex == i || bone.ParentIndex < -1)
            {
                AnimationThrowHelper.ThrowRigInvalidParent(i, bone.Name, bone.ParentIndex);
            }

            WriteRestPose(i, bone);
        }

        // CSR child topology: offsets + one flat index array, so traversal walks
        // one contiguous buffer instead of chasing a pointer per bone.
        _childOffsets = new int[BoneCount + 1];
        var roots = new List<int>();
        for (int i = 0; i < BoneCount; i++)
        {
            if (_parents[i] == -1)
            {
                roots.Add(i);
            }
            else
            {
                _childOffsets[_parents[i] + 1]++;
            }
        }

        for (int i = 0; i < BoneCount; i++)
        {
            _childOffsets[i + 1] += _childOffsets[i];
        }

        _childIndices = new int[_childOffsets[BoneCount]];
        int[] cursor = ArrayPool<int>.Shared.Rent(BoneCount);
        try
        {
            _childOffsets.AsSpan(0, BoneCount).CopyTo(cursor);
            for (int i = 0; i < BoneCount; i++)
            {
                int parent = _parents[i];
                if (parent != -1)
                {
                    _childIndices[cursor[parent]++] = i;
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(cursor);
        }

        _rootIndices = roots.ToArray();
        _evaluationOrder = BuildEvaluationOrder(_parents, _childOffsets, _childIndices, _rootIndices, _boneNames);
        InverseBindMatrices = BuildInverseBindMatrices(bones);
        _restWorldMatrices = BuildRestWorldMatrices();
    }

    /// <summary>Bone handle by ordinal name, invalid when absent.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BoneHandle FindBoneIndex(string name) =>
        _nameToIndex.TryGetValue(name, out int index) ? new BoneHandle(index) : BoneHandle.Invalid;

    /// <summary>Bone handle by span, invalid when absent — no string allocation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BoneHandle FindBoneIndex(ReadOnlySpan<char> name) =>
        name.IsEmpty
            ? BoneHandle.Invalid
            : _spanLookup.TryGetValue(name, out int index) ? new BoneHandle(index) : BoneHandle.Invalid;

    /// <summary>
    /// Copies the precomputed rest-pose world matrix palette (16 floats per bone).
    /// Composition runs once at construction; per-call cost is a single memcpy.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CreateRestMatrixPalette(Span<float> outPalette)
    {
        if (outPalette.Length < BoneCount * 16)
        {
            AnimationThrowHelper.ThrowPaletteTooSmall(outPalette.Length, BoneCount * 16);
        }

        _restWorldMatrices.AsSpan(0, BoneCount * 16).CopyTo(outPalette);
    }

    /// <summary>
    /// Runs a zero-allocation palette visitor over the rest world matrices.
    /// Constrained static dispatch: no boxing, no interface call, context may
    /// be a ref struct (stack-only accumulators welcome).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AcceptPalette<TVisitor, TContext>(ref TContext context)
        where TVisitor : struct, IRigPaletteVisitor<TContext>
        where TContext : allows ref struct
    {
        TVisitor visitor = default;
        ReadOnlySpan<Mat4> matrices = MemoryMarshal.Cast<float, Mat4>(_restWorldMatrices.AsSpan(0, BoneCount * 16));
        visitor.Visit(ref context, matrices);
    }

    /// <summary>
    /// Evaluates a live local-pose buffer into a world matrix palette: hierarchy
    /// compose in evaluation order, direct element composition per bone (no matrix
    /// temporaries). The render-ready counterpart to frame-based sampling.
    /// </summary>
    [SkipLocalsInit]
    public void EvaluatePose(ReadOnlySpan<LocalTransform> localTransforms, Span<Mat4> outWorldPalette)
    {
        if (localTransforms.Length < BoneCount)
        {
            AnimationThrowHelper.ThrowPaletteTooSmall(localTransforms.Length, BoneCount);
        }

        if (outWorldPalette.Length < BoneCount)
        {
            AnimationThrowHelper.ThrowPaletteTooSmall(outWorldPalette.Length, BoneCount);
        }

        int scratchBones = BoneCount;
        using ScratchWorldBuffers buffers = ScratchWorldBuffers.UseStack(scratchBones)
            ? ScratchWorldBuffers.FromStack(stackalloc Vec3[scratchBones], stackalloc Quat[scratchBones], stackalloc Vec3[scratchBones])
            : ScratchWorldBuffers.RentPooled(scratchBones);
        Span<Vec3> worldT = buffers.Translations;
        Span<Quat> worldR = buffers.Rotations;
        Span<Vec3> worldS = buffers.Scales;

        Span<float> matrixLane = stackalloc float[16];
        for (int i = 0; i < _evaluationOrder.Length; i++)
        {
            int b = _evaluationOrder[i];
            int p = _parents[b];
            ref readonly LocalTransform local = ref localTransforms[b];

            if (p == -1)
            {
                worldT[b] = local.Translation;
                worldR[b] = local.Rotation;
                worldS[b] = local.Scale;
            }
            else
            {
                FastMath.ConcatenateLocal(worldT[p], worldR[p], worldS[p], local.Translation, local.Rotation, local.Scale, out worldT[b], out worldR[b], out worldS[b]);
            }

            FastMath.ComposeTransformMatrix(worldT[b], worldR[b], worldS[b], matrixLane);
            outWorldPalette[b] = new Mat4(
                matrixLane[0], matrixLane[1], matrixLane[2], matrixLane[3],
                matrixLane[4], matrixLane[5], matrixLane[6], matrixLane[7],
                matrixLane[8], matrixLane[9], matrixLane[10], matrixLane[11],
                matrixLane[12], matrixLane[13], matrixLane[14], matrixLane[15]);
        }
    }

    /// <summary>
    /// Composes rest-pose world matrices once (construction): same formulas as the
    /// per-frame forward kinematics, so results match live evaluation bit-for-bit.
    /// </summary>
    [SkipLocalsInit]
    private float[] BuildRestWorldMatrices()
    {
        var palette = new float[BoneCount * 16];
        int scratchBones = BoneCount;
        using ScratchWorldBuffers buffers = ScratchWorldBuffers.UseStack(scratchBones)
            ? ScratchWorldBuffers.FromStack(stackalloc Vec3[scratchBones], stackalloc Quat[scratchBones], stackalloc Vec3[scratchBones])
            : ScratchWorldBuffers.RentPooled(scratchBones);
        Span<Vec3> worldT = buffers.Translations;
        Span<Quat> worldR = buffers.Rotations;
        Span<Vec3> worldS = buffers.Scales;

        ReadOnlySpan<float> buf = RestPoseBuffer;
        int rBase = BoneCount * 3;
        int sBase = BoneCount * 7;

        for (int i = 0; i < _evaluationOrder.Length; i++)
        {
            int b = _evaluationOrder[i];
            int p = _parents[b];
            int tOff = b * 3;
            int rOff = rBase + (b * 4);
            int sOff = sBase + (b * 3);

            Vec3 locT = new(buf[tOff], buf[tOff + 1], buf[tOff + 2]);
            Quat locR = new(buf[rOff], buf[rOff + 1], buf[rOff + 2], buf[rOff + 3]);
            Vec3 locS = new(buf[sOff], buf[sOff + 1], buf[sOff + 2]);

            if (p == -1)
            {
                worldT[b] = locT;
                worldR[b] = locR;
                worldS[b] = locS;
            }
            else
            {
                FastMath.ConcatenateLocal(worldT[p], worldR[p], worldS[p], locT, locR, locS, out worldT[b], out worldR[b], out worldS[b]);
            }

            FastMath.ComposeTransformMatrix(worldT[b], worldR[b], worldS[b], palette.AsSpan(b * 16, 16));
        }

        return palette;
    }

    private static float[]? BuildInverseBindMatrices(ReadOnlySpan<BoneInfo> bones)
    {
        bool custom = false;
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i].InverseBindMatrix.HasValue)
            {
                custom = true;
                break;
            }
        }

        if (!custom)
        {
            return null;
        }

        var matrices = new float[bones.Length * 16];
        for (int i = 0; i < bones.Length; i++)
        {
            Mat4 m = bones[i].InverseBindMatrix ?? Mat4.Identity;
            int off = i * 16;
            matrices[off] = m.M11; matrices[off + 1] = m.M21; matrices[off + 2] = m.M31; matrices[off + 3] = m.M41;
            matrices[off + 4] = m.M12; matrices[off + 5] = m.M22; matrices[off + 6] = m.M32; matrices[off + 7] = m.M42;
            matrices[off + 8] = m.M13; matrices[off + 9] = m.M23; matrices[off + 10] = m.M33; matrices[off + 11] = m.M43;
            matrices[off + 12] = m.M14; matrices[off + 13] = m.M24; matrices[off + 14] = m.M34; matrices[off + 15] = m.M44;
        }

        return matrices;
    }

    /// <summary>
    /// Parent-first order via iterative DFS with explicit stacks: no recursion depth
    /// risk, no closure allocations. Detects cycles and orphaned subtrees.
    /// </summary>
    private static int[] BuildEvaluationOrder(int[] parents, int[] childOffsets, int[] childIndices, int[] roots, string[] boneNames)
    {
        int boneCount = parents.Length;
        var order = new int[boneCount];
        int written = 0;
        var state = new byte[boneCount];
        var stack = new int[boneCount];
        var childCursor = new int[boneCount];

        for (int r = 0; r < roots.Length; r++)
        {
            int root = roots[r];
            if (state[root] != 0)
            {
                continue;
            }

            int depth = 0;
            stack[depth] = root;
            state[root] = 1;

            while (depth >= 0)
            {
                int current = stack[depth];
                int next = childOffsets[current] + childCursor[current];
                if (next < childOffsets[current + 1])
                {
                    int child = childIndices[next];
                    childCursor[current]++;
                    if (state[child] == 1)
                    {
                        AnimationThrowHelper.ThrowRigCycleDetected(boneNames[child]);
                    }

                    if (state[child] == 0)
                    {
                        state[child] = 1;
                        stack[++depth] = child;
                    }
                }
                else
                {
                    state[current] = 2;
                    order[written++] = current;
                    depth--;
                }
            }
        }

        for (int i = 0; i < boneCount; i++)
        {
            if (state[i] == 0)
            {
                AnimationThrowHelper.ThrowRigUnconnectedBone(boneNames[i]);
            }
        }

        Array.Reverse(order);
        return order;
    }

    private void WriteRestPose(int index, BoneInfo bone)
    {
        int tOffset = index * 3;
        RestPoseBuffer[tOffset] = bone.RestTranslation.X;
        RestPoseBuffer[tOffset + 1] = bone.RestTranslation.Y;
        RestPoseBuffer[tOffset + 2] = bone.RestTranslation.Z;

        int rOffset = (BoneCount * 3) + (index * 4);
        Quat rotation = bone.RestRotation;
        if (rotation.X == 0.0f && rotation.Y == 0.0f && rotation.Z == 0.0f && rotation.W == 0.0f)
        {
            rotation = Quat.Identity;
        }

        RestPoseBuffer[rOffset] = rotation.X;
        RestPoseBuffer[rOffset + 1] = rotation.Y;
        RestPoseBuffer[rOffset + 2] = rotation.Z;
        RestPoseBuffer[rOffset + 3] = rotation.W;

        int sOffset = (BoneCount * 7) + (index * 3);
        RestPoseBuffer[sOffset] = bone.RestScale.X == 0.0f ? 1.0f : bone.RestScale.X;
        RestPoseBuffer[sOffset + 1] = bone.RestScale.Y == 0.0f ? 1.0f : bone.RestScale.Y;
        RestPoseBuffer[sOffset + 2] = bone.RestScale.Z == 0.0f ? 1.0f : bone.RestScale.Z;
    }
}
