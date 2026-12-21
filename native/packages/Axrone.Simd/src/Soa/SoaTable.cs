namespace Axrone.Simd;

/// <summary>
/// A structure-of-arrays table: one contiguous native slab, partitioned into
/// typed columns described by a <see cref="SoaSchema"/>. The slab is allocated
/// with <see cref="NativeMemory.AlignedAlloc"/> at the alignment reported by
/// <typeparamref name="TAlignment"/>; zeroing and growth behaviour are selected
/// by <typeparamref name="TZeroing"/> and <typeparamref name="TGrowth"/>.
/// </summary>
/// <remarks>
/// <para>Construction sets <see cref="Length"/> equal to the requested capacity:
/// the table is a fixed-size buffer of <c>capacity</c> rows. Use
/// <see cref="SetLength(int)"/> to expose fewer rows and
/// <see cref="EnsureCapacity(int)"/> to grow the allocation.</para>
/// <para>Views captured via <see cref="GetView"/> / <see cref="GetReadOnlyView"/>
/// are invalidated (they throw on next access) by growth, length changes and disposal.</para>
/// <para>The class is intentionally not sealed so same-assembly facades
/// (such as <see cref="SoaTable{TElement}"/>) can bind the default policies;
/// third-party subclassing is not a supported scenario.</para>
/// </remarks>
/// <typeparam name="TAlignment">Slab/column alignment policy.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy for fresh memory.</typeparam>
/// <typeparam name="TGrowth">Capacity growth policy.</typeparam>
public class SoaTable<TAlignment, TZeroing, TGrowth> : ISoaMutableSurface, ISoaNativeOwner, IDisposable
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaSchema _schema;
    private readonly TZeroing _zeroing;
    private readonly TGrowth _growth;
    private readonly int _alignment;
    private readonly bool _external;
    private readonly GCHandle _pin;

    private SoaColumnDescriptor[] _descriptors;
    private SoaSlabState _state;
    private int _length;
    private int _capacity;
    private bool _disposed;

    /// <summary>Creates an owned table over <paramref name="schema"/> with <paramref name="capacity"/> rows (all visible).</summary>
    public unsafe SoaTable(SoaSchema schema, int capacity)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (capacity < 0)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(capacity));
        _zeroing = default;
        _growth = default;
        _alignment = SoaSlabSubstrate.ValidateAlignment(default(TAlignment).Alignment);
        _schema = schema;
        _descriptors = SoaSlabSubstrate.CloneAndLayout(schema, _alignment, capacity, out long totalBytes);
        _state = SoaSlabSubstrate.AllocOwned(totalBytes, _alignment);
        if (totalBytes > 0)
            _zeroing.Zero((void*)_state.Pointer, totalBytes);
        _capacity = capacity;
        _length = capacity;
        _external = false;
        _pin = default;
    }

    /// <summary>Core constructor for external-buffer tables and same-assembly facades.</summary>
    internal SoaTable(SoaSchema schema, SoaColumnDescriptor[] descriptors, SoaSlabState state, int length, int capacity, GCHandle pin)
    {
        _zeroing = default;
        _growth = default;
        _schema = schema;
        _alignment = SoaSlabSubstrate.ValidateAlignment(default(TAlignment).Alignment);
        _descriptors = descriptors;
        _state = state;
        _length = length;
        _capacity = capacity;
        _external = true;
        _pin = pin;
    }

    /// <summary>Gets the number of visible rows.</summary>
    public int Length => _length;

    /// <summary>Gets the allocated row capacity.</summary>
    public int Capacity => _capacity;

    /// <summary>Gets the table schema.</summary>
    public SoaSchema Schema => _schema;

    internal SoaSlabState StateInternal => _state;

    internal int VersionInternal => _state.Version;

    /// <summary>
    /// Wraps an externally owned <paramref name="buffer"/> without copying.
    /// The buffer is pinned for the table's lifetime and released on disposal;
    /// the table never frees it. <paramref name="length"/> rows must fit the
    /// schema layout; external tables cannot grow.
    /// </summary>
    public static SoaTable<TAlignment, TZeroing, TGrowth> FromBuffer(byte[] buffer, SoaSchema schema, int length)
    {
        (SoaColumnDescriptor[] descriptors, SoaSlabState state, GCHandle pin) =
            PrepareExternalBuffer(buffer, schema, default(TAlignment).Alignment, length);
        return new SoaTable<TAlignment, TZeroing, TGrowth>(schema, descriptors, state, length, length, pin);
    }

    internal static (SoaColumnDescriptor[] Descriptors, SoaSlabState State, GCHandle Pin) PrepareExternalBuffer(
        byte[] buffer, SoaSchema schema, int alignment, int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(schema);
        if (length < 0)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(length));
        SoaSlabSubstrate.ValidateAlignment(alignment);
        SoaColumnDescriptor[] descriptors = SoaSlabSubstrate.CloneAndLayout(schema, alignment, length, out long requiredBytes);
        if (buffer.Length < requiredBytes)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(buffer), $"Buffer has {buffer.Length} bytes; the schema layout at {length} rows requires {requiredBytes} bytes.");
        GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        var state = new SoaSlabState((nint)pin.AddrOfPinnedObject(), requiredBytes, ownsMemory: false);
        return (descriptors, state, pin);
    }

    /// <summary>
    /// Grows the allocation to at least <paramref name="requiredCapacity"/> rows
    /// (exact amount decided by the growth policy). Existing rows are preserved;
    /// newly exposed rows follow the zeroing policy. Length is unchanged.
    /// </summary>
    public void EnsureCapacity(int requiredCapacity)
    {
        ThrowIfDisposed();
        if (requiredCapacity < 0)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(requiredCapacity));
        if (requiredCapacity <= _capacity)
            return;
        if (_external)
            SoaThrowHelper.ThrowInvalidOperation("An external-buffer SoA table cannot grow; allocate an owned table instead.");
        int newCapacity = _growth.Grow(_capacity, requiredCapacity);
        if (newCapacity < requiredCapacity)
            newCapacity = requiredCapacity;
        Reallocate(newCapacity);
    }

    /// <summary>
    /// Sets the number of visible rows (at most <see cref="Capacity"/>). Newly
    /// exposed rows are zeroed according to the zeroing policy. Invalidates
    /// previously captured views.
    /// </summary>
    public unsafe void SetLength(int length)
    {
        ThrowIfDisposed();
        if ((uint)length > (uint)_capacity)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(length), $"Length {length} exceeds capacity {_capacity}.");
        if (length > _length)
        {
            foreach (SoaColumnDescriptor descriptor in _descriptors)
            {
                long start = descriptor.Offset + (long)_length * descriptor.ElementSize;
                long count = (long)(length - _length) * descriptor.ElementSize;
                if (count > 0)
                    _zeroing.Zero((void*)(_state.Pointer + start), count);
            }
        }
        _length = length;
        _state.BumpVersion();
    }

    /// <summary>Hides all rows (<see cref="Length"/> becomes 0); capacity is retained.</summary>
    public void Clear() => SetLength(0);

    /// <summary>Returns the writable span of column <paramref name="columnIndex"/> over the visible rows.</summary>
    public unsafe Span<T> GetColumnSpan<T>(int columnIndex) where T : unmanaged
    {
        ThrowIfDisposed();
        SoaColumnDescriptor descriptor = GetDescriptor(columnIndex);
        EnsureColumnType<T>(descriptor, columnIndex);
        return new Span<T>((void*)(_state.Pointer + descriptor.Offset), _length);
    }

    /// <summary>Returns the writable span of the given schema column over the visible rows.</summary>
    public Span<T> GetColumnSpan<T>(SoaColumn<T> column) where T : unmanaged
        => GetColumnSpan<T>(_schema.ResolveIndex(column));

    /// <inheritdoc />
    public Span<T> GetColumn<T>(int columnIndex) where T : unmanaged
        => GetColumnSpan<T>(columnIndex);

    /// <inheritdoc />
    public Span<T> GetColumn<T>(SoaColumn<T> column) where T : unmanaged
        => GetColumnSpan<T>(column);

    /// <inheritdoc />
    public ReadOnlySpan<T> GetColumnReadOnly<T>(int columnIndex) where T : unmanaged
        => GetColumnSpan<T>(columnIndex);

    /// <inheritdoc />
    public ReadOnlySpan<T> GetColumnReadOnly<T>(SoaColumn<T> column) where T : unmanaged
        => GetColumnSpan<T>(column);

    /// <summary>
    /// Returns the raw native pointer of a column. Dangerous: the pointer
    /// dangles after growth/disposal and bypasses every bounds check. Prefer
    /// spans; this exists for same-assembly interop only.
    /// </summary>
    internal unsafe void* GetColumnPtr<T>(SoaColumn<T> column) where T : unmanaged
    {
        ThrowIfDisposed();
        SoaColumnDescriptor descriptor = GetDescriptor(_schema.ResolveIndex(column));
        EnsureColumnType<T>(descriptor, column.Index);
        return (void*)(_state.Pointer + descriptor.Offset);
    }

    /// <summary>Captures a mutable view. The view goes stale on the next structural change.</summary>
    public SoaView<TAlignment, TZeroing, TGrowth> GetView()
    {
        ThrowIfDisposed();
        return new SoaView<TAlignment, TZeroing, TGrowth>(this);
    }

    /// <summary>Captures a read-only view. The view goes stale on the next structural change.</summary>
    public SoaReadOnlyView<TAlignment, TZeroing, TGrowth> GetReadOnlyView()
    {
        ThrowIfDisposed();
        return new SoaReadOnlyView<TAlignment, TZeroing, TGrowth>(this);
    }

    /// <inheritdoc />
    ~SoaTable() => Dispose(false);

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the slab (owned) or unpins the external buffer.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;
        _disposed = true;
        _state.IsDisposed = true;
        _state.BumpVersion();
        if (_pin.IsAllocated)
            _pin.Free();
        SoaSlabSubstrate.FreeOwned(_state);
    }

    nint ISoaNativeOwner.NativePointer => _state.Pointer;

    long ISoaNativeOwner.NativeByteLength => _state.ByteLength;

    bool ISoaNativeOwner.OwnsNativeMemory => _state.OwnsMemory;

    private unsafe void Reallocate(int newCapacity)
    {
        SoaColumnDescriptor[] newDescriptors = SoaSlabSubstrate.CloneAndLayout(_schema, _alignment, newCapacity, out long newBytes);
        SoaSlabState newState = SoaSlabSubstrate.AllocOwned(newBytes, _alignment);
        void* newBase = (void*)newState.Pointer;
        void* oldBase = (void*)_state.Pointer;

        int copyRows = Math.Min(_capacity, newCapacity);
        if (copyRows > 0)
        {
            for (int i = 0; i < _descriptors.Length; i++)
            {
                long bytes = (long)copyRows * _descriptors[i].ElementSize;
                SoaSlabSubstrate.CopyBlock(
                    (byte*)newBase + newDescriptors[i].Offset,
                    (byte*)oldBase + _descriptors[i].Offset,
                    bytes);
            }
        }

        // Zero the newly exposed row range of every column (policy may no-op).
        if (newCapacity > _capacity)
        {
            for (int i = 0; i < newDescriptors.Length; i++)
            {
                long start = newDescriptors[i].Offset + (long)_capacity * newDescriptors[i].ElementSize;
                long count = (long)(newCapacity - _capacity) * newDescriptors[i].ElementSize;
                if (count > 0)
                    _zeroing.Zero((byte*)newBase + start, count);
            }
        }

        SoaSlabState oldState = _state;
        _descriptors = newDescriptors;
        _state = newState;
        _capacity = newCapacity;
        oldState.IsDisposed = true;
        oldState.BumpVersion();
        SoaSlabSubstrate.FreeOwned(oldState);
        newState.BumpVersion();
    }

    private SoaColumnDescriptor GetDescriptor(int columnIndex)
    {
        if ((uint)columnIndex >= (uint)_descriptors.Length)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(columnIndex), $"Table has {_descriptors.Length} columns; index {columnIndex} is out of range.");
        return _descriptors[columnIndex];
    }

    private static void EnsureColumnType<T>(SoaColumnDescriptor descriptor, int columnIndex) where T : unmanaged
    {
        if (descriptor.TypeId != ColumnTypeId<T>.Id || descriptor.ElementType != typeof(T))
            SoaThrowHelper.ThrowInvalidOperation($"Column '{descriptor.Name}' (index {columnIndex}) contains {descriptor.ElementType.Name}, not {typeof(T).Name}.");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            SoaThrowHelper.ThrowObjectDisposed("SoaTable");
    }
}
