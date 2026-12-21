namespace Axrone.Memory.Arena;

/// <summary>Computes the next chunk size on growth.</summary>
public interface IArenaGrowthPolicy
{
    /// <summary>Returns the next capacity honoring the floor and the ceiling.</summary>
    static abstract ByteSize ComputeNextSize(ByteSize currentCapacity, ByteSize minimumRequired, ByteSize maxCapacity);
}

/// <summary>Doubles the chunk size, clamped to the floor and the ceiling.</summary>
public readonly struct GeometricGrowthPolicy : IArenaGrowthPolicy
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ByteSize ComputeNextSize(ByteSize currentCapacity, ByteSize minimumRequired, ByteSize maxCapacity)
    {
        nuint curr = currentCapacity.Value;
        nuint next = curr << 1;
        if (next < curr)
        {
            next = maxCapacity.Value;
        }

        if (next < minimumRequired.Value)
        {
            next = minimumRequired.Value;
        }

        nuint max = maxCapacity.Value;
        nuint minReq = minimumRequired.Value;
        nuint result = next > max ? (minReq > max ? minReq : max) : next;
        return new ByteSize(result);
    }
}

/// <summary>Grows the chunk size by half, clamped to the floor and the ceiling.</summary>
public readonly struct ExponentialGrowthPolicy : IArenaGrowthPolicy
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ByteSize ComputeNextSize(ByteSize currentCapacity, ByteSize minimumRequired, ByteSize maxCapacity)
    {
        nuint curr = currentCapacity.Value;
        nuint next = curr + (curr >> 1);
        if (next < curr)
        {
            next = maxCapacity.Value;
        }

        if (next < minimumRequired.Value)
        {
            next = minimumRequired.Value;
        }

        nuint max = maxCapacity.Value;
        nuint minReq = minimumRequired.Value;
        nuint result = next > max ? (minReq > max ? minReq : max) : next;
        return new ByteSize(result);
    }
}

/// <summary>Keeps the chunk size, raising only to satisfy the floor.</summary>
public readonly struct FixedGrowthPolicy : IArenaGrowthPolicy
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static ByteSize ComputeNextSize(ByteSize currentCapacity, ByteSize minimumRequired, ByteSize maxCapacity)
    {
        nuint min = minimumRequired.Value;
        nuint curr = currentCapacity.Value;
        return new ByteSize(min > curr ? min : curr);
    }
}
