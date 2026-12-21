namespace Axrone.Geometry;

public readonly struct QuadTreeConfig
{
    public QuadTreeConfig()
    {
    }

    public int InitialNodeCapacity
    {
        get => field;
        init
        {
            if (value < 4)
            {
                ThrowHelper.ThrowArgumentOutOfRange(nameof(InitialNodeCapacity));
            }

            field = value;
        }
    } = 256;

    public int InitialElementCapacity
    {
        get => field;
        init
        {
            if (value < 4)
            {
                ThrowHelper.ThrowArgumentOutOfRange(nameof(InitialElementCapacity));
            }

            field = value;
        }
    } = 1024;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct QuadNode
{
    public float CenterX;

    public float CenterY;

    public float HalfX;

    public float HalfY;

    public int FirstChildIndex;

    public int HeadChunk;

    public int ItemCount;

    public int SubtreeCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct ChunkLink
{
    public int Next;

    public int Count;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct QuadEntryMeta
{
    public uint Generation;

    public int NodeIndex;

    public int ChunkIndex;

    public int Lane;
}

[StructLayout(LayoutKind.Explicit, Size = 192)]
internal struct QuadTreeState
{
    [FieldOffset(0)]
    public long Version;

    [FieldOffset(64)]
    public int ActiveCount;

    [FieldOffset(128)]
    public int Lifecycle;
}

public partial class QuadTree<TValue, TPlacement, TSplit> : IQuadIndex<TValue>
    where TValue : unmanaged
    where TPlacement : struct, IQuadPlacementPolicy
    where TSplit : struct, IQuadSubdivisionPolicy
{
    private const int MaxSpinBeforeLock = 64;
    private const int LanesPerChunk = 8;
    private const int BoundsFloatsPerChunk = 32;
    private const int ChunkBoundsShift = 5;
    private const int ChunkLaneShift = 3;
    private const int MaxDepthLimit = 40;
    private const int MaxChunkCapacity = int.MaxValue >> ChunkBoundsShift;
    internal const int NodeStackCapacity = 128;

    private static class LifecycleState
    {
        public const int Active = 0;
        public const int Disposed = 1;
    }

    private readonly Lock _syncLock = new();
    private readonly Aabb2D _rootBounds;

    private QuadTreeState _state;
    private QuadNode[] _nodes;
    private int[] _nodeParents;
    private float[] _chunkBounds;
    private ulong[] _chunkLanes;
    private ChunkLink[] _chunkLinks;
    private QuadEntryMeta[] _entryMeta;
    private TValue[] _values;

    private ulong _epoch;
    private int _count;
    private int _nodeHighWater;
    private int _freeNodeBlockHead;
    private int _chunkHighWater;
    private int _activeChunkCount;
    private int _freeChunkHead;
    private int _entryHighWater;
    private int _freeEntryHead;

    public QuadTree(in Aabb2D rootBounds)
        : this(in rootBounds, new QuadTreeConfig())
    {
    }

    public QuadTree(in Aabb2D rootBounds, in QuadTreeConfig config)
    {
        ValidatePolicies();
        ValidateRootBounds(in rootBounds);
        _rootBounds = rootBounds;

        int nodeCapacity = Math.Max(config.InitialNodeCapacity, 4);
        int elementCapacity = Math.Max(config.InitialElementCapacity, 4);
        _nodes = new QuadNode[nodeCapacity];
        _nodeParents = new int[nodeCapacity];
        _chunkBounds = [];
        _chunkLanes = [];
        _chunkLinks = [];
        _entryMeta = new QuadEntryMeta[elementCapacity];
        _values = new TValue[elementCapacity];
        _epoch = 1;
        _freeNodeBlockHead = -1;
        _freeChunkHead = -1;
        _freeEntryHead = -1;
        InitRootNode();
    }

    public int Count => Volatile.Read(ref _count);

    public Aabb2D Bounds => _rootBounds;

    public bool IsEmpty => Volatile.Read(ref _count) == 0;

    internal int NodeHighWater => _nodeHighWater;

    internal int EntryHighWater => _entryHighWater;

    internal int ActiveChunkCount => _activeChunkCount;

    internal int FreeNodeBlockHead => _freeNodeBlockHead;

    public QuadHandle Insert(in Aabb2D bounds, in TValue value)
    {
        if (!IsOrderedAndFinite(in bounds))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(bounds));
        }

        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!_rootBounds.Contains(in bounds))
                {
                    ThrowHelper.ThrowArgumentOutOfRange(nameof(bounds));
                }

                return InsertUnderLock(in bounds, in value);
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool TryInsert(in Aabb2D bounds, in TValue value, out QuadHandle handle)
    {
        handle = QuadHandle.Invalid;
        if (!IsOrderedAndFinite(in bounds))
        {
            return false;
        }

        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!_rootBounds.Contains(in bounds))
                {
                    return false;
                }

                handle = InsertUnderLock(in bounds, in value);
                return true;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool Remove(QuadHandle handle)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!TryResolveLiveEntry(in handle, out int entryIdx))
                {
                    return false;
                }

                BeginMutation();
                try
                {
                    int detachedFrom = DetachEntryFromNode(entryIdx);
                    ref QuadEntryMeta meta = ref _entryMeta[entryIdx];
                    meta.Generation = unchecked(meta.Generation + 1u);
                    meta.NodeIndex = _freeEntryHead;
                    _freeEntryHead = entryIdx;
                    Volatile.Write(ref _count, _count - 1);
                    if (TSplit.MergeOnRemove)
                    {
                        TryCollapseAncestors(detachedFrom);
                    }
                }
                finally
                {
                    EndMutation();
                }

                return true;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool Update(QuadHandle handle, in Aabb2D newBounds) =>
        UpdateCore(in handle, in newBounds, hasValue: false, default);

    public bool Update(QuadHandle handle, in Aabb2D newBounds, in TValue newValue) =>
        UpdateCore(in handle, in newBounds, hasValue: true, in newValue);

    public bool TryUpdateValue(QuadHandle handle, in TValue value)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!TryResolveLiveEntry(in handle, out int entryIdx))
                {
                    return false;
                }

                BeginMutation();
                try
                {
                    _values[entryIdx] = value;
                }
                finally
                {
                    EndMutation();
                }

                return true;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Clear()
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                BeginMutation();
                try
                {
                    ulong nextEpoch = _epoch + 1UL;
                    Volatile.Write(ref _epoch, nextEpoch == 0UL ? 1UL : nextEpoch);
                    _entryHighWater = 0;
                    _freeEntryHead = -1;
                    _chunkHighWater = 0;
                    _activeChunkCount = 0;
                    _freeChunkHead = -1;
                    _freeNodeBlockHead = -1;
                    Volatile.Write(ref _count, 0);
                    InitRootNode();
                }
                finally
                {
                    EndMutation();
                }
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Reserve(int elementCapacity)
    {
        if (elementCapacity < 0)
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(elementCapacity));
        }

        long chunkTargetLong = ((long)elementCapacity + LanesPerChunk - 1) >> ChunkLaneShift;
        if (chunkTargetLong > MaxChunkCapacity)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree chunk capacity overflowed.");
        }

        int chunkTarget = (int)chunkTargetLong;
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (elementCapacity <= _entryMeta.Length && chunkTarget <= _chunkLinks.Length)
                {
                    return;
                }

                BeginMutation();
                try
                {
                    EnsureEntryCapacity(elementCapacity);
                    EnsureChunkCapacity(chunkTarget);
                }
                finally
                {
                    EndMutation();
                }
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public void TrimExcess()
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                BeginMutation();
                try
                {
                    if (_count == 0)
                    {
                        ResetEmptyStorage();
                        return;
                    }

                    CompactChunks();
                    TrimNodeStorage();
                    TrimEntryStorage();
                }
                finally
                {
                    EndMutation();
                }
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool IsAlive(QuadHandle handle)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                return TryResolveLiveEntry(in handle, out _);
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool TryGetBounds(QuadHandle handle, out Aabb2D bounds)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!TryResolveLiveEntry(in handle, out int entryIdx))
                {
                    bounds = default;
                    return false;
                }

                bounds = ReadEntryBounds(in _entryMeta[entryIdx]);
                return true;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool TryGetValue(QuadHandle handle, out TValue value)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!TryResolveLiveEntry(in handle, out int entryIdx))
                {
                    value = default;
                    return false;
                }

                value = _values[entryIdx];
                return true;
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        int prior = Interlocked.Exchange(ref _state.Lifecycle, LifecycleState.Disposed);
        if (prior == LifecycleState.Disposed)
        {
            return;
        }

        SpinWait spinner = default;
        while (Volatile.Read(ref _state.ActiveCount) > 0)
        {
            spinner.SpinOnce();
        }

        lock (_syncLock)
        {
            _nodes = [];
            _nodeParents = [];
            _chunkBounds = [];
            _chunkLanes = [];
            _chunkLinks = [];
            _entryMeta = [];
            _values = [];
            _nodeHighWater = 0;
            _entryHighWater = 0;
            _chunkHighWater = 0;
            _activeChunkCount = 0;
            Volatile.Write(ref _count, 0);
        }
    }

    internal void EnterOperation()
    {
        ThrowIfDisposed();
        Interlocked.Increment(ref _state.ActiveCount);
    }

    internal void ExitOperation() => Interlocked.Decrement(ref _state.ActiveCount);

    internal void CaptureEnumerationSnapshot(
        out QuadNode[] nodes,
        out float[] chunkBounds,
        out ulong[] chunkLanes,
        out ChunkLink[] chunkLinks,
        out TValue[] values,
        out ulong epoch,
        out long version)
    {
        EnterOperation();
        try
        {
            ThrowIfDisposed();
            version = Volatile.Read(ref _state.Version);
            nodes = Volatile.Read(ref _nodes);
            chunkBounds = Volatile.Read(ref _chunkBounds);
            chunkLanes = Volatile.Read(ref _chunkLanes);
            chunkLinks = Volatile.Read(ref _chunkLinks);
            values = Volatile.Read(ref _values);
            epoch = Volatile.Read(ref _epoch);
        }
        catch
        {
            ExitOperation();
            throw;
        }
    }

    internal void EnsureEnumerationValid(long capturedVersion)
    {
        ThrowIfDisposed();
        if (Volatile.Read(ref _state.Version) != capturedVersion)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree was modified during enumeration.");
        }
    }

    private static void ValidatePolicies()
    {
        if (TSplit.MaxLeafItems < 1)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree subdivision policy requires MaxLeafItems >= 1.");
        }

        if (TSplit.MaxDepth < 1 || TSplit.MaxDepth > MaxDepthLimit)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree subdivision policy requires MaxDepth in [1, 40].");
        }

        if (TSplit.MergeOnRemove && (TSplit.MergeThreshold < 0 || TSplit.MergeThreshold >= TSplit.MaxLeafItems))
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree merge threshold must be non-negative and below MaxLeafItems.");
        }
    }

    private static void ValidateRootBounds(in Aabb2D rootBounds)
    {
        if (!IsOrderedAndFinite(in rootBounds))
        {
            ThrowHelper.ThrowInvalidQuadBounds();
        }

        Vec2 center = rootBounds.Center;
        Vec2 extents = rootBounds.Extents;
        if (!(extents.X > 0f && extents.Y > 0f &&
              float.IsFinite(center.X) && float.IsFinite(center.Y) &&
              float.IsFinite(extents.X) && float.IsFinite(extents.Y)))
        {
            ThrowHelper.ThrowInvalidQuadBounds();
        }
    }

    private static bool IsOrderedAndFinite(in Aabb2D bounds) =>
        bounds.IsValid &&
        float.IsFinite(bounds.Min.X) && float.IsFinite(bounds.Min.Y) &&
        float.IsFinite(bounds.Max.X) && float.IsFinite(bounds.Max.Y);

    private void InitRootNode()
    {
        Vec2 center = _rootBounds.Center;
        Vec2 extents = _rootBounds.Extents;
        _nodes[0] = new QuadNode
        {
            CenterX = center.X,
            CenterY = center.Y,
            HalfX = extents.X,
            HalfY = extents.Y,
            FirstChildIndex = -1,
            HeadChunk = -1,
            ItemCount = 0,
            SubtreeCount = 0,
        };
        _nodeParents[0] = -1;
        _nodeHighWater = 1;
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _state.Lifecycle) == LifecycleState.Disposed)
        {
            ThrowHelper.ThrowObjectDisposed(nameof(QuadTree<TValue>));
        }
    }

    private void BeginMutation() => Volatile.Write(ref _state.Version, Volatile.Read(ref _state.Version) + 1L);

    private void EndMutation() => Volatile.Write(ref _state.Version, Volatile.Read(ref _state.Version) + 1L);

    private QuadHandle InsertUnderLock(in Aabb2D bounds, in TValue value)
    {
        BeginMutation();
        try
        {
            int entryIdx = AllocateEntrySlot(out uint generation);
            try
            {
                _ = InsertEntryIntoTree(entryIdx, generation, in bounds);
            }
            catch
            {
                RollbackEntrySlot(entryIdx);
                throw;
            }

            _values[entryIdx] = value;
            Volatile.Write(ref _count, _count + 1);
            return new QuadHandle((uint)entryIdx, generation, _epoch);
        }
        finally
        {
            EndMutation();
        }
    }

    private bool UpdateCore(in QuadHandle handle, in Aabb2D newBounds, bool hasValue, in TValue newValue)
    {
        if (!IsOrderedAndFinite(in newBounds))
        {
            ThrowHelper.ThrowArgumentOutOfRange(nameof(newBounds));
        }

        EnterOperation();
        try
        {
            ThrowIfDisposed();
            lock (_syncLock)
            {
                ThrowIfDisposed();
                if (!_rootBounds.Contains(in newBounds))
                {
                    return false;
                }

                if (!TryResolveLiveEntry(in handle, out int entryIdx))
                {
                    return false;
                }

                ref QuadEntryMeta meta = ref _entryMeta[entryIdx];
                int oldNodeIdx = meta.NodeIndex;
                uint generation = meta.Generation;
                QuadNode node = _nodes[oldNodeIdx];
                bool stayInNode;
                if (oldNodeIdx == 0)
                {
                    stayInNode = node.FirstChildIndex < 0 ||
                                 TPlacement.SelectChild(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in newBounds) < 0;
                }
                else
                {
                    stayInNode = TPlacement.FitsInNode(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in newBounds) &&
                                 (node.FirstChildIndex < 0 ||
                                  TPlacement.SelectChild(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in newBounds) < 0);
                }

                BeginMutation();
                try
                {
                    if (hasValue)
                    {
                        _values[entryIdx] = newValue;
                    }

                    if (stayInNode)
                    {
                        WriteLaneBounds(_entryMeta[entryIdx].ChunkIndex, _entryMeta[entryIdx].Lane, in newBounds);
                        return true;
                    }

                    int detachedFrom = DetachEntryFromNode(entryIdx);
                    int newNodeIdx = InsertEntryIntoTree(entryIdx, generation, in newBounds);
                    if (TSplit.MergeOnRemove && newNodeIdx != detachedFrom)
                    {
                        TryCollapseAncestors(detachedFrom);
                    }

                    return true;
                }
                finally
                {
                    EndMutation();
                }
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    private bool TryResolveLiveEntry(in QuadHandle handle, out int entryIdx)
    {
        if (handle.Epoch != _epoch || handle.Index >= (uint)_entryHighWater)
        {
            entryIdx = -1;
            return false;
        }

        int idx = (int)handle.Index;
        uint slotGeneration = _entryMeta[idx].Generation;
        if (slotGeneration != handle.Generation || (slotGeneration & 1u) == 0u)
        {
            entryIdx = -1;
            return false;
        }

        entryIdx = idx;
        return true;
    }

    private int AllocateEntrySlot(out uint generation)
    {
        int freeHead = _freeEntryHead;
        if (freeHead >= 0)
        {
            ref QuadEntryMeta meta = ref _entryMeta[freeHead];
            _freeEntryHead = meta.NodeIndex;
            uint nextGeneration = unchecked(meta.Generation + 1u);
            meta.Generation = nextGeneration;
            generation = nextGeneration;
            return freeHead;
        }

        int required = _entryHighWater + 1;
        if (required < 0)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree entry capacity overflowed.");
        }

        EnsureEntryCapacity(required);
        int idx = _entryHighWater++;
        _entryMeta[idx].Generation = 1u;
        generation = 1u;
        return idx;
    }

    private void RollbackEntrySlot(int entryIdx)
    {
        ref QuadEntryMeta meta = ref _entryMeta[entryIdx];
        meta.Generation = unchecked(meta.Generation + 1u);
        meta.NodeIndex = _freeEntryHead;
        _freeEntryHead = entryIdx;
    }

    private void EnsureEntryCapacity(int required)
    {
        if (required <= _entryMeta.Length)
        {
            return;
        }

        long grown = _entryMeta.Length == 0 ? 16L : (long)_entryMeta.Length * 2L;
        if (grown < required)
        {
            grown = required;
        }

        if (grown > int.MaxValue)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree entry capacity overflowed.");
        }

        int newCapacity = (int)grown;
        QuadEntryMeta[] meta = new QuadEntryMeta[newCapacity];
        TValue[] values = new TValue[newCapacity];
        Array.Copy(_entryMeta, meta, _entryHighWater);
        Array.Copy(_values, values, _entryHighWater);
        Volatile.Write(ref _entryMeta, meta);
        Volatile.Write(ref _values, values);
    }

    private void EnsureNodeCapacity(int required)
    {
        if (required <= _nodes.Length)
        {
            return;
        }

        long grown = _nodes.Length == 0 ? 16L : (long)_nodes.Length * 2L;
        if (grown < required)
        {
            grown = required;
        }

        if (grown > int.MaxValue)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree node capacity overflowed.");
        }

        int newCapacity = (int)grown;
        QuadNode[] nodes = new QuadNode[newCapacity];
        int[] parents = new int[newCapacity];
        Array.Copy(_nodes, nodes, _nodeHighWater);
        Array.Copy(_nodeParents, parents, _nodeHighWater);
        Volatile.Write(ref _nodes, nodes);
        Volatile.Write(ref _nodeParents, parents);
    }

    private void EnsureChunkCapacity(int required)
    {
        if (required <= _chunkLinks.Length)
        {
            return;
        }

        long grown = _chunkLinks.Length == 0 ? 16L : (long)_chunkLinks.Length * 2L;
        if (grown < required)
        {
            grown = required;
        }

        if (grown > MaxChunkCapacity)
        {
            ThrowHelper.ThrowInvalidOperation("QuadTree chunk capacity overflowed.");
        }

        int newCapacity = (int)grown;
        float[] bounds = new float[newCapacity << ChunkBoundsShift];
        ulong[] lanes = new ulong[newCapacity << ChunkLaneShift];
        ChunkLink[] links = new ChunkLink[newCapacity];
        int used = _chunkHighWater;
        Array.Copy(_chunkBounds, bounds, used << ChunkBoundsShift);
        Array.Copy(_chunkLanes, lanes, used << ChunkLaneShift);
        Array.Copy(_chunkLinks, links, used);
        Volatile.Write(ref _chunkBounds, bounds);
        Volatile.Write(ref _chunkLanes, lanes);
        Volatile.Write(ref _chunkLinks, links);
    }

    private int InsertEntryIntoTree(int entryIdx, uint generation, in Aabb2D bounds)
    {
        int nodeIdx = 0;
        int depth = 0;

        if (_rootBounds.Contains(in bounds))
        {
            while (true)
            {
                QuadNode node = _nodes[nodeIdx];
                if (node.FirstChildIndex < 0)
                {
                    if (node.ItemCount >= TSplit.MaxLeafItems &&
                        depth < TSplit.MaxDepth &&
                        node.HalfX * 0.5f > 0f &&
                        node.HalfY * 0.5f > 0f)
                    {
                        SplitNode(nodeIdx);
                        node = _nodes[nodeIdx];
                    }
                    else
                    {
                        break;
                    }
                }

                int childOffset = TPlacement.SelectChild(node.CenterX, node.CenterY, node.HalfX, node.HalfY, in bounds);
                if (childOffset < 0)
                {
                    break;
                }

                nodeIdx = node.FirstChildIndex + childOffset;
                depth++;
            }
        }

        InsertIntoNodeChunk(nodeIdx, entryIdx, generation, in bounds);
        _nodes[nodeIdx].ItemCount++;
        for (int cur = nodeIdx; cur >= 0; cur = _nodeParents[cur])
        {
            _nodes[cur].SubtreeCount++;
        }

        return nodeIdx;
    }

    private void SplitNode(int nodeIdx)
    {
        EnsureNodeCapacity(_nodeHighWater + 4);
        int firstChild = AllocateNodeBlock();

        QuadNode parent = _nodes[nodeIdx];
        float cx = parent.CenterX;
        float cy = parent.CenterY;
        float hx = parent.HalfX;
        float hy = parent.HalfY;
        float chx = hx * 0.5f;
        float chy = hy * 0.5f;
        int oldHeadChunk = parent.HeadChunk;

        for (int offset = 0; offset < 4; offset++)
        {
            int childIdx = firstChild + offset;
            ref QuadNode child = ref _nodes[childIdx];
            child.FirstChildIndex = -1;
            child.HeadChunk = -1;
            child.CenterX = (offset & 1) != 0 ? cx + chx : cx - chx;
            child.CenterY = (offset & 2) != 0 ? cy + chy : cy - chy;
            child.HalfX = chx;
            child.HalfY = chy;
            child.ItemCount = 0;
            child.SubtreeCount = 0;
            _nodeParents[childIdx] = nodeIdx;
        }

        ref QuadNode parentRef = ref _nodes[nodeIdx];
        parentRef.HeadChunk = -1;
        parentRef.ItemCount = 0;
        Volatile.Write(ref parentRef.FirstChildIndex, firstChild);

        Span<float> copyBounds = stackalloc float[BoundsFloatsPerChunk];
        Span<ulong> copyLanes = stackalloc ulong[LanesPerChunk];
        int chunkIdx = oldHeadChunk;
        while (chunkIdx >= 0)
        {
            ChunkLink oldLink = _chunkLinks[chunkIdx];
            int count = oldLink.Count;
            int oldBoundsBase = chunkIdx << ChunkBoundsShift;
            _chunkBounds.AsSpan(oldBoundsBase, BoundsFloatsPerChunk).CopyTo(copyBounds);
            int oldLaneBase = chunkIdx << ChunkLaneShift;
            _chunkLanes.AsSpan(oldLaneBase, LanesPerChunk).CopyTo(copyLanes);
            ReleaseChunk(chunkIdx);

            for (int lane = 0; lane < count; lane++)
            {
                Aabb2D itemBounds = new(
                    copyBounds[lane],
                    copyBounds[8 + lane],
                    copyBounds[16 + lane],
                    copyBounds[24 + lane]);
                ulong packed = copyLanes[lane];
                int entryIdx = (int)(uint)packed;
                uint generation = (uint)(packed >> 32);
                int childOffset = TPlacement.SelectChild(cx, cy, hx, hy, in itemBounds);
                int targetIdx = childOffset >= 0 ? firstChild + childOffset : nodeIdx;
                InsertIntoNodeChunk(targetIdx, entryIdx, generation, in itemBounds);
                ref QuadNode target = ref _nodes[targetIdx];
                target.ItemCount++;
                if (targetIdx != nodeIdx)
                {
                    target.SubtreeCount++;
                }
            }

            chunkIdx = oldLink.Next;
        }
    }

    private int AllocateNodeBlock()
    {
        int freeHead = _freeNodeBlockHead;
        if (freeHead >= 0)
        {
            _freeNodeBlockHead = _nodes[freeHead].FirstChildIndex;
            return freeHead;
        }

        int block = _nodeHighWater;
        _nodeHighWater = block + 4;
        return block;
    }

    private void InsertIntoNodeChunk(int nodeIdx, int entryIdx, uint generation, in Aabb2D bounds)
    {
        int head = _nodes[nodeIdx].HeadChunk;
        int chunkIdx;
        int lane;

        if (head < 0 || _chunkLinks[head].Count == LanesPerChunk)
        {
            EnsureChunkCapacity(_chunkHighWater + 1);
            int freeChunk = _freeChunkHead;
            if (freeChunk >= 0)
            {
                _freeChunkHead = _chunkLinks[freeChunk].Next;
                chunkIdx = freeChunk;
            }
            else
            {
                chunkIdx = _chunkHighWater++;
            }

            _activeChunkCount++;
            lane = 0;
            WriteLaneBounds(chunkIdx, lane, in bounds);
            _chunkLanes[(chunkIdx << ChunkLaneShift) + lane] = ((ulong)generation << 32) | (uint)entryIdx;
            SetEntryLocation(entryIdx, nodeIdx, chunkIdx, lane);
            ref ChunkLink link = ref _chunkLinks[chunkIdx];
            link.Next = _nodes[nodeIdx].HeadChunk;
            link.Count = 1;
            Volatile.Write(ref _nodes[nodeIdx].HeadChunk, chunkIdx);
            return;
        }

        chunkIdx = head;
        lane = _chunkLinks[head].Count;
        WriteLaneBounds(chunkIdx, lane, in bounds);
        _chunkLanes[(chunkIdx << ChunkLaneShift) + lane] = ((ulong)generation << 32) | (uint)entryIdx;
        SetEntryLocation(entryIdx, nodeIdx, chunkIdx, lane);
        _chunkLinks[head].Count = lane + 1;
    }

    private void SetEntryLocation(int entryIdx, int nodeIdx, int chunkIdx, int lane)
    {
        ref QuadEntryMeta meta = ref _entryMeta[entryIdx];
        meta.NodeIndex = nodeIdx;
        meta.ChunkIndex = chunkIdx;
        meta.Lane = lane;
    }

    private void ReleaseChunk(int chunkIdx)
    {
        ref ChunkLink link = ref _chunkLinks[chunkIdx];
        link.Count = 0;
        link.Next = _freeChunkHead;
        _freeChunkHead = chunkIdx;
        _activeChunkCount--;
    }

    private int DetachEntryFromNode(int entryIdx)
    {
        ref QuadEntryMeta meta = ref _entryMeta[entryIdx];
        int nodeIdx = meta.NodeIndex;
        int chunkIdx = meta.ChunkIndex;
        int lane = meta.Lane;
        int headChunkIdx = _nodes[nodeIdx].HeadChunk;
        ref ChunkLink headLink = ref _chunkLinks[headChunkIdx];
        int lastLane = headLink.Count - 1;

        if (chunkIdx != headChunkIdx || lane != lastLane)
        {
            Aabb2D movedBounds = ReadLaneBounds(headChunkIdx, lastLane);
            WriteLaneBounds(chunkIdx, lane, in movedBounds);
            ulong movedPacked = _chunkLanes[(headChunkIdx << ChunkLaneShift) + lastLane];
            _chunkLanes[(chunkIdx << ChunkLaneShift) + lane] = movedPacked;
            int movedEntryIdx = (int)(uint)movedPacked;
            _entryMeta[movedEntryIdx].ChunkIndex = chunkIdx;
            _entryMeta[movedEntryIdx].Lane = lane;
        }

        headLink.Count = lastLane;
        if (lastLane == 0)
        {
            _nodes[nodeIdx].HeadChunk = headLink.Next;
            ReleaseChunk(headChunkIdx);
        }

        _nodes[nodeIdx].ItemCount--;
        for (int cur = nodeIdx; cur >= 0; cur = _nodeParents[cur])
        {
            _nodes[cur].SubtreeCount--;
        }

        return nodeIdx;
    }

    private void TryCollapseAncestors(int startNodeIdx)
    {
        int parentIdx = _nodeParents[startNodeIdx];
        Span<float> copyBounds = stackalloc float[BoundsFloatsPerChunk];
        Span<ulong> copyLanes = stackalloc ulong[LanesPerChunk];

        while (parentIdx >= 0)
        {
            ref QuadNode parent = ref _nodes[parentIdx];
            if (parent.SubtreeCount > TSplit.MergeThreshold)
            {
                return;
            }

            int firstChild = parent.FirstChildIndex;
            if (firstChild < 0)
            {
                return;
            }

            if (_nodes[firstChild].FirstChildIndex >= 0 ||
                _nodes[firstChild + 1].FirstChildIndex >= 0 ||
                _nodes[firstChild + 2].FirstChildIndex >= 0 ||
                _nodes[firstChild + 3].FirstChildIndex >= 0)
            {
                return;
            }

            for (int offset = 0; offset < 4; offset++)
            {
                int childIdx = firstChild + offset;
                int chunkIdx = _nodes[childIdx].HeadChunk;
                _nodes[childIdx].HeadChunk = -1;
                _nodes[childIdx].ItemCount = 0;
                _nodes[childIdx].SubtreeCount = 0;

                while (chunkIdx >= 0)
                {
                    ChunkLink link = _chunkLinks[chunkIdx];
                    int count = link.Count;
                    int boundsBase = chunkIdx << ChunkBoundsShift;
                    _chunkBounds.AsSpan(boundsBase, BoundsFloatsPerChunk).CopyTo(copyBounds);
                    int laneBase = chunkIdx << ChunkLaneShift;
                    _chunkLanes.AsSpan(laneBase, LanesPerChunk).CopyTo(copyLanes);
                    ReleaseChunk(chunkIdx);

                    for (int lane = 0; lane < count; lane++)
                    {
                        Aabb2D itemBounds = new(
                            copyBounds[lane],
                            copyBounds[8 + lane],
                            copyBounds[16 + lane],
                            copyBounds[24 + lane]);
                        ulong packed = copyLanes[lane];
                        int entryIdx = (int)(uint)packed;
                        uint generation = (uint)(packed >> 32);
                        InsertIntoNodeChunk(parentIdx, entryIdx, generation, in itemBounds);
                        _nodes[parentIdx].ItemCount++;
                    }

                    chunkIdx = link.Next;
                }
            }

            parent = ref _nodes[parentIdx];
            Volatile.Write(ref parent.FirstChildIndex, -1);
            _nodes[firstChild].FirstChildIndex = _freeNodeBlockHead;
            _freeNodeBlockHead = firstChild;
            parentIdx = _nodeParents[parentIdx];
        }
    }

    private Aabb2D ReadLaneBounds(int chunkIdx, int lane)
    {
        int b = chunkIdx << ChunkBoundsShift;
        return new Aabb2D(_chunkBounds[b + lane], _chunkBounds[b + 8 + lane], _chunkBounds[b + 16 + lane], _chunkBounds[b + 24 + lane]);
    }

    private void WriteLaneBounds(int chunkIdx, int lane, in Aabb2D bounds)
    {
        int b = chunkIdx << ChunkBoundsShift;
        _chunkBounds[b + lane] = bounds.Min.X;
        _chunkBounds[b + 8 + lane] = bounds.Min.Y;
        _chunkBounds[b + 16 + lane] = bounds.Max.X;
        _chunkBounds[b + 24 + lane] = bounds.Max.Y;
    }

    private Aabb2D ReadEntryBounds(in QuadEntryMeta meta) => ReadLaneBounds(meta.ChunkIndex, meta.Lane);

    private void ResetEmptyStorage()
    {
        _entryHighWater = 0;
        _freeEntryHead = -1;
        _chunkHighWater = 0;
        _activeChunkCount = 0;
        _freeChunkHead = -1;
        _freeNodeBlockHead = -1;
        QuadNode[] nodes = new QuadNode[4];
        int[] parents = new int[4];
        Volatile.Write(ref _nodes, nodes);
        Volatile.Write(ref _nodeParents, parents);
        Volatile.Write(ref _chunkBounds, []);
        Volatile.Write(ref _chunkLanes, []);
        Volatile.Write(ref _chunkLinks, []);
        Volatile.Write(ref _entryMeta, []);
        Volatile.Write(ref _values, []);
        InitRootNode();
    }

    private void CompactChunks()
    {
        int active = _activeChunkCount;
        if (_freeChunkHead < 0 && _chunkHighWater == active && _chunkLinks.Length == active)
        {
            return;
        }

        float[] newBounds = active == 0 ? [] : new float[active << ChunkBoundsShift];
        ulong[] newLanes = active == 0 ? [] : new ulong[active << ChunkLaneShift];
        ChunkLink[] newLinks = active == 0 ? [] : new ChunkLink[active];
        int writeCursor = 0;

        for (int nodeIdx = 0; nodeIdx < _nodeHighWater; nodeIdx++)
        {
            int oldChunk = _nodes[nodeIdx].HeadChunk;
            if (oldChunk < 0)
            {
                continue;
            }

            int newHead = -1;
            int prevNew = -1;
            while (oldChunk >= 0)
            {
                ChunkLink oldLink = _chunkLinks[oldChunk];
                int newIdx = writeCursor++;
                Array.Copy(_chunkBounds, oldChunk << ChunkBoundsShift, newBounds, newIdx << ChunkBoundsShift, BoundsFloatsPerChunk);
                Array.Copy(_chunkLanes, oldChunk << ChunkLaneShift, newLanes, newIdx << ChunkLaneShift, LanesPerChunk);
                newLinks[newIdx] = new ChunkLink { Next = -1, Count = oldLink.Count };

                int newLaneBase = newIdx << ChunkLaneShift;
                for (int lane = 0; lane < oldLink.Count; lane++)
                {
                    int entryIdx = (int)(uint)newLanes[newLaneBase + lane];
                    _entryMeta[entryIdx].ChunkIndex = newIdx;
                }

                if (prevNew < 0)
                {
                    newHead = newIdx;
                }
                else
                {
                    newLinks[prevNew].Next = newIdx;
                }

                prevNew = newIdx;
                oldChunk = oldLink.Next;
            }

            _nodes[nodeIdx].HeadChunk = newHead;
        }

        Volatile.Write(ref _chunkBounds, newBounds);
        Volatile.Write(ref _chunkLanes, newLanes);
        Volatile.Write(ref _chunkLinks, newLinks);
        _chunkHighWater = writeCursor;
        _freeChunkHead = -1;
    }

    private void TrimNodeStorage()
    {
        int used = _nodeHighWater;
        if (used >= _nodes.Length)
        {
            return;
        }

        QuadNode[] nodes = new QuadNode[used];
        int[] parents = new int[used];
        Array.Copy(_nodes, nodes, used);
        Array.Copy(_nodeParents, parents, used);
        Volatile.Write(ref _nodes, nodes);
        Volatile.Write(ref _nodeParents, parents);
    }

    private void TrimEntryStorage()
    {
        int used = _entryHighWater;
        if (used >= _entryMeta.Length)
        {
            return;
        }

        QuadEntryMeta[] meta = new QuadEntryMeta[used];
        TValue[] values = new TValue[used];
        Array.Copy(_entryMeta, meta, used);
        Array.Copy(_values, values, used);
        Volatile.Write(ref _entryMeta, meta);
        Volatile.Write(ref _values, values);
    }
}

public sealed class QuadTree<TValue> : QuadTree<TValue, TightPlacementPolicy, BalancedSplitPolicy>
    where TValue : unmanaged
{
    public QuadTree(in Aabb2D rootBounds)
        : base(in rootBounds)
    {
    }

    public QuadTree(in Aabb2D rootBounds, in QuadTreeConfig config)
        : base(in rootBounds, in config)
    {
    }
}
