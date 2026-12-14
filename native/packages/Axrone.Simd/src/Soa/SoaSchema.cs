namespace Axrone.Simd;

/// <summary>
/// Typed handle to one column of a <see cref="SoaSchema"/>. Handles are only
/// valid for the schema that minted them; tables reject foreign handles.
/// </summary>
/// <typeparam name="T">The column element type.</typeparam>
public readonly struct SoaColumn<T> : IEquatable<SoaColumn<T>>
{
    internal SoaColumn(string name, int index, int schemaId)
    {
        Name = name;
        Index = index;
        SchemaId = schemaId;
    }

    /// <summary>Gets the column name.</summary>
    public string Name { get; }

    /// <summary>Gets the column index inside its schema.</summary>
    public int Index { get; }

    /// <summary>Identity of the minting schema; 0 for a default handle.</summary>
    internal int SchemaId { get; }

    /// <inheritdoc />
    public bool Equals(SoaColumn<T> other)
        => Index == other.Index && SchemaId == other.SchemaId && Name == other.Name;

    /// <inheritdoc />
    public override bool Equals(object? obj)
        => obj is SoaColumn<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
        => HashCode.Combine(Name, Index, SchemaId);

    /// <summary>Compares two handles for equality (name, index and minting schema).</summary>
    public static bool operator ==(SoaColumn<T> left, SoaColumn<T> right) => left.Equals(right);

    /// <summary>Compares two handles for inequality.</summary>
    public static bool operator !=(SoaColumn<T> left, SoaColumn<T> right) => !left.Equals(right);
}

/// <summary>
/// Immutable column layout shared by every table built on it. A schema fixes
/// column order, names and element types; each table stamps its own
/// policy-dependent byte offsets on cloned descriptors, so one schema can
/// back tables with different alignment policies.
/// </summary>
public sealed class SoaSchema
{
    private readonly SoaColumnDescriptor[] _columns;

    internal SoaSchema(int id, SoaColumnDescriptor[] columns)
    {
        Id = id;
        _columns = columns;
    }

    /// <summary>The empty schema (no columns).</summary>
    public static SoaSchema Empty { get; } = new(0, []);

    /// <summary>Process-unique schema identity matched against column handles.</summary>
    internal int Id { get; }

    /// <summary>Gets the number of columns.</summary>
    public int Count => _columns.Length;

    /// <summary>Gets the column descriptors in schema order.</summary>
    public IReadOnlyList<SoaColumnDescriptor> Columns => _columns;

    /// <summary>Gets the descriptor at <paramref name="index"/>.</summary>
    public SoaColumnDescriptor this[int index] => _columns[index];

    internal SoaColumnDescriptor[] DescriptorsArray => _columns;

    /// <summary>Returns the index of the column named <paramref name="name"/>, or -1 when absent.</summary>
    public int IndexOf(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        for (int i = 0; i < _columns.Length; i++)
        {
            if (_columns[i].Name == name)
                return i;
        }
        return -1;
    }

    /// <summary>Returns a typed handle for the column at <paramref name="index"/> after verifying its element type.</summary>
    public SoaColumn<T> GetColumn<T>(int index) where T : unmanaged
    {
        if ((uint)index >= (uint)_columns.Length)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(index), $"Schema has {_columns.Length} columns; index {index} is out of range.");
        SoaColumnDescriptor descriptor = _columns[index];
        if (descriptor.ElementType != typeof(T))
            SoaThrowHelper.ThrowInvalidOperation($"Column '{descriptor.Name}' (index {index}) contains {descriptor.ElementType.Name}, not {typeof(T).Name}.");
        return new SoaColumn<T>(descriptor.Name, index, Id);
    }

    /// <summary>Returns a typed handle for the column named <paramref name="name"/> after verifying its element type.</summary>
    public SoaColumn<T> GetColumn<T>(string name) where T : unmanaged
    {
        int index = IndexOf(name);
        if (index < 0)
            SoaThrowHelper.ThrowArgument($"Schema has no column named '{name}'.", nameof(name));
        return GetColumn<T>(index);
    }

    /// <summary>
    /// Resolves a column handle to its index, rejecting handles minted by a
    /// different schema, out-of-range indices and element-type mismatches.
    /// </summary>
    internal int ResolveIndex<T>(SoaColumn<T> column) where T : unmanaged
    {
        if (column.SchemaId != Id)
            SoaThrowHelper.ThrowArgument("Column handle was minted by a different schema.", nameof(column));
        if ((uint)column.Index >= (uint)_columns.Length)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(column), $"Column index {column.Index} is outside this schema ({_columns.Length} columns).");
        SoaColumnDescriptor descriptor = _columns[column.Index];
        if (descriptor.TypeId != ColumnTypeId<T>.Id || descriptor.ElementType != typeof(T))
            SoaThrowHelper.ThrowInvalidOperation($"Column '{descriptor.Name}' (index {column.Index}) contains {descriptor.ElementType.Name}, not {typeof(T).Name}.");
        return column.Index;
    }
}

/// <summary>
/// Builds a <see cref="SoaSchema"/> incrementally. <see cref="Add{T}"/> returns
/// the typed column handle immediately; the handle becomes resolvable once the
/// built schema (which shares the builder's identity) is used.
/// </summary>
public sealed class SoaSchemaBuilder
{
    private static int s_nextSchemaId;

    private readonly int _schemaId = Interlocked.Increment(ref s_nextSchemaId);
    private readonly List<SoaColumnDescriptor> _columns = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);

    /// <summary>Gets the number of columns added so far.</summary>
    public int Count => _columns.Count;

    /// <summary>Adds a column of element type <typeparamref name="T"/> and returns its typed handle.</summary>
    public SoaColumn<T> Add<T>(string name) where T : unmanaged
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!_names.Add(name))
            SoaThrowHelper.ThrowArgument($"Duplicate column name '{name}'.", nameof(name));
        var descriptor = new SoaColumnDescriptor(
            name,
            typeof(T),
            ColumnTypeId<T>.Id,
            Unsafe.SizeOf<T>(),
            AlignmentProbe<T>.Alignment);
        _columns.Add(descriptor);
        return new SoaColumn<T>(name, _columns.Count - 1, _schemaId);
    }

    /// <summary>Builds an immutable schema snapshot of the columns added so far.</summary>
    public SoaSchema Build() => new(_schemaId, _columns.ToArray());
}
