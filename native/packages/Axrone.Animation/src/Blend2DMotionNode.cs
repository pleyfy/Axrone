namespace Axrone.Animation;

/// <summary>Two-parameter inverse-distance blend over positioned children.</summary>
public sealed class Blend2DMotionNode : MotionNode
{
    private readonly Vec2[] _positions;
    private readonly MotionNode[] _children;
    private readonly int[] _triangles;
    private AnimationFrame[]? _frameScratch;
    private float[]? _weightScratch;
    private ParameterHandle _parameterXHandle;
    private ParameterHandle _parameterYHandle;
    private bool _parametersBound;

    /// <summary>X driving parameter.</summary>
    public string ParameterX { get; }

    /// <summary>Y driving parameter.</summary>
    public string ParameterY { get; }

    /// <summary>Child positions in blend space.</summary>
    public ReadOnlySpan<Vec2> Positions => _positions;

    /// <summary>Children aligned with positions.</summary>
    public ReadOnlySpan<MotionNode> Children => _children;

    /// <summary>Weighting strategy.</summary>
    public Blend2DMode Mode { get; }

    /// <summary>Creates a blend.</summary>
    public Blend2DMotionNode(
        string parameterX,
        string parameterY,
        (Vec2 Position, MotionNode Child)[] entries,
        Blend2DMode mode = Blend2DMode.InverseDistance) : base(MotionKind.Blend2D)
    {
        ArgumentNullException.ThrowIfNull(parameterX);
        ArgumentNullException.ThrowIfNull(parameterY);
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Length == 0)
        {
            AnimationThrowHelper.ThrowCompilation(AnimationErrorCode.CompilationEmptyChildren, "Blend2D requires at least one child.");
        }

