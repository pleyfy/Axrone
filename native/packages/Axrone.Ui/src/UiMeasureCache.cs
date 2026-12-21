namespace Axrone.Ui;

/// <summary>
/// Open-addressing measure cache keyed by node identity. Entries survive across
/// a measure pass so arrange can read child sizes; a new pass clears the table
/// in place, which keeps the steady-state layout loop allocation-free.
/// </summary>
internal sealed class UiMeasureCache
{
    private struct Entry
    {
        public uint Key;
        public uint Generation;
        public UiMeasureConstraints Constraints;
        public UiSize Size;
        public float Baseline;
        public bool HasBaseline;
        public bool Complete;
    }

    private const int InitialCapacity = 64;
    private const uint HashMultiplier = 2654435761U;

    private Entry[] _entries = new Entry[InitialCapacity];
    private uint _generation = 1;
    private int _count;

    public int Count => _count;

    public void Clear()
    {
        _count = 0;
        uint next = _generation + 1;
        if (next == 0)
        {
            Array.Clear(_entries, 0, _entries.Length);
            next = 1;
        }

        _generation = next;
    }

    public bool TryGetInProgress(uint key)
    {
        // Zero is the empty-slot sentinel, never a node identity; reporting it
        // as in-progress is what turned invalid identifiers into fake cycles.
        if (key == 0)
        {
            return false;
        }

        int index = Find(key);
        ref Entry entry = ref _entries[index];
        return entry.Generation == _generation && entry.Key == key && !entry.Complete;
    }

    public bool TryGetComplete(uint key, out UiMeasureResult result)
    {
        if (key == 0)
        {
            result = default;
            return false;
        }

        int index = Find(key);
        ref Entry entry = ref _entries[index];
        if (entry.Generation == _generation && entry.Key == key && entry.Complete)
        {
            result = new UiMeasureResult(entry.Size, entry.Baseline, entry.HasBaseline);
            return true;
        }

        result = default;
        return false;
    }

    public bool TryGetComplete(uint key, in UiMeasureConstraints constraints, out UiMeasureResult result)
    {
        if (key == 0)
        {
            result = default;
            return false;
        }

        int index = Find(key);
        ref Entry entry = ref _entries[index];
        if (entry.Generation == _generation && entry.Key == key && entry.Complete && entry.Constraints == constraints)
        {
            result = new UiMeasureResult(entry.Size, entry.Baseline, entry.HasBaseline);
            return true;
        }

        result = default;
        return false;
    }

    public void SetInProgress(uint key)
    {
        if (key == 0)
        {
            UiThrowHelper.ThrowInvalidCacheKey();
        }

        int index = Find(key);
        ref Entry entry = ref _entries[index];
        if (entry.Generation == _generation && entry.Key == key)
        {
            entry.Complete = false;
            return;
        }

        entry.Key = key;
        entry.Generation = _generation;
        entry.Complete = false;
        _count++;
        GrowIfNeeded();
    }

    public void Store(uint key, in UiMeasureResult result) =>
        Store(key, default(UiMeasureConstraints), in result);

    public void Store(uint key, in UiMeasureConstraints constraints, in UiMeasureResult result)
    {
        if (key == 0)
        {
            UiThrowHelper.ThrowInvalidCacheKey();
        }

        int index = Find(key);
        ref Entry entry = ref _entries[index];
        if (entry.Generation != _generation || entry.Key != key)
        {
            entry.Key = key;
            entry.Generation = _generation;
            _count++;
            GrowIfNeeded();
            index = Find(key);
            entry = ref _entries[index];
        }

        entry.Constraints = constraints;
        entry.Size = result.Size;
        entry.Baseline = result.Baseline;
        entry.HasBaseline = result.HasBaseline;
        entry.Complete = true;
    }

    private int Find(uint key)
    {
        uint mask = (uint)(_entries.Length - 1);
        uint index = (key * HashMultiplier) & mask;
        uint gen = _generation;
        while (true)
        {
            ref Entry entry = ref _entries[index];
            if (entry.Generation != gen || entry.Key == key)
            {
                return (int)index;
            }

            index = (index + 1) & mask;
        }
    }

    private void GrowIfNeeded()
    {
        if (_count * 2 < _entries.Length)
        {
            return;
        }

        Entry[] previous = _entries;
        Entry[] next = new Entry[previous.Length * 2];
        uint mask = (uint)(next.Length - 1);
        uint gen = _generation;
        for (int i = 0; i < previous.Length; i++)
        {
            Entry entry = previous[i];
            if (entry.Generation != gen)
            {
                continue;
            }

            uint index = (entry.Key * HashMultiplier) & mask;
            while (next[index].Generation == gen)
            {
                index = (index + 1) & mask;
            }

            next[index] = entry;
        }

        _entries = next;
    }
}
