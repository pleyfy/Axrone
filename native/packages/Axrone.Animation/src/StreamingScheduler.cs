namespace Axrone.Animation;

using System.Collections.ObjectModel;

/// <summary>
/// One chunk fetch request, self-ordering: active before preload, then weight
/// descending, then start time. The scheduler relies on this for sorted output.
/// </summary>
public readonly record struct ChunkRequest(float StartTime, float Weight, bool IsPreload, ChunkKey Key)
    : IComparable<ChunkRequest>
{
    /// <summary>Owning clip.</summary>
    public ClipId ClipId => Key.Clip;

    /// <summary>Human-readable identity, formatted from the key only when asked for.</summary>
    public string ChunkId => Key.ToString();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(ChunkRequest other)
    {
        if (IsPreload != other.IsPreload)
        {
            return IsPreload ? 1 : -1;
        }

        int byWeight = other.Weight.CompareTo(Weight);
        if (byWeight != 0)
        {
            return byWeight;
        }

        return StartTime.CompareTo(other.StartTime);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator <(ChunkRequest left, ChunkRequest right) => left.CompareTo(right) < 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator <=(ChunkRequest left, ChunkRequest right) => left.CompareTo(right) <= 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator >(ChunkRequest left, ChunkRequest right) => left.CompareTo(right) > 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator >=(ChunkRequest left, ChunkRequest right) => left.CompareTo(right) >= 0;
}

/// <summary>
/// Allocation-free chunk identity: (clip, version). The scheduler tracks these
/// by value and only materializes the string id for genuinely new requests —
/// steady-state scheduling allocates nothing. Formats as <c>clip:v:index</c>
/// into char or UTF-8 spans without transcoding.
/// </summary>
public readonly record struct ChunkKey(ClipId Clip, int Version) : ISpanFormattable, IUtf8SpanFormattable
{
    /// <summary>Separator between clip and version.</summary>
    private static ReadOnlySpan<char> Separator => ":v:";

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        charsWritten = 0;
        ReadOnlySpan<char> separator = Separator;
        if (!Clip.TryFormat(destination, out int clipWritten, format, provider))
        {
            return false;
        }

        if (destination.Length < clipWritten + separator.Length)
        {
            return false;
        }

        separator.CopyTo(destination[clipWritten..]);
        int offset = clipWritten + separator.Length;
        if (!Version.TryFormat(destination[offset..], out int versionWritten, format, provider))
        {
            return false;
        }

        charsWritten = offset + versionWritten;
        return true;
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> buffer = stackalloc char[64];
        return TryFormat(buffer, out int written, format, formatProvider)
            ? new string(buffer[..written])
            : $"{Clip.Value}:v:{Version}";
    }

    /// <inheritdoc/>
    public override string ToString() => ToString(null, null);

    /// <inheritdoc/>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        bytesWritten = 0;
        if (!Clip.TryFormat(utf8Destination, out int clipWritten, format, provider))
        {
            return false;
        }

        ReadOnlySpan<byte> separator = ":v:"u8;
        if (utf8Destination.Length < clipWritten + separator.Length)
        {
            return false;
        }

        separator.CopyTo(utf8Destination[clipWritten..]);
        int offset = clipWritten + separator.Length;
        if (!System.Buffers.Text.Utf8Formatter.TryFormat(Version, utf8Destination[offset..], out int versionWritten))
        {
            return false;
        }

        bytesWritten = offset + versionWritten;
        return true;
    }
}

/// <summary>Fetch lifecycle of one chunk.</summary>
public enum ChunkStatus
{
    /// <summary>Never requested (or reset).</summary>
    Unrequested = 0,

    /// <summary>Requested, awaiting load.</summary>
    Requested = 1,

    /// <summary>Loaded; never rescheduled.</summary>
    Loaded = 2,

    /// <summary>Failed; rescheduled only after reset.</summary>
    Failed = 3,
}

/// <summary>Chunk fetch scheduler: active chunks first, preload window behind.</summary>
public sealed class StreamingScheduler
{
    private readonly Dictionary<ChunkKey, ChunkStatus> _states = new();
    private readonly Lock _gate = new();

    /// <summary>Marks a chunk loaded.</summary>
    public void MarkLoaded(ChunkKey key)
    {
        lock (_gate)
        {
            _states[key] = ChunkStatus.Loaded;
        }
    }

    /// <summary>Marks a chunk failed (eligible for retry after reset).</summary>
    public void MarkFailed(ChunkKey key)
    {
        lock (_gate)
        {
            _states[key] = ChunkStatus.Failed;
        }
    }

    /// <summary>Forgets one chunk's state (it becomes schedulable again).</summary>
    public void Reset(ChunkKey key)
    {
        lock (_gate)
        {
            _states.Remove(key);
        }
    }

    /// <summary>Forgets every chunk state, e.g. when a whole clip set is unloaded.</summary>
    public void ResetAll()
    {
        lock (_gate)
        {
            _states.Clear();
        }
    }

