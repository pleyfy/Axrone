namespace Axrone.Animation;

using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

/// <summary>Merge policy for an ingested chunk.</summary>
public enum MergeMode
{
    /// <summary>Replace every channel.</summary>
    ReplaceAll = 0,

    /// <summary>Replace channels overlapping the time range.</summary>
    ReplaceRange = 1,
}

// CA1002/CA2227: DTO collection shape is dictated by the source-generated JSON
// serializer (mutable lists required both directions); not a domain API choice.
#pragma warning disable CA1002, CA2227

/// <summary>Serializable track payload.</summary>
public sealed class ChunkTrackDto
{
    /// <summary>Target bone.</summary>
    public int BoneIndex { get; set; }

    /// <summary>Channel target as byte.</summary>
    public byte Target { get; set; }

    /// <summary>Interpolation as byte.</summary>
    public byte Interpolation { get; set; }

    /// <summary>Key times.</summary>
    public List<float> KeyTimes { get; set; } = new();

    /// <summary>Key values.</summary>
    public List<float> KeyValues { get; set; } = new();
}

/// <summary>Serializable chunk payload.</summary>
public sealed class ChunkPayloadDto
{
    /// <summary>Schema version.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Owning clip.</summary>
    public string ClipId { get; set; } = string.Empty;

    /// <summary>Merge policy as byte.</summary>
    public byte MergeMode { get; set; }

    /// <summary>Chunk start.</summary>
    public float StartTime { get; set; }

    /// <summary>Chunk end.</summary>
    public float EndTime { get; set; }

    /// <summary>Resulting clip duration.</summary>
    public float Duration { get; set; }

    /// <summary>Tracks.</summary>
    public List<ChunkTrackDto> Tracks { get; set; } = new();
}

#pragma warning restore CA1002, CA2227

/// <summary>Source-generated JSON context (AOT-safe, no reflection).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = false,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    GenerationMode = JsonSourceGenerationMode.Default,
    PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified)]
[JsonSerializable(typeof(ChunkPayloadDto))]
[JsonSerializable(typeof(ChunkTrackDto))]
[JsonSerializable(typeof(List<ChunkTrackDto>))]
[JsonSerializable(typeof(List<float>))]
public sealed partial class ChunkJsonSerializerContext : JsonSerializerContext
{
}

/// <summary>Chunk codec: bytes to payload with version and shape validation.</summary>
public static class ChunkCodec
{
    /// <summary>Maximum accepted chunk payload; larger inputs are rejected before parsing.</summary>
    public const int MaxPayloadBytes = 4 * 1024 * 1024;

    /// <summary>Decodes and validates a payload.</summary>
    public static ChunkPayloadDto Decode(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaxPayloadBytes)
        {
            AnimationThrowHelper.ThrowStreaming(
                AnimationErrorCode.StreamingChunkIncompatible,
                $"Chunk payload {json.Length} bytes exceeds the {MaxPayloadBytes}-byte limit.");
        }

