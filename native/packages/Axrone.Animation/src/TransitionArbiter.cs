namespace Axrone.Animation;

/// <summary>
/// Owns the per-instance transition bindings and arbitrates which edge fires.
/// Separated from <see cref="StateMachineInstance"/> so authoring objects stay
/// immutable and clock/evaluation logic does not mix with condition handles.
/// </summary>
internal sealed class TransitionArbiter
{
    private readonly AnimationState[] _states;
    private readonly StateTransition[] _anyStateTransitions;
    private ParameterHandle[][] _anyConditionHandles = [];
    private ParameterHandle[][][] _stateConditionHandles = [];

    /// <summary>Creates an arbiter over a shared state graph.</summary>
    public TransitionArbiter(AnimationState[] states, StateTransition[] anyStateTransitions)
    {
        _states = states;
        _anyStateTransitions = anyStateTransitions;
    }

    /// <summary>Resolves every guard condition to a handle owned by this instance.</summary>
    public void Bind(ParameterStore parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        _anyConditionHandles = BindTransitionConditions(_anyStateTransitions, parameters);
        _stateConditionHandles = new ParameterHandle[_states.Length][][];
        for (int i = 0; i < _states.Length; i++)
        {
            _stateConditionHandles[i] = BindTransitionConditions(_states[i].Transitions, parameters);
        }
    }

    /// <summary>Returns the highest-priority satisfied transition, or null.</summary>
    public StateTransition? Select(int stateIndex, ParameterStore parameters, float curNormTime, float prevNormTime)
    {
        StateTransition? best = null;

        for (int i = 0; i < _anyStateTransitions.Length; i++)
        {
            StateTransition candidate = _anyStateTransitions[i];
            if (Evaluate(candidate, _anyConditionHandles[i], parameters, curNormTime, prevNormTime)
                && (best is null || Compare(candidate, best) > 0))
            {
                best = candidate;
            }
        }

        ReadOnlySpan<StateTransition> transitions = _states[stateIndex].Transitions;
        ParameterHandle[][] handles = _stateConditionHandles[stateIndex];
        for (int i = 0; i < transitions.Length; i++)
        {
            StateTransition candidate = transitions[i];
            if (Evaluate(candidate, handles[i], parameters, curNormTime, prevNormTime)
                && (best is null || Compare(candidate, best) > 0))
            {
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>Consumes trigger conditions of a transition that actually fired.</summary>
    public static void ConsumeTriggers(StateTransition transition, ParameterStore parameters)
    {
        foreach (ParameterCondition condition in transition.Conditions)
        {
            if (parameters.IsTrigger(condition.ParameterName))
            {
                parameters.ConsumeTrigger(condition.ParameterName);
            }
        }
    }

    private static ParameterHandle[][] BindTransitionConditions(ReadOnlySpan<StateTransition> transitions, ParameterStore parameters)
    {
        var bound = new ParameterHandle[transitions.Length][];
        for (int i = 0; i < transitions.Length; i++)
        {
            ReadOnlySpan<ParameterCondition> conditions = transitions[i].Conditions;
            var handles = new ParameterHandle[conditions.Length];
            for (int c = 0; c < conditions.Length; c++)
            {
                handles[c] = parameters.ResolveHandle(conditions[c].ParameterName);
            }

            bound[i] = handles;
        }

        return bound;
    }

    private static int Compare(StateTransition a, StateTransition b)
    {
        int priority = a.Priority.CompareTo(b.Priority);
        return priority != 0 ? priority : b.TieBreakerIndex.CompareTo(a.TieBreakerIndex);
    }

    private static bool Evaluate(StateTransition transition, ReadOnlySpan<ParameterHandle> handles, ParameterStore parameters, float curNormTime, float prevNormTime)
    {
        if (transition.ExitTime.HasValue)
        {
            float exit = transition.ExitTime.Value;
            // Floor-normalized (not %): negative times still land in [0, 1).
            float prev = prevNormTime - MathF.Floor(prevNormTime);
            float cur = curNormTime - MathF.Floor(curNormTime);
            bool crossed = (prev < exit && exit <= cur) || (prev > cur && (exit >= prev || exit <= cur));
            if (!crossed)
            {
                return false;
            }
        }

        ReadOnlySpan<ParameterCondition> conditions = transition.Conditions;
        if (handles.Length != conditions.Length)
        {
            AnimationThrowHelper.ThrowStateMachine(
                AnimationErrorCode.StateMachineParameterNotFound,
                $"Transition conditions are not bound ({handles.Length} handles for {conditions.Length} conditions).");
        }

        for (int i = 0; i < conditions.Length; i++)
        {
            if (!parameters.EvaluateCondition(conditions[i], handles[i]))
            {
                return false;
            }
        }

        return true;
    }
}
