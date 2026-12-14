namespace Axrone.Animation;

/// <summary>One-parameter blend over sorted threshold children.</summary>
public sealed class Blend1DMotionNode : MotionNode
{
    private readonly float[] _thresholds;
    private readonly MotionNode[] _children;
    private ParameterHandle _parameterHandle;
    private bool _parameterBound;

    /// <summary>Driving parameter name.</summary>
    public string ParameterName { get; }

    /// <summary>Sorted thresholds.</summary>
    public ReadOnlySpan<float> Thresholds => _thresholds;

    /// <summary>Children aligned with thresholds.</summary>
    public ReadOnlySpan<MotionNode> Children => _children;

    /// <summary>Creates a blend; entries sort by threshold.</summary>
    public Blend1DMotionNode(string parameterName, (float Threshold, MotionNode Child)[] entries) : base(MotionKind.Blend1D)
    {
        ArgumentNullException.ThrowIfNull(parameterName);
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Length == 0)
        {
            AnimationThrowHelper.ThrowCompilation(AnimationErrorCode.CompilationEmptyChildren, "Blend1D requires at least one child.");
        }

        Array.Sort(entries, static (a, b) => a.Threshold.CompareTo(b.Threshold));
        ParameterName = parameterName;
        _thresholds = new float[entries.Length];
        _children = new MotionNode[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            _thresholds[i] = entries[i].Threshold;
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
            _parameterHandle = context.Parameters.ResolveHandle(ParameterName);
            _parameterBound = true;
        }

        MotionNode[] children = _children;
        for (int i = 0; i < children.Length; i++)
        {
            children[i].Bind(in context);
        }
    }

    /// <summary>Finds the bracketing segment: linear scan for few children, binary beyond.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Blend1DSegment FindSegment(float paramValue)
    {
        int length = _thresholds.Length;
        if (length == 1 || paramValue <= _thresholds[0])
        {
            return new Blend1DSegment(0, 0, 1.0f);
        }

        if (paramValue >= _thresholds[length - 1])
        {
            return new Blend1DSegment(length - 1, length - 1, 1.0f);
        }

        int index0 = 0;
        if (length <= AnimationConstants.Blend1DLinearScanLimit)
        {
            for (int i = 0; i < length - 1; i++)
            {
                if (paramValue <= _thresholds[i + 1])
                {
                    index0 = i;
                    break;
                }
            }
        }
        else
        {
            int probe = Array.BinarySearch(_thresholds, paramValue);
            index0 = probe >= 0 ? probe : ~probe - 1;
        }

        int index1 = index0 + 1;
        float span = _thresholds[index1] - _thresholds[index0];
        float weight = span > AnimationConstants.SoaEpsilon ? (paramValue - _thresholds[index0]) / span : 0.0f;
        return new Blend1DSegment(index0, index1, FastMath.Clamp01(weight));
    }

    /// <inheritdoc/>
    public override float GetDuration()
    {
        using EvaluationGuard guard = EnterEvaluation();
        if (Children.Length == 0)
        {
            return 0.0f;
        }

        float sum = 0.0f;
        for (int i = 0; i < Children.Length; i++)
        {
            sum += MotionDispatcher.GetDuration(Children[i]);
        }

        return sum / Children.Length;
    }

    private int _durationVersion = -1;
    private float _cachedDuration;
    private ParameterStore? _cachedStore;
    private readonly bool _durationCacheable;

    /// <summary>Duration of the active segment, interpolated by blend weight.</summary>
    public float GetDuration(ParameterStore parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        if (_durationCacheable && ReferenceEquals(_cachedStore, parameters) && _durationVersion == parameters.Version)
        {
            return _cachedDuration;
        }

        Blend1DSegment segment = FindSegment(ReadParameter(parameters));
        float result;
        if (segment.Index0 == segment.Index1 || segment.Weight <= 0.0f)
        {
            result = MotionDispatcher.GetDuration(Children[segment.Index0], parameters);
        }
        else
        {
            float from = MotionDispatcher.GetDuration(Children[segment.Index0], parameters);
            float to = MotionDispatcher.GetDuration(Children[segment.Index1], parameters);
            result = from + ((to - from) * segment.Weight);
        }

        if (_durationCacheable)
        {
            _cachedDuration = result;
            _durationVersion = parameters.Version;
            _cachedStore = parameters;
        }

        return result;
    }

    /// <summary>Root delta of the active segment, interpolated by blend weight.</summary>
    public void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, ParameterStore parameters, out Vec3 deltaPos, out Quat deltaRot)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        Blend1DSegment segment = FindSegment(ReadParameter(parameters));
        if (segment.Index0 == segment.Index1 || segment.Weight <= 0.0f)
        {
            MotionDispatcher.ComputeRootDelta(Children[segment.Index0], prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
            return;
        }

        if (segment.Weight >= 1.0f)
        {
            MotionDispatcher.ComputeRootDelta(Children[segment.Index1], prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
            return;
        }

        MotionDispatcher.ComputeRootDelta(Children[segment.Index0], prevNormTime, curNormTime, rig, out Vec3 fromPos, out Quat fromRot);
        MotionDispatcher.ComputeRootDelta(Children[segment.Index1], prevNormTime, curNormTime, rig, out Vec3 toPos, out Quat toRot);
        deltaPos = Vec3.Lerp(fromPos, toPos, segment.Weight);
        deltaRot = FastMath.Slerp(fromRot, toRot, segment.Weight);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float ReadParameter(ParameterStore parameters) =>
        _parameterBound ? parameters.GetFloat(in _parameterHandle) : parameters.GetFloat(ParameterName);

    /// <inheritdoc/>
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

        float paramValue = _parameterBound
            ? parameters.GetFloat(in _parameterHandle)
            : parameters.GetFloat(ParameterName);
        Blend1DSegment segment = FindSegment(paramValue);

        if (segment.Index0 == segment.Index1 || segment.Weight <= 0.0f)
        {
            MotionDispatcher.Evaluate(Children[segment.Index0], normalizedTime, outFrame, arena, rig, parameters, depth + 1);
            return;
        }

        if (segment.Weight >= 1.0f)
        {
            MotionDispatcher.Evaluate(Children[segment.Index1], normalizedTime, outFrame, arena, rig, parameters, depth + 1);
            return;
        }

        AnimationFrame frame0 = arena.Alloc();
        AnimationFrame frame1 = arena.Alloc();

        try
        {
            MotionDispatcher.Evaluate(Children[segment.Index0], normalizedTime, frame0, arena, rig, parameters, depth + 1);
            MotionDispatcher.Evaluate(Children[segment.Index1], normalizedTime, frame1, arena, rig, parameters, depth + 1);

            BlendingKernels.BlendFrame(outFrame, frame0, frame1, segment.Weight);
        }
        finally
        {
            arena.Free();
            arena.Free();
        }
    }

    /// <inheritdoc/>
    public override void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot)
    {
        using EvaluationGuard guard = EnterEvaluation();
        if (Children.Length == 0)
        {
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
            return;
        }

        MotionDispatcher.ComputeRootDelta(Children[0], prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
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

        for (int i = 0; i < Children.Length; i++)
        {
            MotionDispatcher.CollectEvents(Children[i], prevNormTime, curNormTime, layerWeight, ref sink);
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
