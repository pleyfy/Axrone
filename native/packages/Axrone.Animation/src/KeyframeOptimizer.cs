namespace Axrone.Animation;

using Axrone.Simd;

/// <summary>Linear keyframe reduction: drops interior keys a straight line predicts.</summary>
public static class KeyframeOptimizer
{
    /// <summary>Optimizes a clip with per-lane tolerances.</summary>
    public static AnimationClip Optimize(
        AnimationClip source,
        float positionTolerance = AnimationConstants.KeyframePosTol,
        float rotationTolerance = AnimationConstants.KeyframeRotTol,
        float scaleTolerance = AnimationConstants.KeyframeScaleTol)
    {
        ArgumentNullException.ThrowIfNull(source);

        AnimationChannel[] reduced = new AnimationChannel[source.Channels.Length];
        int written = 0;

        foreach (AnimationChannel channel in source.Channels)
        {
            // Channels are target-validated at construction; the default arm is
            // provably unreachable and fails loud instead of silently miscoding.
            float tolerance = channel.Target switch
            {
                ChannelTarget.Translation => positionTolerance,
                ChannelTarget.Rotation => rotationTolerance,
                ChannelTarget.Scale => scaleTolerance,
                ChannelTarget.Curve => AnimationConstants.KeyframeCurveTol,
                _ => throw new UnreachableException(),
            };

            // Source order is preserved: reordering by target would silently
            // change channel indices for callers that address them positionally.
            reduced[written++] = Reduce(channel, tolerance);
        }

        return new AnimationClip(
            source.Id,
            source.Duration,
            reduced,
            [.. source.Events],
            [.. source.FootContacts],
            source.Tags);
    }

    private static AnimationChannel Reduce(AnimationChannel channel, float tolerance)
    {
        if (channel.Interpolation != InterpolationMode.Linear)
        {
            return channel;
        }

        ReadOnlySpan<float> times = channel.KeyTimes;
        ReadOnlySpan<float> values = channel.KeyValues;
        if (times.Length <= 2)
        {
            return channel;
        }

        int stride = channel.Stride;
        float[] rentedTimes = ArrayPool<float>.Shared.Rent(times.Length);
        float[] rentedValues = ArrayPool<float>.Shared.Rent(values.Length);

        try
        {
            rentedTimes[0] = times[0];
            values.Slice(0, stride).CopyTo(rentedValues);
            int outKeyCount = 1;
            int anchor = 0;

            // Raw refs skip per-access bounds checks; all indices derive from the
            // validated stride packing (ctor-verified), so they cannot overrun.
            ref float timesRef = ref MemoryMarshal.GetReference(times);
            ref float valuesRef = ref MemoryMarshal.GetReference(values);

            for (int i = 1; i < times.Length - 1; i++)
            {
                float t0 = Unsafe.Add(ref timesRef, anchor);
                float t1 = Unsafe.Add(ref timesRef, i);
                float t2 = Unsafe.Add(ref timesRef, i + 1);

                if (MathF.Abs(t2 - t0) <= AnimationConstants.SoaEpsilon)
                {
                    PushKey(times, values, stride, i, rentedTimes, rentedValues, outKeyCount++);
                    anchor = i;
                    continue;
                }

                float factor = (t1 - t0) / (t2 - t0);
                bool deviate = false;
                if (SimdRuntime.IsSupported(SimdFeature.Vector128HardwareAccelerated) && Vector128.IsHardwareAccelerated && stride == 4)
                {
                    Vector128<float> v0 = Vector128.LoadUnsafe(ref valuesRef, (nuint)(anchor * stride));
                    Vector128<float> actual = Vector128.LoadUnsafe(ref valuesRef, (nuint)(i * stride));
                    Vector128<float> v2 = Vector128.LoadUnsafe(ref valuesRef, (nuint)((i + 1) * stride));
                    Vector128<float> predicted = v0 + (Vector128.Create(factor) * (v2 - v0));
                    deviate = Vector128.GreaterThanAny(Vector128.Abs(actual - predicted), Vector128.Create(tolerance));
                }
                else
                {
                    int anchorOffset = anchor * stride;
                    int iOffset = i * stride;
                    int nextOffset = (i + 1) * stride;
                    for (int s = 0; s < stride; s++)
                    {
                        float v0 = Unsafe.Add(ref valuesRef, anchorOffset + s);
                        float actual = Unsafe.Add(ref valuesRef, iOffset + s);
                        float v2 = Unsafe.Add(ref valuesRef, nextOffset + s);
                        float predicted = v0 + (factor * (v2 - v0));
                        if (MathF.Abs(actual - predicted) > tolerance)
                        {
                            deviate = true;
                            break;
                        }
                    }
                }

                if (deviate)
                {
                    PushKey(times, values, stride, i, rentedTimes, rentedValues, outKeyCount++);
                    anchor = i;
                }
            }

            PushKey(times, values, stride, times.Length - 1, rentedTimes, rentedValues, outKeyCount++);

            if (outKeyCount == times.Length)
            {
                return channel;
            }

            var finalTimes = GC.AllocateUninitializedArray<float>(outKeyCount);
            var finalValues = GC.AllocateUninitializedArray<float>(outKeyCount * stride);
            rentedTimes.AsSpan(0, outKeyCount).CopyTo(finalTimes);
            rentedValues.AsSpan(0, outKeyCount * stride).CopyTo(finalValues);

            return new AnimationChannel(channel.BoneIndex, channel.Target, channel.Interpolation, finalTimes, finalValues, channel.TargetCurveId);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(rentedTimes);
            ArrayPool<float>.Shared.Return(rentedValues);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PushKey(ReadOnlySpan<float> times, ReadOnlySpan<float> values, int stride, int keyIndex, Span<float> outTimes, Span<float> outValues, int writePos)
    {
        outTimes[writePos] = times[keyIndex];
        values.Slice(keyIndex * stride, stride).CopyTo(outValues.Slice(writePos * stride, stride));
    }
}
