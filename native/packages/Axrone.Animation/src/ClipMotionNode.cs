namespace Axrone.Animation;

/// <summary>Leaf node: samples one clip with time scale and cycle offset honored.</summary>
public sealed class ClipMotionNode : MotionNode
{
    /// <summary>Sampled clip.</summary>
    public AnimationClip Clip { get; }

    /// <summary>Whether time wraps at the clip end.</summary>
    public bool IsLooping { get; init; } = true;

    private CurveHandle[] _curveHandles = [];
    private int _boundRevision = -1;
    private int _rootTranslationChannel = -1;
    private int _rootRotationChannel = -1;
    private MotionBindingContext _bindingContext;
    private bool _hasBindingContext;

    /// <summary>Creates a leaf.</summary>
    public ClipMotionNode(AnimationClip clip) : base(MotionKind.Clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        Clip = clip;
    }

    /// <inheritdoc/>
    public override void Bind(in MotionBindingContext context)
    {
        using EvaluationGuard guard = EnterEvaluation();
        Clip.Bind(in context);
        _bindingContext = context;
        _hasBindingContext = true;
        RebindCurves();
    }

    private void RebindCurves()
    {
        ReadOnlySpan<AnimationChannel> channels = Clip.Channels;
        if (_curveHandles.Length != channels.Length)
        {
            _curveHandles = new CurveHandle[channels.Length];
        }

        for (int i = 0; i < channels.Length; i++)
        {
            AnimationChannel channel = channels[i];
            _curveHandles[i] = channel.Target == ChannelTarget.Curve
                && channel.TargetCurveId.HasValue
                && _bindingContext.CurveLayout is not null
                && _bindingContext.CurveLayout.TryGetSlot(channel.TargetCurveId.Value, out CurveHandle handle)
                    ? handle
                    : CurveHandle.Invalid;
        }

        RefreshRootChannels();
        _boundRevision = Clip.ChannelRevision;
    }

    private void RefreshRootChannels()
    {
        _rootTranslationChannel = -1;
        _rootRotationChannel = -1;
        ReadOnlySpan<AnimationChannel> channels = Clip.Channels;
        for (int i = 0; i < channels.Length; i++)
        {
            AnimationChannel channel = channels[i];
            if (channel.BoneIndex != 0 || channel.IsEmpty)
            {
                continue;
            }

            if (channel.Target == ChannelTarget.Translation)
            {
                _rootTranslationChannel = i;
            }
            else if (channel.Target == ChannelTarget.Rotation)
            {
                _rootRotationChannel = i;
            }
        }
    }

    /// <inheritdoc/>
    public override float GetDuration()
    {
        using EvaluationGuard guard = EnterEvaluation();
        float speed = MathF.Abs(TimeScale);
        return speed > AnimationConstants.SoaEpsilon ? Clip.Duration / speed : Clip.Duration;
    }

    /// <inheritdoc/>
    public override void Evaluate(float normalizedTime, AnimationFrame outFrame, FrameArena arena, Rig rig, ParameterStore parameters, int depth)
    {
        using EvaluationGuard guard = EnterEvaluation();
        outFrame.ResetToRest(rig);
        float scaled = (normalizedTime * TimeScale) + CycleOffset;
        float time = IsLooping
            ? FastMath.WrapTime(scaled * Clip.Duration, Clip.Duration)
            : Math.Clamp(scaled * Clip.Duration, 0.0f, Clip.Duration);
        EnsureCurveHandles();
        Clip.Sample(time, outFrame, IsLooping, _curveHandles);
    }

    private void EnsureCurveHandles()
    {
        int revision = Clip.ChannelRevision;
        if (_boundRevision == revision)
        {
            return;
        }

        if (_hasBindingContext)
        {
            RebindCurves();
        }
        else
        {
            _curveHandles = [];
            RefreshRootChannels();
            _boundRevision = revision;
        }
    }

