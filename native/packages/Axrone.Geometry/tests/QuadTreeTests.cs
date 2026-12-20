namespace Axrone.Geometry.Tests;

using Axrone.Geometry;
using Axrone.Numeric;

using FluentAssertions;
using Xunit;

public class QuadTreeTests
{
    private static readonly Aabb2D s_root = new(0f, 0f, 16f, 16f);

    private static Aabb2D Box(float x, float y, float width, float height) =>
        new(x, y, x + width, y + height);

    private static QuadTree<int> CreateTree() => new(in s_root);

    [Fact]
    public void QueryOverlaps_ReturnsIntersectingItems()
    {
        using QuadTree<int> tree = CreateTree();
        Aabb2D a = Box(1f, 1f, 2f, 2f);
        Aabb2D b = Box(5f, 5f, 2f, 2f);
        Aabb2D c = Box(15f, 15f, 1f, 1f);
        QuadHandle ha = tree.Insert(in a, 1);
        QuadHandle hb = tree.Insert(in b, 2);
        QuadHandle hc = tree.Insert(in c, 3);

        ha.IsValid.Should().BeTrue();
        hb.IsValid.Should().BeTrue();
        hc.IsValid.Should().BeTrue();

        Span<int> buffer = stackalloc int[8];
        SpanBufferVisitor<int> visitor = new(buffer);
        int matched = tree.QueryOverlaps(new Aabb2D(0f, 0f, 6f, 6f), ref visitor);

        matched.Should().Be(2);
        visitor.Count.Should().Be(2);
        buffer[..visitor.Count].ToArray().OrderBy(v => v).Should().Equal(1, 2);
    }

    [Fact]
    public void Insert_OutsideRootBounds_IsRejected()
    {
        using QuadTree<int> tree = CreateTree();
        Aabb2D outside = Box(20f, 20f, 1f, 1f);

        tree.TryInsert(in outside, 1, out QuadHandle handle).Should().BeFalse();
        handle.IsValid.Should().BeFalse();
        tree.Count.Should().Be(0);

        Action act = () => tree.Insert(in outside, 1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Remove_InvalidatesHandle()
    {
        using QuadTree<int> tree = CreateTree();
        Aabb2D a = Box(1f, 1f, 1f, 1f);
        QuadHandle h = tree.Insert(in a, 7);

        tree.IsAlive(h).Should().BeTrue();
        tree.Remove(h).Should().BeTrue();
        tree.Count.Should().Be(0);
        tree.IsAlive(h).Should().BeFalse();
        tree.Remove(h).Should().BeFalse();
        tree.TryGetValue(h, out _).Should().BeFalse();
    }

    [Fact]
    public void Split_RedistributesItems_AndQueriesStillMatch()
    {
        QuadTree<int, TightPlacementPolicy, FineSplitPolicy> tree = new(
            in s_root,
            new QuadTreeConfig { InitialNodeCapacity = 4, InitialElementCapacity = 4 });

        using (tree)
        {
            for (int i = 0; i < 12; i++)
            {
                Aabb2D box = Box(i + 0.25f, i + 0.25f, 0.5f, 0.5f);
                tree.Insert(in box, i).IsValid.Should().BeTrue();
            }

            tree.Count.Should().Be(12);
            tree.NodeHighWater.Should().BeGreaterThan(4);

            Span<int> buffer = stackalloc int[16];
            SpanBufferVisitor<int> visitor = new(buffer);
            int matched = tree.QueryOverlaps(in s_root, ref visitor);

            matched.Should().Be(12);
            buffer[..visitor.Count].ToArray().Should().BeEquivalentTo(Enumerable.Range(0, 12));
        }
    }

    [Fact]
    public void DefaultCtor_UsesRealDefaults_AndSplits()
    {
        using QuadTree<int> tree = CreateTree();

        for (int i = 0; i < 12; i++)
        {
            Aabb2D box = Box((i * 3 % 15) + 0.25f, (i * 5 % 15) + 0.25f, 0.5f, 0.5f);
            tree.Insert(in box, i).IsValid.Should().BeTrue();
        }

        tree.Count.Should().Be(12);
        tree.NodeHighWater.Should().BeGreaterThan(1);
    }

    [Fact]
    public void QueryContains_ReturnsOnlyFullyContainedItems()
    {
        using QuadTree<int> tree = CreateTree();
        Aabb2D inside = Box(1f, 1f, 2f, 2f);
        Aabb2D touching = Box(3f, 3f, 2f, 2f);
        Aabb2D straddling = Box(4f, 4f, 4f, 4f);

        tree.Insert(in inside, 1);
        tree.Insert(in touching, 2);
        tree.Insert(in straddling, 3);

        Aabb2D query = new(0f, 0f, 5f, 5f);
        Span<int> buffer = stackalloc int[8];
        SpanBufferVisitor<int> visitor = new(buffer);
        int matched = tree.QueryContains(in query, ref visitor);

        matched.Should().Be(2);
        buffer[..visitor.Count].ToArray().OrderBy(v => v).Should().Equal(1, 2);
    }

    [Fact]
    public void FindNearest_ReturnsClosestItem()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 10);
        tree.Insert(Box(5f, 5f, 1f, 1f), 20);
        tree.Insert(Box(10f, 10f, 1f, 1f), 30);

        NearestQueryResult<int> result = tree.FindNearest(new Vec2(1.5f, 0.5f));

        result.IsFound.Should().BeTrue();
        result.Value.Should().Be(10);
        result.DistanceSquared.Should().BeApproximately(0.25f, 1e-5f);
        result.Handle.IsValid.Should().BeTrue();
        result.Bounds.Should().Be(Box(1f, 1f, 1f, 1f));

        tree.FindNearest(new Vec2(1.5f, 0.5f), out QuadHit<int> hit, out float distanceSquared).Should().BeTrue();
        hit.Value.Should().Be(10);
        distanceSquared.Should().BeApproximately(0.25f, 1e-5f);
    }

