namespace Axrone.Physics3D;

using System.Runtime.CompilerServices;
using System.Threading;

/// <summary>
/// Persistent zero-allocation worker pool for intra-step physics parallelism.
/// Uses an atomic generation counter with a brief spin window before falling back
/// to <see cref="ManualResetEventSlim"/>, avoiding per-pass ThreadPool/Parallel.For overhead.
/// </summary>
internal sealed unsafe class PhysicsJobSystem : IDisposable
{
    private readonly int _workerCount;
    private readonly Thread[] _threads;
    private readonly ManualResetEventSlim _wakeEvent = new(false);
    private readonly ManualResetEventSlim _doneEvent = new(false);

    private int _generation;
    private int _completedWorkers;
    private volatile bool _disposed;
    private delegate*<object?, int, int, void> _callback;
    private object? _state;

    public PhysicsJobSystem(int workerCount)
    {
        _workerCount = Math.Clamp(workerCount, 1, 8);
        int bgCount = _workerCount - 1;
        _threads = new Thread[bgCount];
        for (int i = 0; i < bgCount; i++)
        {
            int workerIndex = i + 1;
            var thread = new Thread(() => WorkerLoop(workerIndex))
            {
                IsBackground = true,
                Name = $"Axrone.Physics3D.Worker.{workerIndex}",
            };
            _threads[i] = thread;
            thread.Start();
        }
    }

    public int WorkerCount => _workerCount;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispatch(delegate*<object?, int, int, void> callback, object? state)
    {
        if (_workerCount <= 1 || _threads.Length == 0)
        {
            callback(state, 0, 1);
            return;
        }

        _callback = callback;
        _state = state;
        Volatile.Write(ref _completedWorkers, 0);
        _doneEvent.Reset();

        // Publish new generation and wake any sleeping workers.
        Interlocked.Increment(ref _generation);
        _wakeEvent.Set();

        // Calling thread executes slice 0.
        callback(state, 0, _workerCount);

        int bgCount = _threads.Length;
        if (Volatile.Read(ref _completedWorkers) < bgCount)
        {
            SpinWait spin = default;
            for (int i = 0; i < 64 && Volatile.Read(ref _completedWorkers) < bgCount; i++)
            {
                spin.SpinOnce(-1);
            }

            if (Volatile.Read(ref _completedWorkers) < bgCount)
            {
                _doneEvent.Wait();
            }
        }

        _wakeEvent.Reset();
    }

    private void WorkerLoop(int workerIndex)
    {
        int seenGen = 0;
        int bgCount = _threads.Length;

        while (!_disposed)
        {
            int currentGen = Volatile.Read(ref _generation);
            if (currentGen == seenGen)
            {
                _wakeEvent.Wait();
                continue;
            }

            if (_disposed)
            {
                break;
            }

            seenGen = currentGen;
            delegate*<object?, int, int, void> cb = _callback;
            object? state = _state;
            if (cb != null)
            {
                cb(state, workerIndex, _workerCount);
            }

            if (Interlocked.Increment(ref _completedWorkers) == bgCount)
            {
                _doneEvent.Set();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wakeEvent.Set();
        for (int i = 0; i < _threads.Length; i++)
        {
            _threads[i].Join();
        }

        _wakeEvent.Dispose();
        _doneEvent.Dispose();
    }
}

/// <summary>Reusable dispatch state for parallel contact-island solving.</summary>
internal sealed class Solver3DJobState
{
    public BodyStore? Bodies;
    public object? Rented;
    public int[]? IslandOffsets;
    public int[]? Ordered;
    public int IslandCount;
    public int Iterations;
    public int NextIsland;
}

/// <summary>Reusable dispatch state for parallel joint-island solving.</summary>
internal sealed class JointJobState
{
    public BodyStore? Bodies;
    public JointStore? Joints;
    public object? DistArray;
    public object? BallArray;
    public int DistCount;
    public int[]? IslandOffsets;
    public int[]? Ordered;
    public int IslandCount;
    public int Iterations;
    public int NextIsland;
}
