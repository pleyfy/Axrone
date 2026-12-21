namespace Axrone.Simd;

/// <summary>
/// One kernel candidate: the feature mask it requires and its payload
/// (usually a delegate, enum tier, or function pointer).
/// </summary>
/// <typeparam name="TKernel">Payload type.</typeparam>
public readonly record struct SimdKernelCandidate<TKernel>(FeatureBitmask256 Required, TKernel Payload);

/// <summary>
/// Capability-driven kernel selection over ordered candidate lists. The
/// runtime convenience overloads evaluate against
/// <see cref="SimdRuntime.Capabilities"/>; the explicit-mask overloads exist
/// for tests and for capabilities captured from other sources.
/// </summary>
public static class SimdKernelSelection
{
    /// <summary>Returns the zero-based index of the first candidate fully contained in <paramref name="available"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int IndexOfFirstSupported(FeatureBitmask256 available, ReadOnlySpan<FeatureBitmask256> candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (available.ContainsAll(candidates[i]))
                return i;
        }

        return -1;
    }

    /// <summary>Returns the zero-based index of the first candidate supported by the current runtime, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int IndexOfFirstSupported(ReadOnlySpan<FeatureBitmask256> candidates)
        => IndexOfFirstSupported(SimdRuntime.Capabilities.Mask, candidates);

    /// <summary>Counts candidates fully contained in <paramref name="available"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int CountSupported(FeatureBitmask256 available, ReadOnlySpan<FeatureBitmask256> candidates)
    {
        int count = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (available.ContainsAll(candidates[i]))
                count++;
        }

        return count;
    }

    /// <summary>Counts candidates supported by the current runtime.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int CountSupported(ReadOnlySpan<FeatureBitmask256> candidates)
        => CountSupported(SimdRuntime.Capabilities.Mask, candidates);

    /// <summary>
    /// Returns the index of the supported candidate with the largest required
    /// feature popcount (ties keep the earliest), or -1 when none is supported.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int IndexOfBestSupported(FeatureBitmask256 available, ReadOnlySpan<FeatureBitmask256> candidates)
    {
        int bestIndex = -1;
        int bestRank = -1;
        for (int i = 0; i < candidates.Length; i++)
        {
            FeatureBitmask256 candidate = candidates[i];
            if (available.ContainsAll(candidate))
            {
                int rank = candidate.PopCount();
                if (rank > bestRank)
                {
                    bestRank = rank;
                    bestIndex = i;
                }
            }
        }

        return bestIndex;
    }

    /// <summary>Returns the best supported candidate index for the current runtime, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int IndexOfBestSupported(ReadOnlySpan<FeatureBitmask256> candidates)
        => IndexOfBestSupported(SimdRuntime.Capabilities.Mask, candidates);

    /// <summary>
    /// Returns the payload of the first candidate (in caller preference order)
    /// fully contained in <paramref name="available"/>, or <paramref name="fallback"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static TKernel SelectBestKernel<TKernel>(
        FeatureBitmask256 available,
        ReadOnlySpan<SimdKernelCandidate<TKernel>> candidates,
        TKernel fallback)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (available.ContainsAll(candidates[i].Required))
                return candidates[i].Payload;
        }

        return fallback;
    }

    /// <summary>Selects the first runtime-supported candidate payload, or <paramref name="fallback"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static TKernel SelectBestKernel<TKernel>(
        ReadOnlySpan<SimdKernelCandidate<TKernel>> candidates,
        TKernel fallback)
        => SelectBestKernel(SimdRuntime.Capabilities.Mask, candidates, fallback);

    /// <summary>Attempts to select the first candidate fully contained in <paramref name="available"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool TrySelectKernel<TKernel>(
        FeatureBitmask256 available,
        ReadOnlySpan<SimdKernelCandidate<TKernel>> candidates,
        [MaybeNullWhen(false)] out TKernel selected)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (available.ContainsAll(candidates[i].Required))
            {
                selected = candidates[i].Payload;
                return true;
            }
        }

        selected = default!;
        return false;
    }

    /// <summary>Attempts to select the first runtime-supported candidate.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool TrySelectKernel<TKernel>(
        ReadOnlySpan<SimdKernelCandidate<TKernel>> candidates,
        [MaybeNullWhen(false)] out TKernel selected)
        => TrySelectKernel(SimdRuntime.Capabilities.Mask, candidates, out selected);
}
