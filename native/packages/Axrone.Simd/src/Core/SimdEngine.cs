namespace Axrone.Simd;

/// <summary>
/// Point-in-time arena position used for rollback. Valid only for the engine
/// and epoch that minted it.
/// </summary>
public readonly struct SimdCheckpoint
{
    internal readonly ulong EngineId;
    internal readonly ulong Epoch;
    internal readonly int SlabIndex;
    internal readonly uint Offset;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SimdCheckpoint(ulong engineId, ulong epoch, int slabIndex, uint offset)
    {
        EngineId = engineId;
        Epoch = epoch;
        SlabIndex = slabIndex;
        Offset = offset;
    }

    /// <summary>Gets a value indicating whether this is a default (invalid) checkpoint.</summary>
    public bool IsDefault => EngineId == 0 || Epoch == 0;
}

/// <summary>Epoch-stamped raw pointer handle minted by <see cref="SimdEngine{TWidth,TMemory,TMath}.AllocateHandle{T}"/>.</summary>
public readonly unsafe struct SimdVectorHandle<T> where T : unmanaged
{
    internal readonly ulong EngineId;
    internal readonly ulong Epoch;
    internal readonly T* Pointer;

    /// <summary>Gets the element count.</summary>
    public readonly int Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SimdVectorHandle(ulong engineId, ulong epoch, T* pointer, int length)
    {
        EngineId = engineId;
        Epoch = epoch;
        Pointer = pointer;
        Length = length;
    }

    /// <summary>Gets a value indicating whether this is a default (invalid) handle.</summary>
    public bool IsNull => EngineId == 0 || Epoch == 0;

    /// <summary>Gets a value indicating whether the handle covers zero elements.</summary>
    public bool IsEmpty => Length == 0;
}

/// <summary>Ref-struct view over a span with byte-source convenience accessors.</summary>
public readonly ref struct SimdVectorSpan<T> : ISimdByteSource where T : unmanaged
{
    private readonly Span<T> _span;

    /// <summary>Wraps an existing span.</summary>
    public SimdVectorSpan(Span<T> span)
    {
        _span = span;
    }

    /// <summary>Gets an empty view.</summary>
    public static SimdVectorSpan<T> Empty => default;

    /// <summary>Gets the writable span.</summary>
    public Span<T> Span => _span;

    /// <summary>Gets the read-only span.</summary>
    public ReadOnlySpan<T> ReadOnlySpan => _span;

    /// <inheritdoc />
    public int ElementCount => _span.Length;

    /// <inheritdoc />
    public int ByteLength => MemoryMarshal.AsBytes(_span).Length;

    /// <inheritdoc />
    public unsafe bool IsAligned64
    {
        get
        {
            if (_span.IsEmpty)
                return true;

            fixed (T* ptr = _span)
                return SimdMemoryAbi.IsAligned(ptr, SimdMemoryAbi.MaxAlignment);
        }
    }

    /// <inheritdoc />
    public ReadOnlySpan<byte> AsBytes() => MemoryMarshal.AsBytes(_span);

    /// <summary>Fills every element with <paramref name="value"/>.</summary>
    public void Fill(T value) => _span.Fill(value);

    /// <summary>Zeroes every element.</summary>
    public void Clear() => _span.Clear();
}

/// <summary>
/// LIFO scratch scope. Disposing rewinds the arena to the scope entry point
/// and invalidates every handle minted inside it. Out-of-order disposal throws.
/// </summary>
public ref struct SimdScratchScope
{
    private ref ScratchArena _arena;
    private ScopeEntry _frame;
    private bool _active;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal SimdScratchScope(ref ScratchArena arena)
    {
        _arena = ref arena;
        _frame = arena.EnterScope();
        _active = true;
    }

    /// <summary>Gets a value indicating whether the scope is still active.</summary>
    public readonly bool IsActive => _active;

    /// <summary>Exits the scope, rewinding the arena and invalidating inner handles.</summary>
    public void Dispose()
    {
        if (!_active)
            return;

        _active = false;
        _arena.ExitScope(in _frame);
    }
}