        ChunkPayloadDto? payload;
        try
        {
            payload = JsonSerializer.Deserialize(json, ChunkJsonSerializerContext.Default.ChunkPayloadDto);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, $"Chunk JSON corrupt: {ex.Message}");
            throw new UnreachableException();
        }

        return Validate(payload);
    }

    /// <summary>
    /// Decodes and validates a payload from a stream without blocking the caller,
    /// honoring cancellation. The byte cap is enforced up front for seekable
    /// streams and continuously while reading otherwise, so a non-seekable
    /// source cannot force an unbounded allocation.
    /// </summary>
    public static async ValueTask<ChunkPayloadDto> DecodeAsync(Stream json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.CanSeek && json.Length - json.Position > MaxPayloadBytes)
        {
            AnimationThrowHelper.ThrowStreaming(
                AnimationErrorCode.StreamingChunkIncompatible,
                $"Chunk payload exceeds the {MaxPayloadBytes}-byte limit.");
        }

        using Stream limited = new PayloadLimitStream(json, MaxPayloadBytes);
        ChunkPayloadDto? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(
                limited,
                ChunkJsonSerializerContext.Default.ChunkPayloadDto,
                cancellationToken).ConfigureAwait(false);
        }
        catch (StreamingException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            if (ex.InnerException is StreamingException streaming)
            {
                throw streaming;
            }

            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, $"Chunk JSON corrupt: {ex.Message}");
            throw new UnreachableException();
        }

        return Validate(payload);
    }

    /// <summary>Counts bytes read and fails the decode once the payload cap is exceeded.</summary>
    private sealed class PayloadLimitStream(Stream inner, int maxBytes) : Stream
    {
        private long _totalRead;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, count);
            Count(read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            Count(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            Count(read);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private void Count(int read)
        {
            _totalRead += read;
            if (_totalRead > maxBytes)
            {
                AnimationThrowHelper.ThrowStreaming(
                    AnimationErrorCode.StreamingChunkIncompatible,
                    $"Chunk payload exceeds the {maxBytes}-byte limit.");
            }
        }
    }

    private static ChunkPayloadDto Validate(ChunkPayloadDto? payload)
    {
        if (payload == null)
        {
            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk JSON decoded to null.");
        }

        if (payload.Version != 1)
        {
            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkIncompatible, $"Unsupported chunk version {payload.Version}.");
        }

        if (string.IsNullOrWhiteSpace(payload.ClipId))
        {
            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk clip id missing.");
        }

        if (payload.Tracks is null)
        {
            AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk track list missing.");
        }

        var seenTracks = new HashSet<(int Bone, byte Target)>();
        foreach (ChunkTrackDto track in payload.Tracks)
        {
            int components = track.Target switch
            {
                (byte)ChannelTarget.Translation => 3,
                (byte)ChannelTarget.Rotation => 4,
                (byte)ChannelTarget.Scale => 3,
                (byte)ChannelTarget.Curve => 1,
                _ => -1,
            };

            if (components < 0)
            {
                AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkIncompatible, $"Unknown channel target {track.Target}.");
            }

            if (track.BoneIndex < 0 && (byte)ChannelTarget.Curve != track.Target)
            {
                AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Only curve tracks may use a negative bone index.");
            }

            if (!seenTracks.Add((track.BoneIndex, track.Target)))
            {
                AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk declares the same bone target twice.");
            }

            if (track.Interpolation > (byte)InterpolationMode.CubicSpline)
            {
                AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkIncompatible, $"Unknown interpolation mode {track.Interpolation}.");
            }

            float previous = float.NegativeInfinity;
            for (int k = 0; k < track.KeyTimes.Count; k++)
            {
                float time = track.KeyTimes[k];
                if (!float.IsFinite(time) || time < previous)
                {
                    AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk key times must be finite and ascending.");
                }

                previous = time;
            }

            for (int v = 0; v < track.KeyValues.Count; v++)
            {
                if (!float.IsFinite(track.KeyValues[v]))
                {
                    AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkCorrupt, "Chunk key values must be finite.");
                }
            }

            int stride = track.Interpolation == (byte)InterpolationMode.CubicSpline ? components * 3 : components;
            if (track.KeyTimes.Count * stride != track.KeyValues.Count)
            {
                AnimationThrowHelper.ThrowStreaming(AnimationErrorCode.StreamingChunkIncompatible, "Chunk track stride mismatch.");
            }
        }

        return payload;
    }

    /// <summary>
    /// Merges a payload into a clip after verifying that the chunk names that
    /// clip. A chunk for another avatar or clip is refused instead of being
    /// silently folded into the wrong animation.
    /// </summary>
    public static AnimationChannel[] Merge(AnimationClip clip, ChunkPayloadDto payload, MergeMode mode)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(payload);
        if (!string.Equals(payload.ClipId, clip.Id.Value, StringComparison.Ordinal))
        {
            AnimationThrowHelper.ThrowStreaming(
                AnimationErrorCode.StreamingChunkIncompatible,
                $"Chunk targets clip '{payload.ClipId}' but was applied to '{clip.Id}'.");
        }

        return Merge([.. clip.Channels], payload, mode);
    }

    /// <summary>
    /// Merges a payload into live channels. Exact-size outputs (two passes, no
    /// list over-allocation); key arrays are copied so DTO buffers stay caller-owned.
    /// <see cref="MergeMode.ReplaceRange"/> keeps base keys outside the chunk's
    /// start/end window and merges the overlapping window key-by-key.
    /// </summary>
    public static AnimationChannel[] Merge(AnimationChannel[] baseChannels, ChunkPayloadDto payload, MergeMode mode)
    {
        ArgumentNullException.ThrowIfNull(baseChannels);
        ArgumentNullException.ThrowIfNull(payload);

        List<ChunkTrackDto> tracks = payload.Tracks;
        if (mode == MergeMode.ReplaceAll)
        {
            var replaced = GC.AllocateUninitializedArray<AnimationChannel>(tracks.Count);
            for (int i = 0; i < tracks.Count; i++)
            {
                replaced[i] = ToChannel(tracks[i]);
            }

            return replaced;
        }

        var merged = new List<AnimationChannel>(baseChannels.Length + tracks.Count);
        bool[] consumed = new bool[baseChannels.Length];

        for (int i = 0; i < tracks.Count; i++)
        {
            AnimationChannel chunkChannel = ToChannel(tracks[i]);
            int match = FindMatchingChannel(baseChannels, chunkChannel);
            if (match < 0)
            {
                merged.Add(chunkChannel);
                continue;
            }

            consumed[match] = true;
            merged.Add(MergeChannel(baseChannels[match], chunkChannel, payload.StartTime, payload.EndTime));
        }

        for (int i = 0; i < baseChannels.Length; i++)
        {
            if (!consumed[i])
            {
                merged.Add(baseChannels[i]);
            }
        }

        return [.. merged];
    }

    private static int FindMatchingChannel(ReadOnlySpan<AnimationChannel> channels, in AnimationChannel candidate)
    {
        for (int i = 0; i < channels.Length; i++)
        {
            if (channels[i].BoneIndex == candidate.BoneIndex && channels[i].Target == candidate.Target)
            {
                return i;
            }
        }

        return -1;
    }

    private static AnimationChannel MergeChannel(AnimationChannel baseChannel, AnimationChannel chunkChannel, float start, float end)
    {
        // Mixed interpolation would make one key's tangents mean something
        // different from its neighbour's, so the chunk wins wholesale.
        if (baseChannel.Interpolation != chunkChannel.Interpolation ||
            baseChannel.Target == ChannelTarget.Curve)
        {
            return chunkChannel;
        }

        ReadOnlySpan<float> chunkTimes = chunkChannel.KeyTimes;
        if (start >= end)
        {
            start = chunkTimes[0];
            end = chunkTimes[^1];
        }

        int stride = baseChannel.Stride;
        ReadOnlySpan<float> baseTimes = baseChannel.KeyTimes;
        ReadOnlySpan<float> baseValues = baseChannel.KeyValues;
        ReadOnlySpan<float> chunkValues = chunkChannel.KeyValues;

        int kept = 0;
        for (int i = 0; i < baseTimes.Length; i++)
        {
            if (baseTimes[i] < start || baseTimes[i] > end)
            {
                kept++;
            }
        }

        // Two exact-size arrays and one merge pass: no per-key copies, no list of
        // tuples, no sort. Both inputs are already ascending.
        int total = kept + chunkTimes.Length;
        var times = new float[total];
        var values = new float[total * stride];
        int bi = 0;
        int ci = 0;
        for (int w = 0; w < total; w++)
        {
            while (bi < baseTimes.Length && baseTimes[bi] >= start && baseTimes[bi] <= end)
            {
                bi++;
            }

            bool takeBase = bi < baseTimes.Length && (ci >= chunkTimes.Length || baseTimes[bi] <= chunkTimes[ci]);
            if (takeBase)
            {
                times[w] = baseTimes[bi];
                baseValues.Slice(bi * stride, stride).CopyTo(values.AsSpan(w * stride, stride));
                bi++;
            }
            else
            {
                times[w] = chunkTimes[ci];
                chunkValues.Slice(ci * stride, stride).CopyTo(values.AsSpan(w * stride, stride));
                ci++;
            }
        }

        return new AnimationChannel(
            baseChannel.BoneIndex,
            baseChannel.Target,
            baseChannel.Interpolation,
            times,
            values,
            baseChannel.TargetCurveId);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AnimationChannel ToChannel(ChunkTrackDto track) =>
        new(
            track.BoneIndex,
            (ChannelTarget)track.Target,
            (InterpolationMode)track.Interpolation,
            [.. track.KeyTimes],
            [.. track.KeyValues]);
}