    [Fact]
    public void FindNearest_TargetInsideBox_ReportsZeroDistance()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 2f, 2f), 10);
        tree.Insert(Box(5f, 5f, 1f, 1f), 20);

        NearestQueryResult<int> result = tree.FindNearest(new Vec2(1.5f, 1.5f));

        result.IsFound.Should().BeTrue();
        result.Value.Should().Be(10);
        result.DistanceSquared.Should().Be(0f);
    }

    [Fact]
    public void FindNearest_EmptyTree_ReportsEmpty()
    {
        using QuadTree<int> tree = CreateTree();

        NearestQueryResult<int> result = tree.FindNearest(new Vec2(8f, 8f));

        result.IsFound.Should().BeFalse();
        result.Kind.Should().Be(NearestResultKind.Empty);
        tree.FindNearest(new Vec2(8f, 8f), out _, out float distanceSquared).Should().BeFalse();
        distanceSquared.Should().Be(float.PositiveInfinity);
    }

    [Fact]
    public void Update_MovesItem_ToNewRegion()
    {
        using QuadTree<int> tree = CreateTree();
        QuadHandle handle = tree.Insert(Box(1f, 1f, 2f, 2f), 42);
        Aabb2D moved = Box(12f, 12f, 2f, 2f);

        tree.Update(handle, in moved).Should().BeTrue();

        Span<int> buffer = stackalloc int[4];
        SpanBufferVisitor<int> oldVisitor = new(buffer);
        tree.QueryOverlaps(Box(0f, 0f, 4f, 4f), ref oldVisitor).Should().Be(0);

        SpanBufferVisitor<int> newVisitor = new(buffer);
        tree.QueryOverlaps(Box(11f, 11f, 4f, 4f), ref newVisitor).Should().Be(1);
        buffer[0].Should().Be(42);

        tree.TryGetBounds(handle, out Aabb2D stored).Should().BeTrue();
        stored.Should().Be(moved);
        tree.IsAlive(handle).Should().BeTrue();
    }

    [Fact]
    public void Update_WithValue_ReplacesPayload()
    {
        using QuadTree<int> tree = CreateTree();
        QuadHandle handle = tree.Insert(Box(1f, 1f, 2f, 2f), 1);
        Aabb2D moved = Box(11f, 11f, 2f, 2f);

        tree.Update(handle, in moved, 9).Should().BeTrue();

        tree.TryGetValue(handle, out int value).Should().BeTrue();
        value.Should().Be(9);
        tree.TryGetBounds(handle, out Aabb2D stored).Should().BeTrue();
        stored.Should().Be(moved);
    }

    [Fact]
    public void Update_OutsideRoot_IsRejected()
    {
        using QuadTree<int> tree = CreateTree();
        Aabb2D original = Box(1f, 1f, 2f, 2f);
        QuadHandle handle = tree.Insert(in original, 5);

        tree.Update(handle, Box(30f, 30f, 1f, 1f)).Should().BeFalse();

        tree.TryGetBounds(handle, out Aabb2D stored).Should().BeTrue();
        stored.Should().Be(original);
    }

    [Fact]
    public void TightPlacement_FitsInNode_AcceptsBoundaryTouchingItem()
    {
        Aabb2D boundary = Box(0f, 0f, 2f, 2f);
        Aabb2D outside = new(-0.5f, 0f, 2f, 2f);

        TightPlacementPolicy.FitsInNode(4f, 4f, 4f, 4f, in boundary).Should().BeTrue();
        TightPlacementPolicy.FitsInNode(4f, 4f, 4f, 4f, in outside).Should().BeFalse();
        TightPlacementPolicy.SelectChild(4f, 4f, 4f, 4f, in boundary).Should().Be(0);
    }

    [Fact]
    public void Clear_DropsItems_AndInvalidatesHandles()
    {
        using QuadTree<int> tree = CreateTree();
        QuadHandle a = tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        QuadHandle b = tree.Insert(Box(2f, 2f, 1f, 1f), 2);

        tree.Clear();

        tree.Count.Should().Be(0);
        tree.IsEmpty.Should().BeTrue();
        tree.IsAlive(a).Should().BeFalse();
        tree.IsAlive(b).Should().BeFalse();
        tree.Remove(a).Should().BeFalse();

        Span<int> buffer = stackalloc int[4];
        SpanBufferVisitor<int> visitor = new(buffer);
        tree.QueryOverlaps(in s_root, ref visitor).Should().Be(0);

        QuadHandle c = tree.Insert(Box(3f, 3f, 1f, 1f), 3);
        c.IsValid.Should().BeTrue();
        c.Epoch.Should().NotBe(a.Epoch);
        tree.IsAlive(c).Should().BeTrue();
    }

    [Fact]
    public void Handle_Generation_Advances_WhenSlotIsReused()
    {
        using QuadTree<int> tree = CreateTree();
        QuadHandle first = tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.Remove(first).Should().BeTrue();

        QuadHandle second = tree.Insert(Box(2f, 2f, 1f, 1f), 2);

        second.Index.Should().Be(first.Index);
        second.Generation.Should().NotBe(first.Generation);
        tree.IsAlive(first).Should().BeFalse();
        tree.IsAlive(second).Should().BeTrue();
        tree.TryGetValue(second, out int value).Should().BeTrue();
        value.Should().Be(2);
    }

    [Fact]
    public void EnumerateOverlaps_YieldsMatchingHits()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.Insert(Box(5f, 5f, 1f, 1f), 2);
        tree.Insert(Box(15f, 15f, 1f, 1f), 3);

        List<int> seen = [];
        foreach (QuadHit<int> hit in tree.EnumerateOverlaps(Box(0f, 0f, 7f, 7f)))
        {
            hit.Handle.IsValid.Should().BeTrue();
            seen.Add(hit.Value);
        }

        seen.OrderBy(v => v).Should().Equal(1, 2);
    }

    [Fact]
    public void EnumerateOverlaps_CurrentBeforeMoveNext_IsInvalid()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);

        QuadOverlapEnumerator<int, TightPlacementPolicy, BalancedSplitPolicy> enumerator =
            tree.EnumerateOverlaps(in s_root).GetEnumerator();

        enumerator.Current.Handle.IsValid.Should().BeFalse();
        enumerator.MoveNext().Should().BeTrue();
        enumerator.MoveNext().Should().BeFalse();
        enumerator.Dispose();
    }

    [Fact]
    public void EnumerateOverlaps_Throws_WhenTreeMutates()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);

        QuadOverlapEnumerator<int, TightPlacementPolicy, BalancedSplitPolicy> enumerator =
            tree.EnumerateOverlaps(in s_root).GetEnumerator();
        enumerator.MoveNext().Should().BeTrue();

        tree.Insert(Box(2f, 2f, 1f, 1f), 2);

        bool threw = false;
        try
        {
            enumerator.MoveNext();
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        threw.Should().BeTrue();
        enumerator.Dispose();
    }

    [Fact]
    public void SpanBufferVisitor_StopsWhenFull()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.Insert(Box(2f, 2f, 1f, 1f), 2);
        tree.Insert(Box(3f, 3f, 1f, 1f), 3);

        Span<int> buffer = stackalloc int[1];
        SpanBufferVisitor<int> visitor = new(buffer);
        tree.QueryOverlaps(in s_root, ref visitor);

        visitor.Count.Should().Be(1);
    }

    [Fact]
    public void Dispose_PoisonsOperations()
    {
        QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.Dispose();

        Action insert = () => tree.Insert(Box(2f, 2f, 1f, 1f), 2);
        insert.Should().Throw<ObjectDisposedException>();

        Span<int> buffer = stackalloc int[4];
        SpanBufferVisitor<int> visitor = new(buffer);
        bool threw = false;
        try
        {
            tree.QueryOverlaps(in s_root, ref visitor);
        }
        catch (ObjectDisposedException)
        {
            threw = true;
        }

        threw.Should().BeTrue();
    }

    [Fact]
    public void Dispose_WaitsForLiveEnumeration()
    {
        QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);

        QuadOverlapEnumerator<int, TightPlacementPolicy, BalancedSplitPolicy> enumerator =
            tree.EnumerateOverlaps(in s_root).GetEnumerator();
        enumerator.MoveNext().Should().BeTrue();

        Task disposeTask = Task.Run(() => tree.Dispose());
        Thread.Sleep(50);
        disposeTask.IsCompleted.Should().BeFalse();

        enumerator.Dispose();

        long deadline = Environment.TickCount64 + 5000;
        while (!disposeTask.IsCompleted)
        {
            if (Environment.TickCount64 > deadline)
            {
                Assert.Fail("Dispose did not complete after the enumerator was released.");
            }

            Thread.Sleep(0);
        }

        disposeTask.Exception.Should().BeNull();
    }

    [Fact]
    public void Config_Guards_RejectInvalid()
    {
        Action nodeCapacity = () => _ = new QuadTreeConfig { InitialNodeCapacity = 3 };
        Action elementCapacity = () => _ = new QuadTreeConfig { InitialElementCapacity = 0 };

        nodeCapacity.Should().Throw<ArgumentOutOfRangeException>();
        elementCapacity.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Config_Defaults_AreRealValues()
    {
        QuadTreeConfig config = new();

        config.InitialNodeCapacity.Should().Be(256);
        config.InitialElementCapacity.Should().Be(1024);
    }

    [Fact]
    public void Ctor_InvalidRoot_Throws()
    {
        Action inverted = () => _ = new QuadTree<int>(new Aabb2D(new Vec2(5f, 5f), new Vec2(1f, 1f)));
        Action flat = () => _ = new QuadTree<int>(new Aabb2D(new Vec2(1f, 1f), new Vec2(1f, 5f)));

        inverted.Should().Throw<ArgumentException>();
        flat.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Builder_BuildsConfiguredTree()
    {
        using QuadTree<int> tree = QuadTreeBuilder
            .Create()
            .WithBounds(in s_root)
            .WithConfig(new QuadTreeConfig { InitialNodeCapacity = 8, InitialElementCapacity = 32 })
            .Build<int>();

        tree.Insert(Box(3f, 3f, 1f, 1f), 42).IsValid.Should().BeTrue();
        tree.Count.Should().Be(1);
        tree.Bounds.Should().Be(s_root);

        using QuadTree<int, LoosePlacementPolicy, FineSplitPolicy> custom = QuadTreeBuilder
            .Create()
            .WithBounds(in s_root)
            .Build<int, LoosePlacementPolicy, FineSplitPolicy>();

        custom.Insert(Box(3f, 3f, 1f, 1f), 42).IsValid.Should().BeTrue();
        custom.Count.Should().Be(1);
    }

    [Fact]
    public void Remove_CollapsesMergedNodes_AndReusesNodeBlock()
    {
        QuadTree<int, TightPlacementPolicy, BalancedSplitPolicy> tree = new(
            in s_root,
            new QuadTreeConfig { InitialNodeCapacity = 4, InitialElementCapacity = 16 });

        using (tree)
        {
            QuadHandle[] handles = new QuadHandle[9];
            float[] xs = [2f, 10.5f, 2f, 10.5f, 3f, 11f, 3f, 11f, 5f];
            float[] ys = [2f, 2f, 10.5f, 10.5f, 3f, 3f, 11f, 11f, 5f];
            for (int i = 0; i < handles.Length; i++)
            {
                Aabb2D box = Box(xs[i], ys[i], 0.5f, 0.5f);
                handles[i] = tree.Insert(in box, i);
            }

            tree.NodeHighWater.Should().Be(5);

            for (int i = 0; i < 5; i++)
            {
                tree.Remove(handles[i]).Should().BeTrue();
            }

            tree.FreeNodeBlockHead.Should().Be(1);
            tree.NodeHighWater.Should().Be(5);
            tree.Count.Should().Be(4);

            float[] extraXs = [6f, 12f, 6f, 12f, 7f];
            float[] extraYs = [6f, 13f, 13f, 6f, 7f];
            for (int i = 0; i < extraXs.Length; i++)
            {
                Aabb2D box = Box(extraXs[i], extraYs[i], 0.5f, 0.5f);
                tree.Insert(in box, 100 + i).IsValid.Should().BeTrue();
            }

            tree.NodeHighWater.Should().Be(5);
            tree.FreeNodeBlockHead.Should().Be(-1);
        }
    }

    [Fact]
    public void Reserve_PreallocatesCapacity()
    {
        using QuadTree<int> tree = CreateTree();

        Action negative = () => tree.Reserve(-1);
        negative.Should().Throw<ArgumentOutOfRangeException>();

        tree.Reserve(128);
        tree.Insert(Box(1f, 1f, 1f, 1f), 1).IsValid.Should().BeTrue();
        tree.Count.Should().Be(1);
    }

    [Fact]
    public void TrimExcess_ReleasesUnusedCapacity()
    {
        using QuadTree<int> tree = CreateTree();
        for (int i = 0; i < 32; i++)
        {
            Aabb2D box = Box(i * 0.25f, i * 0.25f, 0.2f, 0.2f);
            tree.Insert(in box, i).IsValid.Should().BeTrue();
        }

        tree.Count.Should().Be(32);
        tree.EntryHighWater.Should().Be(32);

        tree.Clear();
        tree.TrimExcess();

        tree.NodeHighWater.Should().Be(1);
        tree.EntryHighWater.Should().Be(0);
        tree.ActiveChunkCount.Should().Be(0);

        QuadHandle handle = tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.IsAlive(handle).Should().BeTrue();
        tree.Count.Should().Be(1);
    }

    [Fact]
    public void QueryPoint_ReportsBoxesContainingPoint()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 2f, 2f), 1);
        tree.Insert(Box(5f, 5f, 2f, 2f), 2);
        tree.Insert(new Aabb2D(2f, 2f, 2f, 2f), 3);

        Span<int> buffer = stackalloc int[8];
        SpanBufferVisitor<int> visitor = new(buffer);
        int matched = tree.QueryPoint(2f, 2f, ref visitor);

        matched.Should().Be(2);
        buffer[..visitor.Count].ToArray().OrderBy(v => v).Should().Equal(1, 3);
    }

    [Fact]
    public void QueryCircle_ReportsBoxesWithinRadius()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(0f, 0f, 1f, 1f), 1);
        tree.Insert(Box(7f, 7f, 2f, 2f), 2);
        tree.Insert(Box(12f, 8f, 1f, 1f), 3);

        Span<int> buffer = stackalloc int[8];
        SpanBufferVisitor<int> visitor = new(buffer);
        int matched = tree.QueryCircle(8f, 8f, 4f, ref visitor);

        matched.Should().Be(2);
        buffer[..visitor.Count].ToArray().OrderBy(v => v).Should().Equal(2, 3);
    }

    [Fact]
    public void Raycast_ReportsHits_AndFirstReturnsClosest()
    {
        using QuadTree<int> tree = CreateTree();
        QuadHandle near = tree.Insert(Box(2f, 3f, 1f, 1f), 1);
        tree.Insert(Box(10f, 3f, 1f, 1f), 2);
        tree.Insert(Box(2f, 10f, 1f, 1f), 3);

        Ray2D ray = new(new Vec2(0f, 3.5f), new Vec2(1f, 0f));
        Span<int> values = stackalloc int[4];
        Span<float> distances = stackalloc float[4];
        RayCollector collector = new(values, distances);
        int matched = tree.QueryRaycast(in ray, 100f, ref collector);

        matched.Should().Be(2);
        collector.Count.Should().Be(2);
        values[..collector.Count].ToArray().OrderBy(v => v).Should().Equal(1, 2);
        distances[..collector.Count].ToArray().OrderBy(v => v).Should().Equal(2f, 10f);

        tree.TryRaycastFirst(in ray, 100f, out QuadHandle handle, out Aabb2D bounds, out int value, out float tHit).Should().BeTrue();
        handle.Should().Be(near);
        value.Should().Be(1);
        tHit.Should().BeApproximately(2f, 1e-4f);
        bounds.Should().Be(Box(2f, 3f, 1f, 1f));

        tree.TryRaycastFirst(in ray, 1f, out _, out _, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void CountOverlaps_AnyOverlap_CollectOverlaps_Agree()
    {
        using QuadTree<int> tree = CreateTree();
        tree.Insert(Box(1f, 1f, 1f, 1f), 1);
        tree.Insert(Box(2f, 2f, 1f, 1f), 2);
        tree.Insert(Box(14f, 14f, 1f, 1f), 3);

        Aabb2D region = Box(0f, 0f, 5f, 5f);
        tree.CountOverlaps(in region).Should().Be(2);
        tree.AnyOverlap(in region).Should().BeTrue();
        tree.AnyOverlap(Box(8f, 8f, 1f, 1f)).Should().BeFalse();

        Span<QuadHandle> handles = stackalloc QuadHandle[8];
        int collected = tree.CollectOverlaps(in region, handles);
        collected.Should().Be(2);
    }

    private ref struct RayCollector : IQuadRayVisitor<int>
    {
        private readonly Span<int> _values;
        private readonly Span<float> _distances;

        public int Count;

        public RayCollector(Span<int> values, Span<float> distances)
        {
            _values = values;
            _distances = distances;
            Count = 0;
        }

        public bool Visit(QuadHandle handle, in Aabb2D bounds, in int value, float distance)
        {
            _values[Count] = value;
            _distances[Count] = distance;
            Count++;
            return true;
        }

        public void Reset() => Count = 0;
    }
}
