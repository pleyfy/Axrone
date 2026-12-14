namespace Axrone.Simd;

/// <summary>Process-local identity of a column element type, used as a fast type check.</summary>
internal static class ColumnTypeId<T>
{
    /// <summary>Stable (within the process) identifier of <typeparamref name="T"/>.</summary>
    internal static readonly int Id = unchecked(typeof(T).GetHashCode());
}

/// <summary>
/// Probe for a type's natural alignment. The probe derives alignment from the
/// element size, which is exact for primitive and SIMD types. For packed
/// (<c>Pack = 1</c>) layouts it overestimates, which wastes padding but never
/// misaligns; that safe direction is intentional.
/// </summary>
internal static class AlignmentProbe<T> where T : unmanaged
{
    /// <summary>Natural alignment of <typeparamref name="T"/> in bytes (power of two, at most 16).</summary>
    internal static readonly int Alignment = ComputeAlignment();

    private static int ComputeAlignment()
    {
        int size = Unsafe.SizeOf<T>();
        int alignment = 1;
        while (alignment * 2 <= size && alignment < 16)
            alignment *= 2;
        return alignment;
    }
}

/// <summary>
/// Mutable layout record for one schema column. Instances inside a
/// <see cref="SoaSchema"/> carry the schema-canonical layout; each table
/// clones descriptors and stamps its own policy-dependent <see cref="Offset"/>.
/// </summary>
public sealed class SoaColumnDescriptor
{
    internal SoaColumnDescriptor(string name, Type elementType, int typeId, int elementSize, int alignment)
    {
        Name = name;
        ElementType = elementType;
        TypeId = typeId;
        ElementSize = elementSize;
        Alignment = alignment;
    }

    /// <summary>Gets the column name (unique within its schema).</summary>
    public string Name { get; }

    /// <summary>Gets the column element type.</summary>
    public Type ElementType { get; }

    /// <summary>Gets the element size in bytes.</summary>
    public int ElementSize { get; }

    /// <summary>Gets the natural alignment of the element type in bytes.</summary>
    public int Alignment { get; }

    /// <summary>Gets the byte offset of this column inside the slab layout that stamped it.</summary>
    public long Offset { get; internal set; }

    /// <summary>Process-local element-type identity used for fast column type checks.</summary>
    internal int TypeId { get; }

    internal SoaColumnDescriptor Clone()
        => new(Name, ElementType, TypeId, ElementSize, Alignment) { Offset = Offset };
}

/// <summary>
/// Shared slab state behind a table and every view captured from it. Views
/// pin this state together with a version stamp; structural changes bump the
/// version and disposal flips <see cref="IsDisposed"/>, so stale views fail
/// loudly instead of reading freed memory.
/// </summary>
internal sealed class SoaSlabState
{
    private int _version;

    internal SoaSlabState(nint pointer, long byteLength, bool ownsMemory)
    {
        Pointer = pointer;
        ByteLength = byteLength;
        OwnsMemory = ownsMemory;
    }

    /// <summary>Native slab pointer (0 for an empty slab).</summary>
    internal nint Pointer { get; }

    /// <summary>Slab size in bytes.</summary>
    internal long ByteLength { get; }

    /// <summary>Whether the owning table frees this memory on disposal.</summary>
    internal bool OwnsMemory { get; }

    /// <summary>Set when the slab has been released; views must refuse access afterwards.</summary>
    internal bool IsDisposed { get; set; }

    /// <summary>Structural version, bumped on every reallocation or length change.</summary>
    internal int Version => Volatile.Read(ref _version);

    internal void BumpVersion() => Interlocked.Increment(ref _version);
}

/// <summary>Checked native slab allocation, layout computation and block copies.</summary>
internal static unsafe class SoaSlabSubstrate
{
    /// <summary>
    /// Computes column offsets for <paramref name="capacity"/> rows: each column
    /// starts at the next offset aligned to <c>max(tableAlignment, columnAlignment)</c>.
    /// Offsets are stamped onto the supplied (cloned) descriptors.
    /// </summary>
    internal static long ComputeLayout(SoaColumnDescriptor[] descriptors, int tableAlignment, int capacity, out long totalBytes)
    {
        ValidateAlignment(tableAlignment);
        long offset = 0;
        foreach (SoaColumnDescriptor descriptor in descriptors)
        {
            int columnAlignment = Math.Max(tableAlignment, descriptor.Alignment);
            offset = AlignUp(offset, columnAlignment);
            descriptor.Offset = offset;
            long columnBytes = checked((long)capacity * descriptor.ElementSize);
            offset = checked(offset + columnBytes);
        }

        totalBytes = offset;
        return totalBytes;
    }

    /// <summary>Clones schema descriptors and stamps a table layout onto the clones.</summary>
    internal static SoaColumnDescriptor[] CloneAndLayout(SoaSchema schema, int tableAlignment, int capacity, out long totalBytes)
    {
        SoaColumnDescriptor[] source = schema.DescriptorsArray;
        SoaColumnDescriptor[] clones = new SoaColumnDescriptor[source.Length];
        for (int i = 0; i < source.Length; i++)
            clones[i] = source[i].Clone();
        ComputeLayout(clones, tableAlignment, capacity, out totalBytes);
        return clones;
    }

    /// <summary>Allocates an owned, aligned slab. Zero-length requests yield a null-pointer state.</summary>
    internal static SoaSlabState AllocOwned(long byteLength, int alignment)
    {
        if (byteLength < 0)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(byteLength));
        ValidateAlignment(alignment);
        if (byteLength == 0)
            return new SoaSlabState(0, 0, ownsMemory: true);

        // AlignedAlloc requires a power-of-two alignment of at least sizeof(void*).
        int allocAlignment = Math.Max(alignment, (int)sizeof(nint));
        void* pointer = NativeMemory.AlignedAlloc((nuint)byteLength, (nuint)allocAlignment);
        if (pointer is null)
            throw new OutOfMemoryException($"Failed to allocate a {byteLength}-byte SoA slab aligned to {allocAlignment} bytes.");
        return new SoaSlabState((nint)pointer, byteLength, ownsMemory: true);
    }

    /// <summary>Frees an owned slab. External (non-owned) states are left untouched.</summary>
    internal static void FreeOwned(SoaSlabState state)
    {
        if (state.OwnsMemory && state.Pointer != 0)
            NativeMemory.AlignedFree((void*)state.Pointer);
    }

    /// <summary>Chunked block copy that tolerates destinations larger than <see cref="uint.MaxValue"/> bytes.</summary>
    internal static void CopyBlock(void* destination, void* source, long byteCount)
    {
        byte* dst = (byte*)destination;
        byte* src = (byte*)source;
        long remaining = byteCount;
        while (remaining > 0)
        {
            uint chunk = remaining > int.MaxValue ? int.MaxValue : (uint)remaining;
            Unsafe.CopyBlock(dst, src, chunk);
            dst += chunk;
            src += chunk;
            remaining -= chunk;
        }
    }

    internal static int ValidateAlignment(int alignment)
    {
        if (alignment <= 0 || (alignment & (alignment - 1)) != 0)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(alignment), "Alignment must be a positive power of two.");
        return alignment;
    }

    internal static long AlignUp(long offset, int alignment)
    {
        long remainder = offset % alignment;
        return remainder == 0 ? offset : checked(offset + (alignment - remainder));
    }
}
