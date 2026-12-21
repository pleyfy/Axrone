namespace Axrone.Simd;

/// <summary>
/// Default-policy facade: a single-policy <see cref="SoaTable{TAlignment,TZeroing,TGrowth}"/>
/// with 64-byte alignment, zero-on-allocation and exact growth — the
/// configuration pose and particle buffers want.
/// </summary>
/// <typeparam name="TElement">The single column's element type.</typeparam>
public sealed class SoaTable<TElement> : SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>
    where TElement : unmanaged
{
    /// <summary>Creates a single-column table (<c>"data"</c>) with <paramref name="capacity"/> visible rows.</summary>
    public SoaTable(int capacity)
        : base(CreateSingleColumnSchema(), capacity)
    {
    }

    /// <summary>Creates a multi-column table over an existing schema.</summary>
    public SoaTable(SoaSchema schema, int capacity)
        : base(schema, capacity)
    {
    }

    private SoaTable(SoaColumnDescriptor[] descriptors, SoaSlabState state, int length, GCHandle pin, SoaSchema schema)
        : base(schema, descriptors, state, length, length, pin)
    {
    }

    /// <summary>Wraps an externally owned buffer; see <see cref="SoaTable{TAlignment,TZeroing,TGrowth}.FromBuffer(byte[], SoaSchema, int)"/>.</summary>
    public static new SoaTable<TElement> FromBuffer(byte[] buffer, SoaSchema schema, int length)
    {
        (SoaColumnDescriptor[] descriptors, SoaSlabState state, GCHandle pin) =
            PrepareExternalBuffer(buffer, schema, default(NativeAligned64).Alignment, length);
        return new SoaTable<TElement>(descriptors, state, length, pin, schema);
    }

    /// <summary>Returns the single column's span over the visible rows.</summary>
    public Span<TElement> GetColumnSpan()
        => GetColumnSpan<TElement>(0);

    /// <summary>Returns the single column's read-only span over the visible rows.</summary>
    public ReadOnlySpan<TElement> GetColumnReadOnly()
        => GetColumnSpan<TElement>(0);

    private static SoaSchema CreateSingleColumnSchema()
    {
        var builder = new SoaSchemaBuilder();
        builder.Add<TElement>("data");
        return builder.Build();
    }
}
