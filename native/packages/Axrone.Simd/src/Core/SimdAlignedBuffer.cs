namespace Axrone.Simd;

/// <summary>
/// Individually owned, 64-byte aligned native buffer with explicit lifetime.
/// Unlike arena allocations this memory is freed only on disposal; prefer the
/// arena for frame-temporary storage.
/// </summary>
/// <typeparam name="T">Element type.</typeparam>
public sealed unsafe class SimdAlignedBuffer<T> : ISimdByteSource, IDisposable where T : unmanaged
{
    private T* _ptr;
    private readonly int _length;
    private readonly int _byteLength;
    private int _disposed;

    /// <summary>Allocates <paramref name="length"/> elements, optionally zero-filled.</summary>
    public SimdAlignedBuffer(int length, bool zeroMemory = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        if (length == 0)
        {
            _ptr = null;
            _length = 0;
            _byteLength = 0;
            return;
        }

        if (!SimdMemoryAbi.TryMultiply((nuint)length, (nuint)sizeof(T), out nuint rawBytes) ||
            rawBytes > SimdMemoryAbi.MaxAllocationBytes ||
            !SimdMemoryAbi.TryAlignUp(rawBytes, SimdMemoryAbi.MaxAlignment, out nuint allocBytes) ||
            allocBytes > SimdMemoryAbi.MaxAllocationBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        _ptr = (T*)NativeBlockAllocator.AllocAligned(allocBytes, SimdMemoryAbi.MaxAlignment, zeroMemory);
        _length = length;
        _byteLength = (int)rawBytes;
    }

    /// <summary>Releases the buffer if the owner forgets to dispose.</summary>
    ~SimdAlignedBuffer() => DisposeCore();

    /// <summary>Gets a value indicating whether the buffer is disposed.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <inheritdoc />
    public int ElementCount => Volatile.Read(ref _disposed) == 0 ? _length : 0;

    /// <inheritdoc />
    public int ByteLength => Volatile.Read(ref _disposed) == 0 ? _byteLength : 0;

    /// <inheritdoc />
    public bool IsAligned64 => true;

    /// <summary>Gets the raw element address. Throws after disposal.</summary>
    public T* Address
    {
        get
        {
            if (Volatile.Read(ref _disposed) != 0)
                SimdThrowHelper.ThrowObjectDisposed(nameof(SimdAlignedBuffer<T>));

            return _ptr;
        }
    }

    /// <summary>Gets the element span. Throws after disposal.</summary>
    public Span<T> Span
    {
        get
        {
            if (Volatile.Read(ref _disposed) != 0)
                SimdThrowHelper.ThrowObjectDisposed(nameof(SimdAlignedBuffer<T>));

            return _length == 0 ? Span<T>.Empty : new Span<T>(_ptr, _length);
        }
    }

    /// <summary>Wraps the span in a <see cref="SimdVectorSpan{T}"/> view.</summary>
    public SimdVectorSpan<T> AsView() => new(Span);

    /// <inheritdoc />
    public ReadOnlySpan<byte> AsBytes()
    {
        if (Volatile.Read(ref _disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdAlignedBuffer<T>));

        return _byteLength == 0 ? ReadOnlySpan<byte>.Empty : new ReadOnlySpan<byte>(_ptr, _byteLength);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        DisposeCore();
        GC.SuppressFinalize(this);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DisposeCore()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        T* ptr = _ptr;
        _ptr = null;
        if (ptr != null && _byteLength > 0 &&
            SimdMemoryAbi.TryAlignUp((nuint)_byteLength, SimdMemoryAbi.MaxAlignment, out nuint allocBytes))
        {
            NativeBlockAllocator.FreeAligned(ptr, allocBytes);
        }
    }
}