/// <summary>
/// Policy-parameterized SIMD engine: bump allocation from a
/// <see cref="ScratchArena"/> plus span kernels delegated to
/// <see cref="SimdVectorDriver"/> and <see cref="SimdByteDriver"/>.
/// Allocation lifetimes are epoch-scoped (see <see cref="SimdScratchScope"/>);
/// the engine instance itself is not thread-safe.
/// </summary>
/// <typeparam name="TWidth">Width cap policy.</typeparam>
/// <typeparam name="TMemory">Memory behaviour policy.</typeparam>
/// <typeparam name="TMath">Math semantics policy.</typeparam>
public unsafe class SimdEngine<TWidth, TMemory, TMath> : IDisposable
    where TWidth : struct, ISimdWidthPolicy
    where TMemory : struct, ISimdMemoryPolicy
    where TMath : struct, ISimdMathPolicy
{
    private ScratchArena _arena;

    /// <summary>Creates an engine with the default slab size.</summary>
    public SimdEngine()
        : this((int)SimdMemoryAbi.DefaultSlabBytes)
    {
    }

    /// <summary>Creates an engine whose first slab is at least <paramref name="initialSlabBytes"/> bytes.</summary>
    public SimdEngine(int initialSlabBytes)
    {
        _arena = ScratchArena.Create(initialSlabBytes);
    }

    /// <summary>Gets a value indicating whether allocations are zero-filled by policy.</summary>
    public static bool GuaranteesZeroedAllocations => TMemory.ZeroOnAllocate;

    /// <summary>Gets the preferred allocation alignment in bytes.</summary>
    public static int PreferredAlignmentBytes => TWidth.PreferredAlignment;

    /// <summary>Gets a value indicating whether the engine is disposed.</summary>
    public bool IsDisposed => Volatile.Read(ref _arena.Disposed) != 0;

    /// <summary>Gets the total native bytes allocated by the arena.</summary>
    public long TotalAllocatedBytes => (long)_arena.TotalAllocatedBytes;

    /// <summary>Gets the currently committed arena bytes.</summary>
    public long UsedBytes => (long)_arena.ComputeUsedBytes();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryAllocateCore<T>(int count, bool zeroMemory, out T* ptr, out int failureCode) where T : unmanaged
    {
        nuint align = SimdMemoryAbi.AlignOf<T>();
        nuint prefAlign = (nuint)TWidth.PreferredAlignment;
        if (prefAlign > align)
            align = prefAlign;

        nuint maxElems = (SimdMemoryAbi.MaxAllocationBytes - align) / (nuint)sizeof(T);
        int maxCount = maxElems > int.MaxValue ? int.MaxValue : (int)maxElems;

        if ((uint)(count - 1) >= (uint)maxCount)
            return TryAllocateSlowBoundary(count, align, maxCount, zeroMemory, out ptr, out failureCode);

        nuint byteLen = (nuint)count * (nuint)sizeof(T);
        nuint pad = SimdMemoryAbi.PaddingFor(_arena.Cursor, align);
        nuint total = pad + byteLen;
        nuint avail = (nuint)(_arena.SlabEnd - _arena.Cursor);

        if (total <= avail)
        {
            byte* allocated = _arena.Cursor + pad;
            _arena.Cursor = allocated + byteLen;
            if (zeroMemory)
                NativeMemory.Clear(allocated, byteLen);

            ptr = (T*)allocated;
            failureCode = 0;
            return true;
        }

        return TryAllocateFromArenaSlow(byteLen, align, zeroMemory, out ptr, out failureCode);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAllocateSlowBoundary<T>(int count, nuint align, int maxCount, bool zeroMemory, out T* ptr, out int failureCode) where T : unmanaged
    {
        if (Volatile.Read(ref _arena.Disposed) != 0)
        {
            ptr = null;
            failureCode = 1;
            return false;
        }

        if (count == 0)
        {
            ptr = null;
            failureCode = 0;
            return true;
        }

        if (count < 0 || count > maxCount)
        {
            ptr = null;
            failureCode = 2;
            return false;
        }

        return TryAllocateFromArenaSlow((nuint)count * (nuint)sizeof(T), align, zeroMemory, out ptr, out failureCode);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAllocateFromArenaSlow<T>(nuint byteLen, nuint align, bool zeroMemory, out T* ptr, out int failureCode) where T : unmanaged
    {
        byte* raw = _arena.AllocateSlow(byteLen, align, zeroMemory, out failureCode);
        ptr = (T*)raw;
        return failureCode == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ThrowAllocationFailure(int failureCode)
    {
        if (failureCode == 1)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        SimdThrowHelper.ThrowNegativeCount("count");
    }

    /// <summary>Allocates <paramref name="count"/> elements (zero-filled when the memory policy says so).</summary>
    public Span<T> Allocate<T>(int count) where T : unmanaged
    {
        if (!TryAllocateCore<T>(count, TMemory.ZeroOnAllocate, out T* ptr, out int failure))
            ThrowAllocationFailure(failure);

        return count == 0 ? Span<T>.Empty : new Span<T>(ptr, count);
    }

    /// <summary>Allocates <paramref name="count"/> zero-filled elements regardless of policy.</summary>
    public Span<T> AllocateZeroed<T>(int count) where T : unmanaged
    {
        if (!TryAllocateCore<T>(count, zeroMemory: true, out T* ptr, out int failure))
            ThrowAllocationFailure(failure);

        return count == 0 ? Span<T>.Empty : new Span<T>(ptr, count);
    }

    /// <summary>Attempts an allocation; returns false instead of throwing on bad counts or disposal.</summary>
    public bool TryAllocate<T>(int count, out Span<T> buffer) where T : unmanaged
    {
        if (!TryAllocateCore<T>(count, TMemory.ZeroOnAllocate, out T* ptr, out _))
        {
            buffer = Span<T>.Empty;
            return false;
        }

        buffer = count == 0 ? Span<T>.Empty : new Span<T>(ptr, count);
        return true;
    }

    /// <summary>Allocates and wraps the result in a <see cref="SimdVectorSpan{T}"/> view.</summary>
    public SimdVectorSpan<T> AllocateView<T>(int count) where T : unmanaged
        => new(Allocate<T>(count));

    /// <summary>Allocates and returns an epoch-stamped handle for later resolution.</summary>
    public SimdVectorHandle<T> AllocateHandle<T>(int count) where T : unmanaged
    {
        if (!TryAllocateCore<T>(count, TMemory.ZeroOnAllocate, out T* ptr, out int failure))
            ThrowAllocationFailure(failure);

        return new SimdVectorHandle<T>(_arena.EngineId, _arena.Epoch, ptr, count);
    }

    /// <summary>Allocates and returns the raw pointer. The pointer is only valid within the current epoch.</summary>
    public T* AllocatePtr<T>(int count) where T : unmanaged
    {
        if (!TryAllocateCore<T>(count, TMemory.ZeroOnAllocate, out T* ptr, out int failure))
            ThrowAllocationFailure(failure);

        return ptr;
    }

    /// <summary>Resolves a handle if it still belongs to the current epoch.</summary>
    public bool TryResolve<T>(SimdVectorHandle<T> handle, out Span<T> span) where T : unmanaged
    {
        if (Volatile.Read(ref _arena.Disposed) != 0 ||
            handle.EngineId != _arena.EngineId ||
            handle.Epoch == 0 ||
            handle.Epoch != _arena.Epoch)
        {
            span = Span<T>.Empty;
            return false;
        }

        span = handle.Length == 0 ? Span<T>.Empty : new Span<T>(handle.Pointer, handle.Length);
        return true;
    }

    /// <summary>Resolves a handle or throws <see cref="InvalidOperationException"/>.</summary>
    public Span<T> Resolve<T>(SimdVectorHandle<T> handle) where T : unmanaged
    {
        if (!TryResolve(handle, out Span<T> span))
            SimdThrowHelper.ThrowInvalidHandle();

        return span;
    }

    /// <summary>Begins a LIFO scratch scope.</summary>
    public SimdScratchScope BeginScope() => new(ref _arena);

    /// <summary>Captures a rollback checkpoint.</summary>
    public SimdCheckpoint CaptureCheckpoint() => _arena.CaptureCheckpoint();

    /// <summary>Rolls the arena back to <paramref name="checkpoint"/>, invalidating later handles.</summary>
    public void Rollback(SimdCheckpoint checkpoint) => _arena.Rollback(checkpoint);

    /// <summary>Rewinds the arena to the first slab and invalidates all handles.</summary>
    public void Reset() => _arena.Reset();

    /// <summary>Frees slabs beyond the active slab.</summary>
    public void TrimExcess() => _arena.TrimExcess();

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the arena. Derived types override only to add managed resources.</summary>
    protected virtual void Dispose(bool disposing)
    {
        _arena.Dispose();
    }

    /// <summary>Sums all elements.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Sum<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceUnary<TWidth, T, SumAggregateOp<T>>(source);

    /// <summary>Sums squared elements.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T SumOfSquares<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceUnary<TWidth, T, SumOfSquaresAggregateOp<T, TMath>>(source);

    /// <summary>Sums absolute elements.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T SumOfAbs<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceUnary<TWidth, T, SumOfAbsAggregateOp<T>>(source);

    /// <summary>Euclidean norm (sqrt of sum of squares).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T NormL2<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>, IRootFunctions<T>
        => T.Sqrt(SumOfSquares(source));

    /// <summary>Minimum element. Throws on empty input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Min<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceUnary<TWidth, T, MinAggregateOp<T, TMath>>(source);

    /// <summary>Maximum element. Throws on empty input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Max<T>(ReadOnlySpan<T> source) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceUnary<TWidth, T, MaxAggregateOp<T, TMath>>(source);

    /// <summary>Dot product of two equal-length spans.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Dot<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceBinary<TWidth, T, DotAggregateOp<T, TMath>>(left, right);

    /// <summary>Squared Euclidean distance between two equal-length spans.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T DistanceSquared<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceBinary<TWidth, T, DistanceSquaredAggregateOp<T, TMath>>(left, right);

    /// <summary>Euclidean distance between two equal-length spans.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Distance<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right) where T : unmanaged, INumber<T>, IRootFunctions<T>
        => T.Sqrt(DistanceSquared(left, right));

    /// <summary>Manhattan distance between two equal-length spans.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ManhattanDistance<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right) where T : unmanaged, INumber<T>
        => SimdVectorDriver.ReduceBinary<TWidth, T, ManhattanDistanceAggregateOp<T>>(left, right);

    /// <summary>Cosine similarity (0 for zero-length or degenerate input).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T CosineSimilarity<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
        where T : unmanaged, IFloatingPointIeee754<T>
        => SimdVectorDriver.CosineSimilarity<TWidth, T, TMath>(left, right);

    /// <summary>Element-wise addition.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, AddOp<T>>(left, right, destination);

    /// <summary>Element-wise subtraction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Subtract<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, SubtractOp<T>>(left, right, destination);

    /// <summary>Element-wise multiplication.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Multiply<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, MultiplyOp<T>>(left, right, destination);

    /// <summary>Element-wise division.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Divide<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, DivideOp<T>>(left, right, destination);

    /// <summary>Element-wise minimum.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Min<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, MinOp<T, TMath>>(left, right, destination);

    /// <summary>Element-wise maximum.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Max<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Binary<TWidth, T, MaxOp<T, TMath>>(left, right, destination);

    /// <summary>Element-wise absolute value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Abs<T>(ReadOnlySpan<T> source, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Unary<TWidth, T, AbsOp<T>>(source, destination);

    /// <summary>Element-wise negation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Negate<T>(ReadOnlySpan<T> source, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Unary<TWidth, T, NegateOp<T>>(source, destination);

    /// <summary>Element-wise square root.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Sqrt<T>(ReadOnlySpan<T> source, Span<T> destination) where T : unmanaged, IRootFunctions<T>
        => SimdVectorDriver.Unary<TWidth, T, SqrtOp<T>>(source, destination);

    /// <summary>Element-wise scaling by a scalar.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Scale<T>(ReadOnlySpan<T> source, T scalar, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.UnaryScalar<TWidth, T, ScaleOp<T>>(source, scalar, T.Zero, destination);

    /// <summary>Element-wise scalar addition.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddScalar<T>(ReadOnlySpan<T> source, T scalar, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.UnaryScalar<TWidth, T, AddScalarOp<T>>(source, scalar, T.Zero, destination);

    /// <summary>Element-wise multiply-add with scale and bias scalars.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MultiplyAddScalar<T>(ReadOnlySpan<T> source, T scale, T bias, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.UnaryScalar<TWidth, T, MultiplyAddScalarOp<T, TMath>>(source, scale, bias, destination);

    /// <summary>Element-wise clamp into [<paramref name="min"/>, <paramref name="max"/>].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clamp<T>(ReadOnlySpan<T> source, T min, T max, Span<T> destination) where T : unmanaged, INumber<T>
    {
        if (min > max)
            throw new ArgumentException("Minimum must not exceed maximum.", nameof(min));

        SimdVectorDriver.UnaryScalar<TWidth, T, ClampOp<T, TMath>>(source, min, max, destination);
    }

    /// <summary><c>destination = alpha * x + y</c> element-wise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Axpy<T>(T alpha, ReadOnlySpan<T> x, ReadOnlySpan<T> y, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.BinaryScalar<TWidth, T, AxpyOp<T, TMath>>(x, y, alpha, destination);

    /// <summary>Linear interpolation <c>x + t * (y - x)</c> element-wise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Lerp<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, T t, Span<T> destination) where T : unmanaged, IFloatingPointIeee754<T>
        => SimdVectorDriver.BinaryScalar<TWidth, T, LerpOp<T, TMath>>(x, y, t, destination);

    /// <summary>Fused multiply-add <c>a * b + c</c> element-wise.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FusedMultiplyAdd<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b, ReadOnlySpan<T> c, Span<T> destination) where T : unmanaged, INumber<T>
        => SimdVectorDriver.Ternary<TWidth, T, FmaOp<T, TMath>>(a, b, c, destination);

    /// <summary>Sum over a raw pointer range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Sum<T>(T* source, int count) where T : unmanaged, INumber<T>
    {
        ValidatePointerInput(source, count, nameof(source));
        return Sum(new ReadOnlySpan<T>(source, count));
    }

    /// <summary>Dot product over raw pointer ranges.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Dot<T>(T* left, T* right, int count) where T : unmanaged, INumber<T>
    {
        ValidatePointerInput(left, count, nameof(left));
        ValidatePointerInput(right, count, nameof(right));
        return Dot(new ReadOnlySpan<T>(left, count), new ReadOnlySpan<T>(right, count));
    }

    /// <summary>Element-wise addition over raw pointer ranges.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add<T>(T* left, T* right, T* destination, int count) where T : unmanaged, INumber<T>
    {
        ValidatePointerInput(left, count, nameof(left));
        ValidatePointerInput(right, count, nameof(right));
        ValidatePointerInput(destination, count, nameof(destination));
        Add(new ReadOnlySpan<T>(left, count), new ReadOnlySpan<T>(right, count), new Span<T>(destination, count));
    }

    /// <summary>Axpy over raw pointer ranges.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Axpy<T>(T alpha, T* x, T* y, T* destination, int count) where T : unmanaged, INumber<T>
    {
        ValidatePointerInput(x, count, nameof(x));
        ValidatePointerInput(y, count, nameof(y));
        ValidatePointerInput(destination, count, nameof(destination));
        Axpy(alpha, new ReadOnlySpan<T>(x, count), new ReadOnlySpan<T>(y, count), new Span<T>(destination, count));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ValidatePointerInput(void* ptr, int count, string paramName)
    {
        if (count < 0)
            SimdThrowHelper.ThrowNegativeCount(nameof(count));

        if (count > 0 && ptr is null)
            SimdThrowHelper.ThrowNullPointer(paramName);
    }

    /// <summary>First index of <paramref name="value"/> in <paramref name="source"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOfByte(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.IndexOfByte<TWidth>(source, value);

    /// <summary>Last index of <paramref name="value"/> in <paramref name="source"/>, or -1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int LastIndexOfByte(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.LastIndexOfByte<TWidth>(source, value);

    /// <summary>Occurrences of <paramref name="value"/> in <paramref name="source"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CountByte(ReadOnlySpan<byte> source, byte value)
        => SimdByteDriver.CountByte<TWidth>(source, value);

    /// <summary>Byte-span equality.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool EqualsBytes(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
        => SimdByteDriver.EqualsBytes<TWidth>(left, right);

    /// <summary>Xor checksum over all bytes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte XorChecksum(ReadOnlySpan<byte> source)
        => SimdByteDriver.XorChecksum<TWidth>(source);

    /// <summary>Total set bits in the span.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long PopCountBytes(ReadOnlySpan<byte> source)
        => SimdByteDriver.PopCountBytes<TWidth>(source);
}

/// <summary>
/// Default-policy engine facade: widest tiers, default memory behaviour,
/// strict math. Prefer the generic form when tier or allocation semantics
/// must be pinned at compile time.
/// </summary>
public sealed class SimdEngine : SimdEngine<MaxWidthPolicy, DefaultMemoryPolicy, StrictMathPolicy>
{
    internal static readonly SimdEngine Shared = new(initialSlabBytes: 64);

    /// <summary>Creates an engine with the default slab size.</summary>
    public SimdEngine()
    {
    }

    /// <summary>Creates an engine whose first slab is at least <paramref name="initialSlabBytes"/> bytes.</summary>
    public SimdEngine(int initialSlabBytes)
        : base(initialSlabBytes)
    {
    }

    /// <summary>Creates an aligned, fast-math AVX-512/256 engine.</summary>
    public static SimdEngine<MaxWidthPolicy, AlignedMemoryPolicy, FastMathPolicy> CreateAlignedFast(int initialSlabBytes = 64 * 1024)
        => new(initialSlabBytes);

    /// <summary>Creates a streaming-store engine (aligned loads, non-temporal stores).</summary>
    public static SimdEngine<MaxWidthPolicy, StreamingMemoryPolicy, FastMathPolicy> CreateStreaming(int initialSlabBytes = 64 * 1024)
        => new(initialSlabBytes);

    /// <summary>Creates a zeroed, AVX2-capped, strict-math engine.</summary>
    public static SimdEngine<Avx2WidthPolicy, ZeroedAlignedMemoryPolicy, StrictMathPolicy> CreateZeroedAvx256(int initialSlabBytes = 64 * 1024)
        => new(initialSlabBytes);

    /// <summary>Creates a scalar-only engine (deterministic reference semantics).</summary>
    public static SimdEngine<ScalarWidthPolicy, DefaultMemoryPolicy, StrictMathPolicy> CreateScalarFallback(int initialSlabBytes = 64 * 1024)
        => new(initialSlabBytes);
}
