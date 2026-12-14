namespace Axrone.Simd;

/// <summary>
/// Aligned native allocation with GC memory-pressure accounting, so large
/// slabs are visible to the GC's budget calculations.
/// </summary>
internal static unsafe class NativeBlockAllocator
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static byte* AllocAligned(nuint byteLength, nuint alignment, bool zeroMemory)
    {
        Debug.Assert(byteLength > 0 && byteLength <= SimdMemoryAbi.MaxAllocationBytes);
        Debug.Assert(BitOperations.IsPow2(alignment) && alignment >= SimdMemoryAbi.MaxAlignment);

        void* pointer = NativeMemory.AlignedAlloc(byteLength, alignment);
        if (pointer is null)
            SimdThrowHelper.ThrowOutOfMemory();

        if (zeroMemory)
            NativeMemory.Clear(pointer, byteLength);

        GC.AddMemoryPressure((long)byteLength);
        return (byte*)pointer;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void FreeAligned(void* ptr, nuint byteLength)
    {
        if (ptr is null)
            return;

        Debug.Assert(byteLength > 0 && byteLength <= SimdMemoryAbi.MaxAllocationBytes);
        NativeMemory.AlignedFree(ptr);
        GC.RemoveMemoryPressure((long)byteLength);
    }
}
