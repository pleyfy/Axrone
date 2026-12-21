namespace Axrone.Animation;

/// <summary>Per-child parameter-weighted blend with single-active fast path.</summary>
public sealed class DirectMotionNode : MotionNode
{
    private readonly string[] _parameterNames;
    private readonly MotionNode[] _children;
    private AnimationFrame[]? _frameScratch;
    private float[]? _weightScratch;
    private ParameterHandle[] _parameterHandles = Array.Empty<ParameterHandle>();
    private bool _parametersBound;

    /// <summary>Driving parameter per child.</summary>
    public ReadOnlySpan<string> ParameterNames => _parameterNames;

    /// <summary>Children aligned with parameters.</summary>
    public ReadOnlySpan<MotionNode> Children => _children;

    /// <summary>Creates a blend.</summary>
    public DirectMotionNode((string Parameter, MotionNode Child)[] entries) : base(MotionKind.Direct)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Length == 0)
        {
            AnimationThrowHelper.ThrowCompilation(AnimationErrorCode.CompilationEmptyChildren, "Direct blend requires at least one child.");
        }

        _parameterNames = new string[entries.Length];
        _children = new MotionNode[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            _parameterNames[i] = entries[i].Parameter;
            _children[i] = entries[i].Child;
        }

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
            ParameterHandle[] handles = new ParameterHandle[_parameterNames.Length];
            for (int i = 0; i < _parameterNames.Length; i++)
            {
                handles[i] = context.Parameters.ResolveHandle(_parameterNames[i]);
            }

            _parameterHandles = handles;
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
        float max = 0.0f;
        for (int i = 0; i < _children.Length; i++)
        {
            max = MathF.Max(max, MotionDispatcher.GetDuration(_children[i]));
        }

        return max;
    }

    private int _durationVersion = -1;
    private float _cachedDuration;
    private ParameterStore? _cachedStore;
    private readonly bool _durationCacheable;

    /// <summary>Duration of the active children, weighted by their parameters.</summary>
    public float GetDuration(ParameterStore parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        if (_durationCacheable && ReferenceEquals(_cachedStore, parameters) && _durationVersion == parameters.Version)
        {
            return _cachedDuration;
        }

        int childCount = _children.Length;
        float[]? durationWeightArray = childCount > AnimationConstants.MaxStackScratchFrames
            ? _weightScratch ??= new float[childCount]
            : null;
        Span<float> weights = durationWeightArray is not null
            ? durationWeightArray.AsSpan(0, childCount)
            : stackalloc float[childCount];
        ReadWeights(parameters, weights);

        float total = 0.0f;
        float sum = 0.0f;
        for (int i = 0; i < childCount; i++)
        {
            float weight = weights[i];
            if (weight <= 0.0f)
            {
                continue;
            }

            total += weight;
            sum += weight * MotionDispatcher.GetDuration(_children[i], parameters);
        }

        float result = total > AnimationConstants.BlendEpsilon ? sum / total : GetDurationCore();
        if (_durationCacheable)
        {
            _cachedDuration = result;
            _durationVersion = parameters.Version;
            _cachedStore = parameters;
        }

        return result;
    }

    /// <summary>Root delta of the active children, weighted by their parameters.</summary>
    public void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, ParameterStore parameters, out Vec3 deltaPos, out Quat deltaRot)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        int childCount = _children.Length;
        float[]? rootDeltaWeightArray = childCount > AnimationConstants.MaxStackScratchFrames
            ? _weightScratch ??= new float[childCount]
            : null;
        Span<float> weights = rootDeltaWeightArray is not null
            ? rootDeltaWeightArray.AsSpan(0, childCount)
            : stackalloc float[childCount];
        ReadWeights(parameters, weights);
        MotionDispatcher.CombineWeightedRootDeltas(_children, weights, prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
    }

    private void ReadWeights(ParameterStore parameters, Span<float> weights)
    {
        ParameterHandle[] handles = _parameterHandles;
        bool bound = _parametersBound && handles.Length == _children.Length;
        for (int i = 0; i < _children.Length; i++)
        {
            float raw = bound ? parameters.GetFloat(in handles[i]) : parameters.GetFloat(_parameterNames[i]);
            weights[i] = float.IsFinite(raw) && raw > 0.0f ? raw : 0.0f;
        }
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

        int childCount = _children.Length;
        AnimationFrame[] holder = _frameScratch ??= new AnimationFrame[childCount];
        float[]? weightArray = childCount > AnimationConstants.MaxStackScratchFrames
            ? _weightScratch ??= new float[childCount]
            : null;
        Span<float> weights = weightArray is not null
            ? weightArray.AsSpan(0, childCount)
            : stackalloc float[childCount];

        int activeCount = 0;
        int singleIndex = -1;

        ParameterHandle[] handles = _parameterHandles;
        bool bound = _parametersBound && handles.Length == childCount;
        for (int i = 0; i < childCount; i++)
        {
            float raw = bound ? parameters.GetFloat(in handles[i]) : parameters.GetFloat(_parameterNames[i]);
            float w = float.IsFinite(raw) && raw > 0.0f ? raw : 0.0f;
            weights[i] = w;
            if (w > 0.0f)
            {
                activeCount++;
                singleIndex = i;
            }
        }

        if (activeCount == 0)
        {
            outFrame.ResetToRest(rig);
            return;
        }

        if (activeCount == 1)
        {
            MotionDispatcher.Evaluate(_children[singleIndex], normalizedTime, outFrame, arena, rig, parameters, depth + 1);
            return;
        }

        // Only active children are evaluated and blended; zero-weight children
        // would otherwise burn arena frames and sampling work for nothing.
        int written = 0;
        try
        {
            for (int i = 0; i < childCount; i++)
            {
                float w = weights[i];
                if (w <= 0.0f)
                {
                    continue;
                }

                AnimationFrame frame = arena.Alloc();
                written++;
                MotionDispatcher.Evaluate(_children[i], normalizedTime, frame, arena, rig, parameters, depth + 1);
                holder[written - 1] = frame;
                weights[written - 1] = w; // written - 1 <= i, so compaction is safe in place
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
