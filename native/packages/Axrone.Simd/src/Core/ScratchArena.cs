namespace Axrone.Simd;

internal unsafe struct SlabEntry
{
    public byte* Base;
    public nuint Capacity;
    public nuint Committed;
}

internal readonly struct ScopeEntry
{
    public readonly uint ResetGeneration;
    public readonly ulong ScopeId;
    public readonly ulong ParentScopeId;
    public readonly int SlabIndex;
    public readonly uint Offset;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ScopeEntry(uint resetGeneration, ulong scopeId, ulong parentScopeId, int slabIndex, uint offset)
    {
        ResetGeneration = resetGeneration;
        ScopeId = scopeId;
        ParentScopeId = parentScopeId;
        SlabIndex = slabIndex;
        Offset = offset;
    }
}

/// <summary>
/// Bump-allocator arena over lazily grown, 64-byte-aligned slabs. Allocations
/// are sequential; releasing memory is done wholesale through scopes,
/// checkpoints, <see cref="Reset"/> or <see cref="TrimExcess"/>, never per
/// allocation. Lifetimes are guarded by an epoch counter: any handle minted
/// before a scope exit, rollback or reset stops resolving afterwards.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ScratchArena
{
    private static long s_nextEngineId;

    public byte* Cursor;
    public byte* SlabStart;
    public byte* SlabEnd;
    public ulong Epoch;
    public uint ResetGen;
    public int ActiveSlab;
    public ulong ActiveScope;
    public ulong NextScope;
    public int Disposed;

    public readonly ulong EngineId;

    private int _slabCount;
    private SlabEntry* _slabs;
    private int _slabCapacity;
    private nuint _defaultSlabBytes;
    private nuint _totalAllocatedBytes;

    private ScratchArena(ulong engineId, nuint defaultSlabBytes)
    {
        EngineId = engineId;
        Cursor = null;
        SlabStart = null;
        SlabEnd = null;
        Epoch = 1;
        ResetGen = 1;
        ActiveSlab = 0;
        ActiveScope = 0;
        NextScope = 0;
        Disposed = 0;
        _slabCount = 0;
        _slabs = null;
        _slabCapacity = 0;
        _defaultSlabBytes = defaultSlabBytes;
        _totalAllocatedBytes = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ScratchArena Create(int initialSlabBytes)
    {
        if (initialSlabBytes <= 0 || (nuint)initialSlabBytes > SimdMemoryAbi.MaxAllocationBytes)
            throw new ArgumentOutOfRangeException(nameof(initialSlabBytes));

        if (!SimdMemoryAbi.TryAlignUp((nuint)initialSlabBytes, SimdMemoryAbi.MaxAlignment, out nuint alignedBytes) ||
            alignedBytes > SimdMemoryAbi.MaxAllocationBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(initialSlabBytes));
        }

        ulong engineId = (ulong)Interlocked.Increment(ref s_nextEngineId);
        ScratchArena arena = new(engineId, alignedBytes);
        arena.InitializeFirstSlab(alignedBytes);
        return arena;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void InitializeFirstSlab(nuint slabBytes)
    {
        const int InitialTableCapacity = 4;
        nuint tableBytes = (nuint)InitialTableCapacity * (nuint)sizeof(SlabEntry);
        SlabEntry* slabs = (SlabEntry*)NativeMemory.Alloc(tableBytes);
        if (slabs is null)
            SimdThrowHelper.ThrowOutOfMemory();

        byte* slabPtr;
        try
        {
            slabPtr = NativeBlockAllocator.AllocAligned(slabBytes, SimdMemoryAbi.MaxAlignment, zeroMemory: false);
        }
        catch
        {
            NativeMemory.Free(slabs);
            throw;
        }

        slabs[0] = new SlabEntry
        {
            Base = slabPtr,
            Capacity = slabBytes,
            Committed = 0,
        };

        _slabs = slabs;
        _slabCapacity = InitialTableCapacity;
        _slabCount = 1;
        _totalAllocatedBytes = slabBytes;
        ActiveSlab = 0;
        SlabStart = slabPtr;
        Cursor = slabPtr;
        SlabEnd = slabPtr + slabBytes;
    }

    public nuint TotalAllocatedBytes => Volatile.Read(ref Disposed) != 0 ? 0 : _totalAllocatedBytes;

    public nuint ComputeUsedBytes()
    {
        if (Volatile.Read(ref Disposed) != 0 || _slabs is null)
            return 0;

        nuint total = (nuint)(Cursor - SlabStart);
        for (int i = 0; i < ActiveSlab; i++)
            total += _slabs[i].Committed;

        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public byte* AllocateSlow(nuint byteLength, nuint alignment, bool zeroMemory, out int failureCode)
    {
        if (Volatile.Read(ref Disposed) != 0)
        {
            failureCode = 1;
            return null;
        }

        if (byteLength == 0)
        {
            failureCode = 0;
            return null;
        }

        nuint allocAlign = alignment > SimdMemoryAbi.MaxAlignment ? alignment : SimdMemoryAbi.MaxAlignment;
        nuint extraPad = alignment > SimdMemoryAbi.MaxAlignment ? alignment - SimdMemoryAbi.MaxAlignment : 0;
        if (byteLength > SimdMemoryAbi.MaxAllocationBytes - extraPad ||
            !SimdMemoryAbi.TryAlignUp(byteLength + extraPad, SimdMemoryAbi.MaxAlignment, out nuint minSlabBytes) ||
            minSlabBytes > SimdMemoryAbi.MaxAllocationBytes)
        {
            failureCode = 2;
            return null;
        }

        Debug.Assert(_slabs != null && (uint)ActiveSlab < (uint)_slabCount);
        _slabs[ActiveSlab].Committed = (nuint)(Cursor - SlabStart);

        int nextIdx = ActiveSlab + 1;
        if (nextIdx < _slabCount)
        {
            if (_slabs[nextIdx].Capacity >= minSlabBytes)
            {
                ActiveSlab = nextIdx;
                SlabStart = _slabs[nextIdx].Base;
                SlabEnd = SlabStart + _slabs[nextIdx].Capacity;
                Cursor = SlabStart;
                _slabs[nextIdx].Committed = 0;
                return CommitAlignedBump(byteLength, allocAlign, zeroMemory, out failureCode);
            }

            nuint oldCap = _slabs[nextIdx].Capacity;
            byte* oldBase = _slabs[nextIdx].Base;
            nuint replacementCap = ComputeGrowthSlabBytes(minSlabBytes);
            byte* newBase = NativeBlockAllocator.AllocAligned(replacementCap, SimdMemoryAbi.MaxAlignment, zeroMemory: false);
            NativeBlockAllocator.FreeAligned(oldBase, oldCap);

            _totalAllocatedBytes = _totalAllocatedBytes - oldCap + replacementCap;
            _slabs[nextIdx].Base = newBase;
            _slabs[nextIdx].Capacity = replacementCap;
            _slabs[nextIdx].Committed = 0;

            ActiveSlab = nextIdx;
            SlabStart = newBase;
            SlabEnd = newBase + replacementCap;
            Cursor = newBase;
            return CommitAlignedBump(byteLength, allocAlign, zeroMemory, out failureCode);
        }

        EnsureDirectoryCapacity();
        nuint newSlabBytes = ComputeGrowthSlabBytes(minSlabBytes);
        byte* allocated = NativeBlockAllocator.AllocAligned(newSlabBytes, SimdMemoryAbi.MaxAlignment, zeroMemory: false);

        int newIdx = _slabCount;
        _slabs[newIdx] = new SlabEntry
        {
            Base = allocated,
            Capacity = newSlabBytes,
            Committed = 0,
        };
        _slabCount = newIdx + 1;
        _totalAllocatedBytes += newSlabBytes;

        ActiveSlab = newIdx;
        SlabStart = allocated;
        SlabEnd = allocated + newSlabBytes;
        Cursor = allocated;

        return CommitAlignedBump(byteLength, allocAlign, zeroMemory, out failureCode);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte* CommitAlignedBump(nuint byteLength, nuint alignment, bool zeroMemory, out int failureCode)
    {
        nuint pad = SimdMemoryAbi.PaddingFor(Cursor, alignment);
        nuint total = pad + byteLength;
        nuint avail = (nuint)(SlabEnd - Cursor);
        Debug.Assert(total <= avail);

        byte* ptr = Cursor + pad;
        Cursor = ptr + byteLength;
        if (zeroMemory)
            NativeMemory.Clear(ptr, byteLength);

        failureCode = 0;
        return ptr;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private nuint ComputeGrowthSlabBytes(nuint minRequired)
    {
        nuint prevCap = _slabs != null && _slabCount > 0 ? _slabs[_slabCount - 1].Capacity : _defaultSlabBytes;
        nuint doubled = prevCap <= SimdMemoryAbi.MaxAllocationBytes / 2 ? prevCap * 2 : SimdMemoryAbi.MaxAllocationBytes;
        nuint target = minRequired > doubled ? minRequired : doubled;
        if (!SimdMemoryAbi.TryAlignUp(target, SimdMemoryAbi.MaxAlignment, out nuint aligned) ||
            aligned > SimdMemoryAbi.MaxAllocationBytes)
        {
            return minRequired;
        }

        return aligned;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EnsureDirectoryCapacity()
    {
        if (_slabCount < _slabCapacity)
            return;

        int newCap = _slabCapacity * 2;
        if (newCap <= _slabCapacity)
            SimdThrowHelper.ThrowOutOfMemory();

        nuint oldBytes = (nuint)_slabCapacity * (nuint)sizeof(SlabEntry);
        nuint newBytes = (nuint)newCap * (nuint)sizeof(SlabEntry);
        SlabEntry* grown = (SlabEntry*)NativeMemory.Alloc(newBytes);
        if (grown is null)
            SimdThrowHelper.ThrowOutOfMemory();

        Buffer.MemoryCopy(_slabs, grown, newBytes, oldBytes);
        NativeMemory.Free(_slabs);
        _slabs = grown;
        _slabCapacity = newCap;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public SimdCheckpoint CaptureCheckpoint()
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        nuint offset = (nuint)(Cursor - SlabStart);
        Debug.Assert(offset <= (nuint)(SlabEnd - SlabStart));
        Debug.Assert(offset <= uint.MaxValue);
        return new SimdCheckpoint(EngineId, Epoch, ActiveSlab, (uint)offset);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rollback(SimdCheckpoint checkpoint)
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        if (checkpoint.EngineId != EngineId ||
            checkpoint.Epoch == 0 ||
            checkpoint.Epoch != Epoch ||
            _slabs is null ||
            (uint)checkpoint.SlabIndex > (uint)ActiveSlab)
        {
            SimdThrowHelper.ThrowInvalidCheckpoint();
        }

        nuint limit = checkpoint.SlabIndex == ActiveSlab
            ? (nuint)(Cursor - SlabStart)
            : _slabs[checkpoint.SlabIndex].Committed;

        if (checkpoint.Offset > limit)
            SimdThrowHelper.ThrowInvalidCheckpoint();

        for (int i = checkpoint.SlabIndex + 1; i <= ActiveSlab; i++)
            _slabs[i].Committed = 0;

        ActiveSlab = checkpoint.SlabIndex;
        SlabStart = _slabs[checkpoint.SlabIndex].Base;
        SlabEnd = SlabStart + _slabs[checkpoint.SlabIndex].Capacity;
        Cursor = SlabStart + checkpoint.Offset;
        _slabs[checkpoint.SlabIndex].Committed = 0;

        Epoch++;
        ResetGen++;
        ActiveScope = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public ScopeEntry EnterScope()
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        ulong scopeId = ++NextScope;
        ulong parentId = ActiveScope;
        ActiveScope = scopeId;

        nuint offset = (nuint)(Cursor - SlabStart);
        Debug.Assert(offset <= uint.MaxValue);
        return new ScopeEntry(ResetGen, scopeId, parentId, ActiveSlab, (uint)offset);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ExitScope(in ScopeEntry frame)
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        if (frame.ScopeId == 0 ||
            frame.ScopeId != ActiveScope ||
            frame.ResetGeneration != ResetGen ||
            _slabs is null ||
            (uint)frame.SlabIndex > (uint)ActiveSlab)
        {
            SimdThrowHelper.ThrowInvalidScopeOrder();
        }

        nuint limit = frame.SlabIndex == ActiveSlab
            ? (nuint)(Cursor - SlabStart)
            : _slabs[frame.SlabIndex].Committed;

        if (frame.Offset > limit)
            SimdThrowHelper.ThrowInvalidScopeOrder();

        for (int i = frame.SlabIndex + 1; i <= ActiveSlab; i++)
            _slabs[i].Committed = 0;

        ActiveSlab = frame.SlabIndex;
        SlabStart = _slabs[frame.SlabIndex].Base;
        SlabEnd = SlabStart + _slabs[frame.SlabIndex].Capacity;
        Cursor = SlabStart + frame.Offset;
        _slabs[frame.SlabIndex].Committed = 0;

        ActiveScope = frame.ParentScopeId;
        Epoch++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Reset()
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        if (_slabs is null || _slabCount == 0)
            return;

        for (int i = 0; i < _slabCount; i++)
            _slabs[i].Committed = 0;

        ActiveSlab = 0;
        SlabStart = _slabs[0].Base;
        SlabEnd = SlabStart + _slabs[0].Capacity;
        Cursor = SlabStart;

        Epoch++;
        ResetGen++;
        ActiveScope = 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TrimExcess()
    {
        if (Volatile.Read(ref Disposed) != 0)
            SimdThrowHelper.ThrowObjectDisposed(nameof(SimdEngine));

        if (_slabs is null || _slabCount <= ActiveSlab + 1)
            return;

        for (int i = ActiveSlab + 1; i < _slabCount; i++)
        {
            nuint cap = _slabs[i].Capacity;
            NativeBlockAllocator.FreeAligned(_slabs[i].Base, cap);
            _slabs[i].Base = null;
            _slabs[i].Capacity = 0;
            _slabs[i].Committed = 0;
            _totalAllocatedBytes -= cap;
        }

        _slabCount = ActiveSlab + 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Dispose()
    {
        if (Interlocked.Exchange(ref Disposed, 1) != 0)
            return;

        SlabEntry* slabs = _slabs;
        int count = _slabCount;

        Cursor = null;
        SlabStart = null;
        SlabEnd = null;
        _slabs = null;
        _slabCount = 0;
        _slabCapacity = 0;
        ActiveSlab = 0;
        ActiveScope = 0;
        Epoch++;
        ResetGen++;
        _totalAllocatedBytes = 0;

        if (slabs != null)
        {
            for (int i = 0; i < count; i++)
                NativeBlockAllocator.FreeAligned(slabs[i].Base, slabs[i].Capacity);

            NativeMemory.Free(slabs);
        }
    }
}