    /// <inheritdoc/>
    [SkipLocalsInit]
    public override void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot)
    {
        using EvaluationGuard guard = EnterEvaluation();
        EnsureCurveHandles();
        float duration = Clip.Duration;
        if (duration <= AnimationConstants.SoaEpsilon || Clip.Channels.Length == 0)
        {
            deltaPos = Vec3.Zero;
            deltaRot = Quat.Identity;
            return;
        }

        float t0 = MapTime(prevNormTime, duration);
        float t1 = MapTime(curNormTime, duration);

        Span<float> buf0 = stackalloc float[4];
        Span<float> buf1 = stackalloc float[4];
        Span<float> bufEnd = stackalloc float[4];
        Span<float> bufStart = stackalloc float[4];

        Vec3 p0 = Vec3.Zero;
        Vec3 p1 = Vec3.Zero;
        Quat r0 = Quat.Identity;
        Quat r1 = Quat.Identity;

        if (_rootTranslationChannel >= 0)
        {
            AnimationChannel channel = Clip.Channels[_rootTranslationChannel];
            channel.Sample(t0, buf0);
            p0 = new Vec3(buf0[0], buf0[1], buf0[2]);
            channel.Sample(t1, buf1);
            p1 = new Vec3(buf1[0], buf1[1], buf1[2]);
        }

        if (_rootRotationChannel >= 0)
        {
            AnimationChannel channel = Clip.Channels[_rootRotationChannel];
            channel.Sample(t0, buf0);
            r0 = new Quat(buf0[0], buf0[1], buf0[2], buf0[3]);
            channel.Sample(t1, buf1);
            r1 = new Quat(buf1[0], buf1[1], buf1[2], buf1[3]);
        }

        deltaPos = p1 - p0;
        deltaRot = Quat.Normalize(Quat.Inverse(r0) * r1);
        if (t1 >= t0)
        {
            return;
        }

        if (_rootTranslationChannel >= 0)
        {
            AnimationChannel channel = Clip.Channels[_rootTranslationChannel];
            channel.Sample(duration, bufEnd);
            channel.Sample(0.0f, bufStart);
            Vec3 pEnd = new(bufEnd[0], bufEnd[1], bufEnd[2]);
            Vec3 pStart = new(bufStart[0], bufStart[1], bufStart[2]);
            deltaPos = (pEnd - p0) + (p1 - pStart);
        }

        if (_rootRotationChannel >= 0)
        {
            AnimationChannel channel = Clip.Channels[_rootRotationChannel];
            channel.Sample(duration, bufEnd);
            channel.Sample(0.0f, bufStart);
            Quat rEnd = new(bufEnd[0], bufEnd[1], bufEnd[2], bufEnd[3]);
            Quat rStart = new(bufStart[0], bufStart[1], bufStart[2], bufStart[3]);
            deltaRot = Quat.Normalize((Quat.Inverse(rStart) * r1) * (Quat.Inverse(r0) * rEnd));
        }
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

        float duration = Clip.Duration;
        float t0 = MapTime(prevNormTime, duration);
        float t1 = MapTime(curNormTime, duration);
        Clip.CollectEvents(t0, t1, ref sink);
    }

    /// <inheritdoc/>
    public override void CollectEvents(float prevNormTime, float curNormTime, float layerWeight, ICollection<ClipEvent> outEvents)
    {
        ArgumentNullException.ThrowIfNull(outEvents);
        using EvaluationGuard guard = EnterEvaluation();
        var adapter = new CollectionEventSinkAdapter(outEvents);
        CollectEventsCore(prevNormTime, curNormTime, layerWeight, ref adapter);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float MapTime(float normalizedTime, float duration)
    {
        float scaled = (normalizedTime * TimeScale) + CycleOffset;
        float time = scaled * duration;
        return IsLooping ? FastMath.WrapTime(time, duration) : Math.Clamp(time, 0.0f, duration);
    }
}
