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
