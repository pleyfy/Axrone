namespace Axrone.Simd;

/// <summary>
/// Mutable snapshot view over a <see cref="SoaTable{TAlignment,TZeroing,TGrowth}"/>.
/// The view pins the slab state and its structural version; after growth,
/// length changes or disposal every access throws instead of reading stale
/// or freed memory. Capture a fresh view after structural changes.
/// </summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public readonly struct SoaView<TAlignment, TZeroing, TGrowth> : ISoaMutableSurface
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaTable<TAlignment, TZeroing, TGrowth>? _table;
    private readonly SoaSlabState? _state;
    private readonly int _version;
    private readonly int _length;

    internal SoaView(SoaTable<TAlignment, TZeroing, TGrowth> table)
    {
        _table = table;
        _state = table.StateInternal;
        _version = table.VersionInternal;
        _length = table.Length;
    }

    /// <summary>Gets the row count captured with this view (0 for a default view).</summary>
    public int Length => _length;

    internal SoaTable<TAlignment, TZeroing, TGrowth>? TableInternal => _table;

    internal SoaSlabState? StateInternal => _state;

    internal int VersionInternal => _version;

    /// <summary>Gets the source schema.</summary>
    public SoaSchema Schema
    {
        get
        {
            SoaViewHelper.ValidateState(_state, _version);
            return _table!.Schema;
        }
    }

    /// <summary>Returns the writable span of column <paramref name="columnIndex"/>.</summary>
    public Span<T> GetColumn<T>(int columnIndex) where T : unmanaged
    {
        SoaViewHelper.ValidateState(_state, _version);
        return _table!.GetColumnSpan<T>(columnIndex);
    }

    /// <summary>Returns the writable span of the given schema column.</summary>
    public Span<T> GetColumn<T>(SoaColumn<T> column) where T : unmanaged
    {
        SoaViewHelper.ValidateState(_state, _version);
        return _table!.GetColumnSpan<T>(column);
    }

    /// <inheritdoc />
    public ReadOnlySpan<T> GetColumnReadOnly<T>(int columnIndex) where T : unmanaged
        => GetColumn<T>(columnIndex);

    /// <inheritdoc />
    public ReadOnlySpan<T> GetColumnReadOnly<T>(SoaColumn<T> column) where T : unmanaged
        => GetColumn<T>(column);

    /// <summary>Returns a row accessor for <paramref name="index"/> after bounds and freshness checks.</summary>
    public SoaRowRef<TAlignment, TZeroing, TGrowth> GetRow(int index)
    {
        SoaViewHelper.ValidateAccess(_state, _version, index, _length);
        return new SoaRowRef<TAlignment, TZeroing, TGrowth>(this, index);
    }

    /// <summary>Enumerates rows in order; staleness is checked per row access.</summary>
    public SoaRowEnumerator<TAlignment, TZeroing, TGrowth> GetEnumerator()
        => new(this);
}

/// <summary>Read-only counterpart of <see cref="SoaView{TAlignment,TZeroing,TGrowth}"/>.</summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public readonly struct SoaReadOnlyView<TAlignment, TZeroing, TGrowth> : ISoaReadOnlySurface
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaTable<TAlignment, TZeroing, TGrowth>? _table;
    private readonly SoaSlabState? _state;
    private readonly int _version;
    private readonly int _length;

    internal SoaReadOnlyView(SoaTable<TAlignment, TZeroing, TGrowth> table)
    {
        _table = table;
        _state = table.StateInternal;
        _version = table.VersionInternal;
        _length = table.Length;
    }

    internal SoaReadOnlyView(SoaView<TAlignment, TZeroing, TGrowth> view)
    {
        _table = view.TableInternal;
        _state = view.StateInternal;
        _version = view.VersionInternal;
        _length = view.Length;
    }

    /// <summary>Gets the row count captured with this view (0 for a default view).</summary>
    public int Length => _length;

    /// <summary>Gets the source schema.</summary>
    public SoaSchema Schema
    {
        get
        {
            SoaViewHelper.ValidateState(_state, _version);
            return _table!.Schema;
        }
    }

    /// <summary>Returns the read-only span of column <paramref name="columnIndex"/>.</summary>
    public ReadOnlySpan<T> GetColumnReadOnly<T>(int columnIndex) where T : unmanaged
    {
        SoaViewHelper.ValidateState(_state, _version);
        return _table!.GetColumnSpan<T>(columnIndex);
    }

    /// <summary>Returns the read-only span of the given schema column.</summary>
    public ReadOnlySpan<T> GetColumnReadOnly<T>(SoaColumn<T> column) where T : unmanaged
    {
        SoaViewHelper.ValidateState(_state, _version);
        return _table!.GetColumnSpan<T>(column);
    }

    /// <summary>Returns a read-only row accessor for <paramref name="index"/> after bounds and freshness checks.</summary>
    public SoaReadOnlyRowRef<TAlignment, TZeroing, TGrowth> GetRow(int index)
    {
        SoaViewHelper.ValidateAccess(_state, _version, index, _length);
        return new SoaReadOnlyRowRef<TAlignment, TZeroing, TGrowth>(this, index);
    }

    /// <summary>Enumerates rows in order; staleness is checked per row access.</summary>
    public SoaReadOnlyRowEnumerator<TAlignment, TZeroing, TGrowth> GetEnumerator()
        => new(this);

    internal SoaTable<TAlignment, TZeroing, TGrowth>? TableInternal => _table;

    internal SoaSlabState? StateInternal => _state;

    internal int VersionInternal => _version;
}