        if ((uint)mode > (uint)Blend2DMode.Freeform)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, $"Unknown Blend2D mode '{mode}'.");
        }

        ParameterX = parameterX;
        ParameterY = parameterY;
        Mode = mode;
        _positions = new Vec2[entries.Length];
        _children = new MotionNode[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            _positions[i] = entries[i].Position;
            _children[i] = entries[i].Child;
        }

        _triangles = mode == Blend2DMode.Freeform
            ? DelaunayTriangulation.Build(_positions)
            : [];
        _durationCacheable = ChildrenHaveStableDuration(_children);
    }

    /// <inheritdoc/>
    public override bool IsDurationStable => _durationCacheable;

    /// <inheritdoc/>
    public override void Bind(in MotionBindingContext context)
    {
        using EvaluationGuard guard = EnterEvaluation();
        _durationVersion = -1;
        _cachedStore = null;
        if (context.Parameters is not null)
        {
            _parameterXHandle = context.Parameters.ResolveHandle(ParameterX);
            _parameterYHandle = context.Parameters.ResolveHandle(ParameterY);
            _parametersBound = true;
        }

        MotionNode[] children = _children;
        for (int i = 0; i < children.Length; i++)
        {
            children[i].Bind(in context);
        }
    }

    /// <inheritdoc/>
    public override float GetDuration()
    {
        using EvaluationGuard guard = EnterEvaluation();
        return GetDurationCore();
    }

    private float GetDurationCore()
    {
        if (_children.Length == 0)
        {
            return 0.0f;
        }

        float sum = 0.0f;
        for (int i = 0; i < _children.Length; i++)
        {
            sum += MotionDispatcher.GetDuration(_children[i]);
        }

        return sum / _children.Length;
    }

    private int _durationVersion = -1;
    private float _cachedDuration;
    private ParameterStore? _cachedStore;
    private readonly bool _durationCacheable;

    /// <summary>Duration of the active children, weighted like their poses.</summary>
    public float GetDuration(ParameterStore parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        if (_durationCacheable && ReferenceEquals(_cachedStore, parameters) && _durationVersion == parameters.Version)
        {
            return _cachedDuration;
        }

        int childCount = _children.Length;
        float result = 0.0f;
        if (childCount > 0)
        {
            // Cached per node like Evaluate's scratch: childCount is frozen at construction, so the
            // buffer never needs a resize and the stack path below keeps small fan-outs as they were.
            float[]? weightArray = childCount > AnimationConstants.MaxStackScratchFrames
                ? _weightScratch ??= new float[childCount]
                : null;
            Span<float> weights = weightArray is not null
                ? weightArray.AsSpan(0, childCount)
                : stackalloc float[childCount];

            int exact = ComputeWeights(ReadInput(parameters), weights);
            if (exact >= 0)
            {
                result = MotionDispatcher.GetDuration(_children[exact], parameters);
            }
            else
            {
                float total = 0.0f;
                float sum = 0.0f;
                for (int i = 0; i < childCount; i++)
                {
                    float weight = weights[i];
                    if (!float.IsFinite(weight) || weight <= 0.0f)
                    {
                        continue;
                    }

                    total += weight;
                    sum += weight * MotionDispatcher.GetDuration(_children[i], parameters);
                }

                result = total > AnimationConstants.BlendEpsilon ? sum / total : GetDurationCore();
            }
        }

        if (_durationCacheable)
        {
            _cachedDuration = result;
            _durationVersion = parameters.Version;
            _cachedStore = parameters;
        }

        return result;
    }

    /// <summary>Root delta of the active children, weighted like their poses.</summary>
    public void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, ParameterStore parameters, out Vec3 deltaPos, out Quat deltaRot)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        int childCount = _children.Length;
        if (childCount == 0)
        {
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
            return;
        }

        float[]? deltaWeightArray = childCount > AnimationConstants.MaxStackScratchFrames
            ? _weightScratch ??= new float[childCount]
            : null;
        Span<float> weights = deltaWeightArray is not null
            ? deltaWeightArray.AsSpan(0, childCount)
            : stackalloc float[childCount];

        int exact = ComputeWeights(ReadInput(parameters), weights);
        if (exact >= 0)
        {
            MotionDispatcher.ComputeRootDelta(_children[exact], prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
            return;
        }

        MotionDispatcher.CombineWeightedRootDeltas(_children, weights, prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
    }

    private Vec2 ReadInput(ParameterStore parameters) => _parametersBound
        ? new Vec2(parameters.GetFloat(in _parameterXHandle), parameters.GetFloat(in _parameterYHandle))
        : new Vec2(parameters.GetFloat(ParameterX), parameters.GetFloat(ParameterY));

    /// <summary>
    /// Fills blend weights. Returns an exact-hit child index, or -1 when the
    /// weights span multiple children.
    /// </summary>
    private int ComputeWeights(Vec2 input, Span<float> weights)
    {
        if (Mode == Blend2DMode.Freeform &&
            _triangles.Length > 0 &&
            TryComputeFreeformWeights(input, weights))
        {
            return -1;
        }

        return ComputeInverseDistanceWeights(input, weights);
    }

    private int ComputeInverseDistanceWeights(Vec2 input, Span<float> weights)
    {
        for (int i = 0; i < _positions.Length; i++)
        {
            float distanceSq = Vec2.DistanceSquared(input, _positions[i]);
            if (distanceSq <= AnimationConstants.BlendDistanceEpsilonSq)
            {
                return i;
            }

            weights[i] = 1.0f / MathF.Sqrt(distanceSq);
        }

        return -1;
    }

    private bool TryComputeFreeformWeights(Vec2 input, Span<float> weights)
    {
        const float epsilon = 1e-5f;
        weights.Clear();

        for (int t = 0; t < _triangles.Length; t += 3)
        {
            int a = _triangles[t];
            int b = _triangles[t + 1];
            int c = _triangles[t + 2];
            Vec2 pa = _positions[a];
            Vec2 pb = _positions[b];
            Vec2 pc = _positions[c];
            float area = Vec2.Cross(pb - pa, pc - pa);
            if (MathF.Abs(area) <= epsilon)
            {
                continue;
            }

            float wa = Vec2.Cross(pb - input, pc - input) / area;
            float wb = Vec2.Cross(pc - input, pa - input) / area;
            float wc = 1.0f - wa - wb;
            if (wa < -epsilon || wb < -epsilon || wc < -epsilon)
            {
                continue;
            }

            wa = MathF.Max(0.0f, wa);
            wb = MathF.Max(0.0f, wb);
            wc = MathF.Max(0.0f, wc);
            float total = wa + wb + wc;
            if (total <= AnimationConstants.BlendEpsilon)
            {
                continue;
            }

            float inverse = 1.0f / total;
            weights[a] = wa * inverse;
            weights[b] = wb * inverse;
            weights[c] = wc * inverse;
            return true;
        }

        return false;
    }

    /// <inheritdoc/>
    [SkipLocalsInit]
    public override void Evaluate(float normalizedTime, AnimationFrame outFrame, FrameArena arena, Rig rig, ParameterStore parameters, int depth)
    {
        using EvaluationGuard guard = EnterEvaluation();
        ArgumentNullException.ThrowIfNull(outFrame);
        ArgumentNullException.ThrowIfNull(arena);
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(parameters);
        if (depth >= AnimationConstants.MaxBlendDepth)
        {
            AnimationThrowHelper.ThrowEvaluation(AnimationErrorCode.EvaluationDepthOverflow, "Maximum blend recursion depth exceeded.");
        }

        Vec2 input = ReadInput(parameters);
        int childCount = _children.Length;
        // Holder must be a managed array (stackalloc forbids reference types);
        // weights are unmanaged and honor the stack budget. Both buffers are
        // cached per node so steady-state evaluation never touches the pool.
        AnimationFrame[] holder = _frameScratch ??= new AnimationFrame[childCount];
        float[]? weightArray = childCount > AnimationConstants.MaxStackScratchFrames
            ? _weightScratch ??= new float[childCount]
            : null;
        Span<float> weights = weightArray is not null
            ? weightArray.AsSpan(0, childCount)
            : stackalloc float[childCount];
        int exact = ComputeWeights(input, weights);
        if (exact >= 0)
        {
            MotionDispatcher.Evaluate(_children[exact], normalizedTime, outFrame, arena, rig, parameters, depth + 1);
            return;
        }

        // Only children carrying weight are evaluated. Freeform mode gives
        // every child outside the containing triangle a zero weight; sampling
        // it would burn arena frames and blend work for nothing.
        int written = 0;
        try
        {
            for (int i = 0; i < childCount; i++)
            {
                float weight = weights[i];
                if (!(weight > 0.0f))
                {
                    continue;
                }

                AnimationFrame frame = arena.Alloc();
                written++;
                MotionDispatcher.Evaluate(_children[i], normalizedTime, frame, arena, rig, parameters, depth + 1);
                holder[written - 1] = frame;
                weights[written - 1] = weight; // written - 1 <= i, so compaction is safe in place
            }

            BlendingKernels.BlendWeightedFrames(outFrame, holder.AsSpan(0, written), weights[..written], rig);
        }
        finally
        {
            for (int i = 0; i < written; i++)
            {
                arena.Free();
            }
        }
    }

    /// <inheritdoc/>
    public override void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot)
    {
        using EvaluationGuard guard = EnterEvaluation();
        if (_children.Length == 0)
        {
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
            return;
        }

        MotionDispatcher.ComputeRootDelta(_children[0], prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
    }

    /// <inheritdoc/>
    public override void CollectEvents<TSink>(float prevNormTime, float curNormTime, float layerWeight, ref TSink sink)
    {
        using EvaluationGuard guard = EnterEvaluation();
        CollectEventsCore(prevNormTime, curNormTime, layerWeight, ref sink);
    }

    private void CollectEventsCore<TSink>(float prevNormTime, float curNormTime, float layerWeight, ref TSink sink)
        where TSink : struct, IClipEventSink
    {
        if (layerWeight <= 0.0f)
        {
            return;
        }

        for (int i = 0; i < _children.Length; i++)
        {
            MotionDispatcher.CollectEvents(_children[i], prevNormTime, curNormTime, layerWeight, ref sink);
        }
    }

    /// <inheritdoc/>
    public override void CollectEvents(float prevNormTime, float curNormTime, float layerWeight, ICollection<ClipEvent> outEvents)
    {
        ArgumentNullException.ThrowIfNull(outEvents);
        using EvaluationGuard guard = EnterEvaluation();
        var adapter = new CollectionEventSinkAdapter(outEvents);
        CollectEventsCore(prevNormTime, curNormTime, layerWeight, ref adapter);
    }
}
