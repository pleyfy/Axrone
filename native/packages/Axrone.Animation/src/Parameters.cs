namespace Axrone.Animation;

using System.Collections.Frozen;

/// <summary>State machine parameter kind.</summary>
public enum ParameterType
{
    /// <summary>Continuous value.</summary>
    Float = 0,

    /// <summary>Discrete value.</summary>
    Int = 1,

    /// <summary>Flag.</summary>
    Bool = 2,

    /// <summary>One-shot consumed on transition.</summary>
    Trigger = 3,
}

/// <summary>Transition condition operator.</summary>
public enum ConditionOperator
{
    /// <summary>Equality.</summary>
    Equal = 0,

    /// <summary>Inequality.</summary>
    NotEqual = 1,

    /// <summary>Strictly greater.</summary>
    GreaterThan = 2,

    /// <summary>Greater or equal.</summary>
    GreaterThanOrEqual = 3,

    /// <summary>Strictly less.</summary>
    LessThan = 4,

    /// <summary>Less or equal.</summary>
    LessThanOrEqual = 5,
}

/// <summary>
/// Single transition condition against a named parameter. Conditions are pure
/// authoring data: the runtime resolves the name to a handle and keeps that
/// handle beside the machine, never on the shared condition.
/// </summary>
public record struct ParameterCondition(string ParameterName, ConditionOperator Operator, float Threshold);

/// <summary>
/// Typed parameter bank over parallel arrays. Ints ride their own lane (no float
/// precision loss); triggers consume atomically from the caller's perspective.
/// </summary>
public sealed class ParameterStore
{
    private readonly FrozenDictionary<string, int> _nameToIndex;
    private readonly ParameterType[] _types;
    private readonly float[] _floats;
    private readonly int[] _ints;
    private readonly byte[] _bools;
    private readonly byte[] _triggers;

    /// <summary>Creates a store; duplicate names are rejected.</summary>
    public ParameterStore(IEnumerable<KeyValuePair<string, ParameterType>> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var materialized = new List<KeyValuePair<string, ParameterType>>(definitions);
        int count = materialized.Count;
        var nameToIndex = new Dictionary<string, int>(count, StringComparer.Ordinal);
        _types = new ParameterType[count];
        _floats = new float[count];
        _ints = new int[count];
        _bools = new byte[count];
        _triggers = new byte[count];

        int index = 0;
        foreach (KeyValuePair<string, ParameterType> definition in materialized)
        {
            if (!nameToIndex.TryAdd(definition.Key, index))
            {
                AnimationThrowHelper.ThrowValidation(AnimationErrorCode.StateMachineParameterNotFound, $"Duplicate parameter '{definition.Key}'.");
            }

            _types[index] = definition.Value;
            index++;
        }

        _nameToIndex = nameToIndex.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Parameter count.</summary>
    public int Count => _types.Length;

    /// <summary>Monotonic value version; derived caches compare against it.</summary>
    public int Version { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ResolveIndex(string name)
    {
        if (!_nameToIndex.TryGetValue(name, out int index))
        {
            AnimationThrowHelper.ThrowStateMachine(AnimationErrorCode.StateMachineParameterNotFound, $"Parameter '{name}' not found.");
        }

        return index;
    }

    /// <summary>
    /// Resolves a name to a runtime handle once (bind time). The handle then
    /// addresses the slot directly — no hashing on the frame path.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ParameterHandle ResolveHandle(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_nameToIndex.TryGetValue(name, out int index))
        {
            AnimationThrowHelper.ThrowStateMachine(AnimationErrorCode.StateMachineParameterNotFound, $"Parameter '{name}' not found.");
        }

        return new ParameterHandle(index);
    }

    /// <summary>Tries to resolve a name to a runtime handle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryResolveHandle(string name, out ParameterHandle handle)
    {
        if (name is not null && _nameToIndex.TryGetValue(name, out int index))
        {
            handle = new ParameterHandle(index);
            return true;
        }

        handle = ParameterHandle.Invalid;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int RequireHandle(in ParameterHandle handle)
    {
        if ((uint)handle.Index >= (uint)_types.Length)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, $"Parameter handle {handle.Index} out of range.");
        }

        return handle.Index;
    }

    /// <summary>Reads a float by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetFloat(in ParameterHandle handle) => _floats[RequireHandle(in handle)];

    /// <summary>Sets a float by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetFloat(in ParameterHandle handle, float value)
    {
        int index = RequireHandle(in handle);
        float sanitized = float.IsFinite(value) ? value : 0.0f;
        if (_floats[index] != sanitized)
        {
            _floats[index] = sanitized;
            Version++;
        }
    }

    /// <summary>Reads an int by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetInt(in ParameterHandle handle) => _ints[RequireHandle(in handle)];

    /// <summary>Sets an int by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetInt(in ParameterHandle handle, int value)
    {
        int index = RequireHandle(in handle);
        if (_ints[index] != value)
        {
            _ints[index] = value;
            Version++;
        }
    }

    /// <summary>Reads a bool by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool GetBool(in ParameterHandle handle) => _bools[RequireHandle(in handle)] != 0;

