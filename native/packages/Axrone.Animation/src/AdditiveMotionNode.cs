namespace Axrone.Animation;

/// <summary>Rest-relative additive layer over a base motion, weighted by a parameter.</summary>
public sealed class AdditiveMotionNode : MotionNode
{
    /// <summary>Base motion.</summary>
    public MotionNode BaseChild { get; }

    /// <summary>Additive motion.</summary>
    public MotionNode AdditiveChild { get; }

    /// <summary>Weight parameter name.</summary>
    public string WeightParameter { get; }

    private ParameterHandle _weightHandle;
    private bool _weightBound;

    /// <summary>Creates an additive node.</summary>
    public AdditiveMotionNode(MotionNode baseChild, MotionNode additiveChild, string weightParameter) : base(MotionKind.Additive)
    {
        ArgumentNullException.ThrowIfNull(baseChild);
        ArgumentNullException.ThrowIfNull(additiveChild);
        ArgumentNullException.ThrowIfNull(weightParameter);
        BaseChild = baseChild;
        AdditiveChild = additiveChild;
        WeightParameter = weightParameter;
    }

    /// <inheritdoc/>
    public override void Bind(in MotionBindingContext context)
    {
        using EvaluationGuard guard = EnterEvaluation();
        if (context.Parameters is not null)
        {
            _weightHandle = context.Parameters.ResolveHandle(WeightParameter);
            _weightBound = true;
        }

        BaseChild.Bind(in context);
        AdditiveChild.Bind(in context);
    }

    /// <inheritdoc/>
    public override float GetDuration()
    {
        using EvaluationGuard guard = EnterEvaluation();
        return MotionDispatcher.GetDuration(BaseChild);
    }

    /// <inheritdoc/>
    public override bool IsDurationStable => BaseChild.IsDurationStable;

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

        float weight = FastMath.Clamp01(_weightBound
            ? parameters.GetFloat(in _weightHandle)
            : parameters.GetFloat(WeightParameter));
        if (weight <= 0.0f)
        {
            MotionDispatcher.Evaluate(BaseChild, normalizedTime, outFrame, arena, rig, parameters, depth + 1);
            return;
        }

        AnimationFrame baseFrame = arena.Alloc();
        AnimationFrame additiveFrame = arena.Alloc();

        try
        {
            MotionDispatcher.Evaluate(BaseChild, normalizedTime, baseFrame, arena, rig, parameters, depth + 1);
            MotionDispatcher.Evaluate(AdditiveChild, normalizedTime, additiveFrame, arena, rig, parameters, depth + 1);

            BlendingKernels.ApplyAdditiveFrame(outFrame, baseFrame, additiveFrame, rig, weight);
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
        MotionDispatcher.ComputeRootDelta(BaseChild, prevNormTime, curNormTime, rig, out deltaPos, out deltaRot);
    }

    /// <summary>Root delta of the base child for the current blend parameters.</summary>
    public void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, ParameterStore parameters, out Vec3 deltaPos, out Quat deltaRot)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using EvaluationGuard guard = EnterEvaluation();
        MotionDispatcher.ComputeRootDelta(BaseChild, prevNormTime, curNormTime, rig, parameters, out deltaPos, out deltaRot);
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

        MotionDispatcher.CollectEvents(BaseChild, prevNormTime, curNormTime, layerWeight, ref sink);
        MotionDispatcher.CollectEvents(AdditiveChild, prevNormTime, curNormTime, layerWeight, ref sink);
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
