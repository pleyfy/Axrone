namespace Axrone.Animation;

/// <summary>Blend-tree motion kind.</summary>
public enum MotionKind
{
    /// <summary>Single clip.</summary>
    Clip = 0,

    /// <summary>One-parameter blend.</summary>
    Blend1D = 1,

    /// <summary>Two-parameter blend.</summary>
    Blend2D = 2,

    /// <summary>Per-child weight blend.</summary>
    Direct = 3,

    /// <summary>Rest-relative additive layer.</summary>
    Additive = 4,

    /// <summary>Database-selected clip sample.</summary>
    MotionMatching = 5,
}

/// <summary>Evaluatable motion node: clips and blends share one recursive contract.</summary>
/// <remarks>
/// Instances are stateful (scratch buffers, bound handles, cached weights and
/// motion-matching selection) and are neither thread-safe nor re-entrant: one
/// node instance must be used by a single thread at a time. Every entry point
/// (<c>Evaluate</c>, <c>Bind</c>, duration, root-delta and event queries) is
/// guarded; overlapping use throws <c>EvaluationReentrancy</c> instead of
/// corrupting state silently. Share the clip and rig across characters, never
/// the node instance.
/// </remarks>
public abstract class MotionNode
{
    /// <summary>Creates a node of a fixed kind.</summary>
    protected MotionNode(MotionKind kind) => Kind = kind;

    /// <summary>Node kind, stored once so dispatch does not pay a virtual call.</summary>
    public MotionKind Kind { get; }

    /// <summary>Playback rate multiplier.</summary>
    public float TimeScale { get; init; } = 1.0f;

    /// <summary>Cycle offset in normalized time.</summary>
    public float CycleOffset { get; init; }

    /// <summary>Wall-clock duration at unit speed.</summary>
    public abstract float GetDuration();

    /// <summary>
    /// Whether the duration only changes when parameters change. Motion matching
    /// changes its selected clip during evaluation, so it reports false and
    /// disables duration caching for its ancestors.
    /// </summary>
    public virtual bool IsDurationStable => true;

    /// <summary>Whether every child's duration is stable.</summary>
    protected static bool ChildrenHaveStableDuration(ReadOnlySpan<MotionNode> children)
    {
        for (int i = 0; i < children.Length; i++)
        {
            if (!children[i].IsDurationStable)
            {
                return false;
            }
        }

        return true;
    }

    private int _evaluating;

    /// <summary>
    /// Enters a guarded evaluation scope. Nodes are neither re-entrant nor
    /// thread-safe; a nested or concurrent entry throws instead of silently
    /// corrupting scratch buffers and bound handles.
    /// </summary>
    protected EvaluationGuard EnterEvaluation() => new(this);

    /// <summary>RAII guard covering one evaluation of a node.</summary>
    protected readonly ref struct EvaluationGuard
    {
        private readonly MotionNode _owner;

        internal EvaluationGuard(MotionNode owner)
        {
            _owner = owner;
            if (Interlocked.Exchange(ref owner._evaluating, 1) != 0)
            {
                AnimationThrowHelper.ThrowEvaluation(
                    AnimationErrorCode.EvaluationReentrancy,
                    $"Motion node '{owner.GetType().Name}' is already being evaluated.");
            }
        }

        /// <summary>Releases the node.</summary>
        public void Dispose() => Volatile.Write(ref _owner._evaluating, 0);
    }

    /// <summary>Evaluates into a frame; depth guards recursion.</summary>
    public abstract void Evaluate(float normalizedTime, AnimationFrame outFrame, FrameArena arena, Rig rig, ParameterStore parameters, int depth);

    /// <summary>
    /// Resolves string/dictionary lookups to handles once (bind time). Partial:
    /// resolves whichever context parts are present. Idempotent.
    /// </summary>
    public abstract void Bind(in MotionBindingContext context);

    /// <summary>Root-joint delta between two normalized times.</summary>
    public abstract void ComputeRootDelta(float prevNormTime, float curNormTime, Rig rig, out Vec3 deltaPos, out Quat deltaRot);

    /// <summary>Collects clip events into a zero-allocation sink.</summary>
    public abstract void CollectEvents<TSink>(float prevNormTime, float curNormTime, float layerWeight, ref TSink sink)
        where TSink : struct, IClipEventSink;

    /// <summary>Collects clip events in the interval, scaled by layer weight.</summary>
    public abstract void CollectEvents(float prevNormTime, float curNormTime, float layerWeight, ICollection<ClipEvent> outEvents);
}

/// <summary>Segment bracketing a Blend1D parameter value.</summary>
public readonly record struct Blend1DSegment(int Index0, int Index1, float Weight);

/// <summary>Weighting strategy for a two-parameter blend.</summary>
public enum Blend2DMode
{
    /// <summary>Inverse-distance weights over every child (smooth outside the hull too).</summary>
    InverseDistance = 0,

    /// <summary>Barycentric weights inside the precomputed Delaunay hull; inverse distance outside.</summary>
    Freeform = 1,
}