    /// <summary>Sets a bool by handle (no lookup).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetBool(in ParameterHandle handle, bool value)
    {
        int index = RequireHandle(in handle);
        byte next = value ? (byte)1 : (byte)0;
        if (_bools[index] != next)
        {
            _bools[index] = next;
            Version++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RequireType(int index, ParameterType type, string name)
    {
        if (_types[index] != type)
        {
            AnimationThrowHelper.ThrowStateMachine(AnimationErrorCode.StateMachineTypeMismatch, $"Parameter '{name}' is not {type}.");
        }
    }

    /// <summary>Sets a float; non-finite values sanitize to zero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetFloat(string name, float value)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Float, name);
        float sanitized = float.IsFinite(value) ? value : 0.0f;
        if (_floats[index] != sanitized)
        {
            _floats[index] = sanitized;
            Version++;
        }
    }

    /// <summary>Reads a float.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetFloat(string name) => _floats[ResolveIndex(name)];

    /// <summary>Sets an int.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetInt(string name, int value)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Int, name);
        if (_ints[index] != value)
        {
            _ints[index] = value;
            Version++;
        }
    }

    /// <summary>Reads an int.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetInt(string name) => _ints[ResolveIndex(name)];

    /// <summary>Sets a bool.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetBool(string name, bool value)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Bool, name);
        byte next = value ? (byte)1 : (byte)0;
        if (_bools[index] != next)
        {
            _bools[index] = next;
            Version++;
        }
    }

    /// <summary>Reads a bool.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool GetBool(string name) => _bools[ResolveIndex(name)] != 0;

    /// <summary>Fires a trigger.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetTrigger(string name)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Trigger, name);
        _triggers[index] = 1;
    }

    /// <summary>Clears a trigger without reporting.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ResetTrigger(string name)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Trigger, name);
        _triggers[index] = 0;
    }

    /// <summary>Reads and clears a trigger.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ConsumeTrigger(string name)
    {
        int index = ResolveIndex(name);
        RequireType(index, ParameterType.Trigger, name);
        bool wasSet = _triggers[index] != 0;
        _triggers[index] = 0;
        return wasSet;
    }

    /// <summary>Clears all triggers (frame boundary).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ClearTriggers() => Array.Clear(_triggers, 0, _triggers.Length);

    /// <summary>Whether a parameter exists and is a trigger.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsTrigger(string name) =>
        _nameToIndex.TryGetValue(name, out int index) && _types[index] == ParameterType.Trigger;

    /// <summary>Evaluates a transition condition against current values.</summary>
    public bool EvaluateCondition(in ParameterCondition condition) =>
        EvaluateConditionCore(in condition, ResolveIndex(condition.ParameterName));

    /// <summary>Evaluates a transition condition against a pre-resolved handle.</summary>
    public bool EvaluateCondition(in ParameterCondition condition, in ParameterHandle handle) =>
        EvaluateConditionCore(in condition, RequireHandle(in handle));

    private bool EvaluateConditionCore(in ParameterCondition condition, int index)
    {
        ParameterType type = _types[index];

        switch (type)
        {
            case ParameterType.Float:
                float fValue = _floats[index];
                return condition.Operator switch
                {
                    ConditionOperator.Equal => MathF.Abs(fValue - condition.Threshold) <= AnimationConstants.SoaEpsilon,
                    ConditionOperator.NotEqual => MathF.Abs(fValue - condition.Threshold) > AnimationConstants.SoaEpsilon,
                    ConditionOperator.GreaterThan => fValue > condition.Threshold,
                    ConditionOperator.GreaterThanOrEqual => fValue >= condition.Threshold,
                    ConditionOperator.LessThan => fValue < condition.Threshold,
                    ConditionOperator.LessThanOrEqual => fValue <= condition.Threshold,
                    _ => false,
                };

            case ParameterType.Int:
                int iValue = _ints[index];
                int iThreshold = (int)condition.Threshold;
                return condition.Operator switch
                {
                    ConditionOperator.Equal => iValue == iThreshold,
                    ConditionOperator.NotEqual => iValue != iThreshold,
                    ConditionOperator.GreaterThan => iValue > iThreshold,
                    ConditionOperator.GreaterThanOrEqual => iValue >= iThreshold,
                    ConditionOperator.LessThan => iValue < iThreshold,
                    ConditionOperator.LessThanOrEqual => iValue <= iThreshold,
                    _ => false,
                };

            case ParameterType.Bool:
                bool bValue = _bools[index] != 0;
                bool expected = condition.Threshold > AnimationConstants.BoolConditionThreshold;
                // Ordering operators are unsatisfiable for flags (never an error).
                return condition.Operator switch
                {
                    ConditionOperator.Equal => bValue == expected,
                    ConditionOperator.NotEqual => bValue != expected,
                    _ => false,
                };

            case ParameterType.Trigger:
                return _triggers[index] != 0;

            default:
                AnimationThrowHelper.ThrowStateMachine(AnimationErrorCode.StateMachineTypeMismatch, $"Unknown parameter type '{type}'.");
                return false;
        }
    }
}
