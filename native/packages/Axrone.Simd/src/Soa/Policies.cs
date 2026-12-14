namespace Axrone.Simd;

/// <summary>
/// Alignment policy for a SoA table slab. Implementations report the required
/// byte alignment of the native slab allocation and of every column offset.
/// </summary>
public interface ISoaAlignmentPolicy
{
    /// <summary>Gets the required alignment in bytes. Must be a power of two.</summary>
    int Alignment { get; }
}

/// <summary>64-byte aligned slab (one cache line on modern x86/ARM).</summary>
public readonly struct NativeAligned64 : ISoaAlignmentPolicy
{
    /// <inheritdoc />
    public int Alignment => 64;
}

/// <summary>32-byte aligned slab.</summary>
public readonly struct NativeAligned32 : ISoaAlignmentPolicy
{
    /// <inheritdoc />
    public int Alignment => 32;
}

/// <summary>16-byte aligned slab (one wide SIMD register).</summary>
public readonly struct NativeAligned16 : ISoaAlignmentPolicy
{
    /// <inheritdoc />
    public int Alignment => 16;
}

/// <summary>
/// Minimal alignment: column offsets follow each element type's natural
/// alignment only. The slab base itself is still aligned to at least the
/// native pointer size by the substrate allocator.
/// </summary>
public readonly struct Unaligned : ISoaAlignmentPolicy
{
    /// <inheritdoc />
    public int Alignment => 1;
}

/// <summary>
/// Zeroing policy applied to freshly allocated slab memory and to row ranges
/// that become visible through <see cref="SoaTable{TAlignment,TZeroing,TGrowth}.SetLength(int)"/>
/// or capacity growth.
/// </summary>
public unsafe interface ISoaZeroingPolicy
{
    /// <summary>Zeroes <paramref name="byteCount"/> bytes starting at <paramref name="destination"/>.</summary>
    void Zero(void* destination, long byteCount);
}

/// <summary>Freshly allocated memory is zero-filled (semantically equivalent to <c>Array.Clear</c> allocation).</summary>
public readonly struct ZeroOnAllocation : ISoaZeroingPolicy
{
    /// <inheritdoc />
    public unsafe void Zero(void* destination, long byteCount)
    {
        if (byteCount > 0)
            NativeMemory.Clear(destination, (nuint)byteCount);
    }
}

/// <summary>
/// Freshly allocated memory is left uninitialized. Callers own every slot they
/// read; this policy only pays off when the table is fully overwritten before
/// any read (for example by a pose evaluation pass).
/// </summary>
public readonly struct NoZeroing : ISoaZeroingPolicy
{
    /// <inheritdoc />
    public unsafe void Zero(void* destination, long byteCount)
    {
        // Intentionally empty: uninitialized memory is part of the contract.
    }
}

/// <summary>Growth policy consulted by <see cref="SoaTable{TAlignment,TZeroing,TGrowth}.EnsureCapacity(int)"/>.</summary>
public interface ISoaGrowthPolicy
{
    /// <summary>Returns the new capacity for a table that must hold at least <paramref name="requiredCapacity"/> rows.</summary>
    int Grow(int currentCapacity, int requiredCapacity);
}

/// <summary>Grows exactly to the requested capacity. Never over-allocates.</summary>
public readonly struct ExactGrowth : ISoaGrowthPolicy
{
    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Grow(int currentCapacity, int requiredCapacity) => requiredCapacity;
}

/// <summary>Doubles capacity (or meets the requirement, whichever is larger).</summary>
public readonly struct DoubleGrowth : ISoaGrowthPolicy
{
    /// <inheritdoc />
    public int Grow(int currentCapacity, int requiredCapacity)
    {
        long doubled = (long)currentCapacity * 2;
        int candidate = doubled > int.MaxValue ? int.MaxValue : (int)doubled;
        return candidate < requiredCapacity ? requiredCapacity : candidate;
    }
}

/// <summary>Grows geometrically by 1.5x (or meets the requirement, whichever is larger).</summary>
public readonly struct GeometricGrowth : ISoaGrowthPolicy
{
    /// <inheritdoc />
    public int Grow(int currentCapacity, int requiredCapacity)
    {
        long grown = currentCapacity + (currentCapacity / 2) + 1;
        int candidate = grown > int.MaxValue ? int.MaxValue : (int)grown;
        return candidate < requiredCapacity ? requiredCapacity : candidate;
    }
}

/// <summary>Read-only column surface shared by tables and views.</summary>
public interface ISoaReadOnlySurface
{
    /// <summary>Gets the number of visible rows.</summary>
    int Length { get; }

    /// <summary>Gets the schema describing the columns.</summary>
    SoaSchema Schema { get; }

    /// <summary>Returns the read-only span of column <paramref name="columnIndex"/> over the visible rows.</summary>
    ReadOnlySpan<T> GetColumnReadOnly<T>(int columnIndex) where T : unmanaged;

    /// <summary>Returns the read-only span of the given schema column over the visible rows.</summary>
    ReadOnlySpan<T> GetColumnReadOnly<T>(SoaColumn<T> column) where T : unmanaged
        => GetColumnReadOnly<T>(column.Index);
}

/// <summary>Mutable column surface shared by tables and mutable views.</summary>
public interface ISoaMutableSurface : ISoaReadOnlySurface
{
    /// <summary>Returns the writable span of column <paramref name="columnIndex"/> over the visible rows.</summary>
    Span<T> GetColumn<T>(int columnIndex) where T : unmanaged;

    /// <summary>Returns the writable span of the given schema column over the visible rows.</summary>
    Span<T> GetColumn<T>(SoaColumn<T> column) where T : unmanaged;
}

/// <summary>Internal escape hatch exposing the native slab pointer to same-assembly infrastructure.</summary>
internal unsafe interface ISoaNativeOwner
{
    /// <summary>Gets the native slab pointer (0 when the slab is empty).</summary>
    nint NativePointer { get; }

    /// <summary>Gets the slab size in bytes.</summary>
    long NativeByteLength { get; }

    /// <summary>Gets a value indicating whether the owner frees the slab on disposal.</summary>
    bool OwnsNativeMemory { get; }
}