    /// <summary>
    /// Removes every chunk state belonging to one clip (all versions) and returns
    /// how many entries were evicted. Use when a clip's version set is retired so
    /// the state table does not grow without bound.
    /// </summary>
    public int EvictClip(ClipId clip)
    {
        lock (_gate)
        {
            List<ChunkKey>? doomed = null;
            foreach (ChunkKey key in _states.Keys)
            {
                if (key.Clip.Equals(clip))
                {
                    (doomed ??= new List<ChunkKey>()).Add(key);
                }
            }

            if (doomed is null)
            {
                return 0;
            }

            foreach (ChunkKey key in doomed)
            {
                _states.Remove(key);
            }

            return doomed.Count;
        }
    }

    /// <summary>Number of chunk states currently tracked.</summary>
    public int TrackedChunkCount
    {
        get
        {
            lock (_gate)
            {
                return _states.Count;
            }
        }
    }

    /// <summary>Current status of a chunk; untracked keys report <see cref="ChunkStatus.Unrequested"/>.</summary>
    public ChunkStatus GetStatus(ChunkKey key)
    {
        lock (_gate)
        {
            return _states.TryGetValue(key, out ChunkStatus status) ? status : ChunkStatus.Unrequested;
        }
    }

    /// <summary>Whether a key is eligible for (re)scheduling.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSchedulable(ChunkKey key) =>
        !_states.TryGetValue(key, out ChunkStatus status) || status == ChunkStatus.Unrequested;

    /// <summary>Binary-search insertion point (shifts still cost O(n); search is O(log n)).</summary>
    private static void InsertSorted(Collection<ChunkRequest> requests, in ChunkRequest request)
    {
        // Sequential chunk indices arrive in order; appending avoids the shift.
        if (requests.Count == 0 || request.CompareTo(requests[^1]) >= 0)
        {
            requests.Add(request);
            return;
        }

        int low = 0;
        int high = requests.Count - 1;
        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            if (requests[mid].CompareTo(request) <= 0)
            {
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        requests.Insert(low, request);
    }

    /// <summary>
    /// Appends active and preload chunk requests to a caller-owned collection,
    /// kept sorted (active first, then weight, then start). Steady-state calls
    /// allocate nothing: membership probes use the by-value key, and the string
    /// id materializes only for genuinely new requests.
    /// </summary>
    public void Schedule(
        ReadOnlySpan<(ClipId Clip, float Time, float Weight)> activities,
        float chunkDuration,
        float preloadWindow,
        Collection<ChunkRequest> outRequests)
    {
        ArgumentNullException.ThrowIfNull(outRequests);
        if (chunkDuration <= 0.0f)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, "Chunk duration must be positive.");
        }

        lock (_gate)
        {
            for (int i = 0; i < activities.Length; i++)
            {
                (ClipId clip, float time, float weight) = activities[i];
                int currentIndex = (int)(time / chunkDuration);
                var activeKey = new ChunkKey(clip, currentIndex);

                if (IsSchedulable(activeKey))
                {
                    InsertSorted(outRequests, new ChunkRequest(currentIndex * chunkDuration, weight, false, activeKey));
                    _states[activeKey] = ChunkStatus.Requested;
                }

                int preloadIndex = (int)((time + preloadWindow) / chunkDuration);
                if (preloadIndex != currentIndex)
                {
                    var preloadKey = new ChunkKey(clip, preloadIndex);
                    if (IsSchedulable(preloadKey))
                    {
                        InsertSorted(outRequests, new ChunkRequest(preloadIndex * chunkDuration, weight * AnimationConstants.PreloadWeightFactor, true, preloadKey));
                        _states[preloadKey] = ChunkStatus.Requested;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Zero-allocation batch scheduling into a caller-owned span. Appends unsorted,
    /// sorts the written prefix once, and returns the count — no heap, no wrappers.
    /// Truncates (never overflows) when the destination is too small.
    /// </summary>
    public int Schedule(
        ReadOnlySpan<(ClipId Clip, float Time, float Weight)> activities,
        float chunkDuration,
        float preloadWindow,
        Span<ChunkRequest> destination)
    {
        if (chunkDuration <= 0.0f)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, "Chunk duration must be positive.");
        }

        int written = 0;
        lock (_gate)
        {
            for (int i = 0; i < activities.Length; i++)
            {
                (ClipId clip, float time, float weight) = activities[i];
                int currentIndex = (int)(time / chunkDuration);
                var activeKey = new ChunkKey(clip, currentIndex);

                if (IsSchedulable(activeKey))
                {
                    if (written >= destination.Length)
                    {
                        // No room: leave the state untouched so the chunk stays
                        // schedulable instead of being lost as "requested".
                        break;
                    }

                    destination[written++] = new ChunkRequest(currentIndex * chunkDuration, weight, false, activeKey);
                    _states[activeKey] = ChunkStatus.Requested;
                }

                int preloadIndex = (int)((time + preloadWindow) / chunkDuration);
                if (preloadIndex != currentIndex)
                {
                    var preloadKey = new ChunkKey(clip, preloadIndex);
                    if (IsSchedulable(preloadKey))
                    {
                        if (written >= destination.Length)
                        {
                            break;
                        }

                        destination[written++] = new ChunkRequest(preloadIndex * chunkDuration, weight * AnimationConstants.PreloadWeightFactor, true, preloadKey);
                        _states[preloadKey] = ChunkStatus.Requested;
                    }
                }
            }
        }

        if (written > 1)
        {
            destination[..written].Sort();
        }

        return written;
    }
}