/// <summary>
/// Mutable row accessor: indexes every column of one row. Each access
/// revalidates the parent view, so a stale view throws instead of writing
/// into a reallocated slab.
/// </summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public readonly ref struct SoaRowRef<TAlignment, TZeroing, TGrowth>
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaView<TAlignment, TZeroing, TGrowth> _view;
    private readonly int _index;

    internal SoaRowRef(SoaView<TAlignment, TZeroing, TGrowth> view, int index)
    {
        _view = view;
        _index = index;
    }

    /// <summary>Returns a writable reference to this row's cell in <paramref name="column"/>.</summary>
    public ref T Get<T>(SoaColumn<T> column) where T : unmanaged
        => ref _view.GetColumn<T>(column)[_index];

    /// <summary>Returns a writable reference to this row's cell in column <paramref name="columnIndex"/>.</summary>
    public ref T Get<T>(int columnIndex) where T : unmanaged
        => ref _view.GetColumn<T>(columnIndex)[_index];
}

/// <summary>Read-only row accessor; see <see cref="SoaRowRef{TAlignment,TZeroing,TGrowth}"/>.</summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public readonly ref struct SoaReadOnlyRowRef<TAlignment, TZeroing, TGrowth>
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaReadOnlyView<TAlignment, TZeroing, TGrowth> _view;
    private readonly int _index;

    internal SoaReadOnlyRowRef(SoaReadOnlyView<TAlignment, TZeroing, TGrowth> view, int index)
    {
        _view = view;
        _index = index;
    }

    /// <summary>Returns a read-only reference to this row's cell in <paramref name="column"/>.</summary>
    public ref readonly T Get<T>(SoaColumn<T> column) where T : unmanaged
        => ref _view.GetColumnReadOnly<T>(column)[_index];

    /// <summary>Returns a read-only reference to this row's cell in column <paramref name="columnIndex"/>.</summary>
    public ref readonly T Get<T>(int columnIndex) where T : unmanaged
        => ref _view.GetColumnReadOnly<T>(columnIndex)[_index];
}

/// <summary>Forward row enumerator over a mutable view.</summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public ref struct SoaRowEnumerator<TAlignment, TZeroing, TGrowth>
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaView<TAlignment, TZeroing, TGrowth> _view;
    private int _index;

    internal SoaRowEnumerator(SoaView<TAlignment, TZeroing, TGrowth> view)
    {
        _view = view;
        _index = -1;
    }

    /// <summary>Gets the current row (valid after a successful <see cref="MoveNext"/>).</summary>
    public SoaRowRef<TAlignment, TZeroing, TGrowth> Current
        => _view.GetRow(_index);

    /// <summary>Advances to the next row.</summary>
    public bool MoveNext() => ++_index < _view.Length;

    /// <summary>Resets the enumerator before the first row.</summary>
    public void Reset() => _index = -1;
}

/// <summary>Forward row enumerator over a read-only view.</summary>
/// <typeparam name="TAlignment">Slab/column alignment policy of the source table.</typeparam>
/// <typeparam name="TZeroing">Zeroing policy of the source table.</typeparam>
/// <typeparam name="TGrowth">Growth policy of the source table.</typeparam>
public ref struct SoaReadOnlyRowEnumerator<TAlignment, TZeroing, TGrowth>
    where TAlignment : struct, ISoaAlignmentPolicy
    where TZeroing : struct, ISoaZeroingPolicy
    where TGrowth : struct, ISoaGrowthPolicy
{
    private readonly SoaReadOnlyView<TAlignment, TZeroing, TGrowth> _view;
    private int _index;

    internal SoaReadOnlyRowEnumerator(SoaReadOnlyView<TAlignment, TZeroing, TGrowth> view)
    {
        _view = view;
        _index = -1;
    }

    /// <summary>Gets the current row (valid after a successful <see cref="MoveNext"/>).</summary>
    public SoaReadOnlyRowRef<TAlignment, TZeroing, TGrowth> Current
        => _view.GetRow(_index);

    /// <summary>Advances to the next row.</summary>
    public bool MoveNext() => ++_index < _view.Length;

    /// <summary>Resets the enumerator before the first row.</summary>
    public void Reset() => _index = -1;
}
