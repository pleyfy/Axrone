namespace Axrone.Animation;

using System.IO;
using System.Threading.Tasks;

/// <summary>Source of raw chunk bytes; the host supplies file, network or bundle access.</summary>
public interface IChunkSource
{
    /// <summary>
    /// Loads one chunk payload. Implementations should honor
    /// <paramref name="cancellationToken"/> and throw <see cref="IOException"/>
    /// (or <see cref="TimeoutException"/>) for transient failures.
    /// </summary>
    ValueTask<ReadOnlyMemory<byte>> LoadAsync(ChunkKey key, CancellationToken cancellationToken);
}

/// <summary>
/// Loads, decodes and tracks chunks asynchronously: bounded exponential retry
/// for transient IO failures, immediate failure for corrupt payloads, and
/// scheduler state kept in sync so a failed chunk can be reset and retried.
/// </summary>
public sealed class ChunkStreamLoader
{
    private readonly IChunkSource _source;
    private readonly StreamingScheduler _scheduler;
    private readonly int _maxAttempts;
    private readonly TimeSpan _baseDelay;

    /// <summary>Creates a loader.</summary>
    public ChunkStreamLoader(IChunkSource source, StreamingScheduler scheduler, int maxAttempts = 3, TimeSpan? baseDelay = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scheduler);
        if (maxAttempts < 1)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, "maxAttempts must be at least 1.");
        }

        TimeSpan delay = baseDelay ?? TimeSpan.FromMilliseconds(50);
        if (delay < TimeSpan.Zero)
        {
            AnimationThrowHelper.ThrowValidation(AnimationErrorCode.ValidationInvalidArgument, "Base delay must not be negative.");
        }

        _source = source;
        _scheduler = scheduler;
        _maxAttempts = maxAttempts;
        _baseDelay = delay;
    }

    /// <summary>
    /// Loads and decodes a chunk. Returns null when the chunk failed permanently;
    /// the scheduler then holds it as <see cref="ChunkStatus.Failed"/> until reset.
    /// Cancellation propagates to the source and no state is recorded.
    /// </summary>
    public async ValueTask<ChunkPayloadDto?> LoadAsync(ChunkRequest request, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            try
            {
                ReadOnlyMemory<byte> bytes = await _source.LoadAsync(request.Key, cancellationToken).ConfigureAwait(false);
                ChunkPayloadDto payload = ChunkCodec.Decode(bytes.Span);
                _scheduler.MarkLoaded(request.Key);
                return payload;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < _maxAttempts && IsTransient(ex))
            {
                await Task.Delay(Backoff(attempt), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsTransient(ex) || ex is AnimationException)
            {
                _scheduler.MarkFailed(request.Key);
                return null;
            }
        }

        return null;
    }

    // A source-side OperationCanceledException (its own internal timeout token,
    // not the caller's) lands here too: the first catch rethrows only when the
    // caller's token fired, so anything reaching this predicate is retryable.
    private static bool IsTransient(Exception ex) => ex is IOException or TimeoutException or OperationCanceledException;

    private TimeSpan Backoff(int attempt)
    {
        double ticks = Math.Min(_baseDelay.Ticks * Math.Pow(2.0, attempt - 1), TimeSpan.FromSeconds(30).Ticks);
        return TimeSpan.FromTicks((long)ticks);
    }
}
