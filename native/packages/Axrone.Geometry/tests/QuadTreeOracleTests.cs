namespace Axrone.Geometry.Tests;

using Axrone.Geometry;
using Axrone.Numeric;

using FluentAssertions;
using Xunit;

public class QuadTreeOracleTests
{
    private const uint Seed = 0x9E3779B9U;
    private static readonly Aabb2D s_root = new(0f, 0f, 1000f, 1000f);

    [Theory]
    [InlineData(256)]
    [InlineData(1024)]
    public void TightPlacement_QueriesMatchBruteForce(int count)
    {
        uint state = Seed;
        QuadTree<int, TightPlacementPolicy, FineSplitPolicy> tree = new(in s_root);

        using (tree)
        {
            List<(int Id, Aabb2D Box)> items = [];
            for (int i = 0; i < count; i++)
            {
                Aabb2D box = RandomBox(ref state);
                items.Add((i, box));
                tree.Insert(in box, i).IsValid.Should().BeTrue();
            }

            tree.Count.Should().Be(count);

            for (int q = 0; q < 24; q++)
            {
                Aabb2D region = RandomRegion(ref state);
                VerifyOverlapQuery(tree, items, in region);
                VerifyContainsQuery(tree, items, in region);
                VerifyCircleQuery(tree, items, ref state);
                VerifyNearestQuery(tree, items, ref state);
                VerifyPointQuery(tree, items, ref state);
                VerifyRaycastFirst(tree, items, ref state);
            }
        }
    }

    [Fact]
    public void LoosePlacement_QueriesMatchBruteForce()
    {
        uint state = Seed ^ 0x5A5A5A5AU;
        QuadTree<int, LoosePlacementPolicy, BalancedSplitPolicy> tree = new(in s_root);

        using (tree)
        {
            List<(int Id, Aabb2D Box)> items = [];
            for (int i = 0; i < 512; i++)
            {
                Aabb2D box = RandomBox(ref state);
                items.Add((i, box));
                tree.Insert(in box, i).IsValid.Should().BeTrue();
            }

            for (int q = 0; q < 16; q++)
            {
                Aabb2D region = RandomRegion(ref state);
                VerifyOverlapQuery(tree, items, in region);
                VerifyContainsQuery(tree, items, in region);
                VerifyNearestQuery(tree, items, ref state);
            }
        }
    }

    [Fact]
    public void MixedMutations_MatchBruteForce()
    {
        uint state = Seed ^ 0xC0FFEEU;
        QuadTree<int, TightPlacementPolicy, FineSplitPolicy> tree = new(
            in s_root,
            new QuadTreeConfig { InitialNodeCapacity = 16, InitialElementCapacity = 32 });

        using (tree)
        {
            List<(int Id, Aabb2D Box)> items = [];
            Dictionary<int, QuadHandle> handles = [];
            int nextId = 0;

            for (int i = 0; i < 64; i++)
            {
                Aabb2D box = RandomBox(ref state);
                int id = nextId++;
                handles[id] = tree.Insert(in box, id);
                items.Add((id, box));
            }

            for (int op = 0; op < 160; op++)
            {
                int kind = (int)(NextUInt(ref state) % 4u);
                if (kind == 0)
                {
                    Aabb2D box = RandomBox(ref state);
                    int id = nextId++;
                    handles[id] = tree.Insert(in box, id);
                    items.Add((id, box));
                }
                else if (kind == 1 && items.Count > 0)
                {
                    int pick = (int)(NextUInt(ref state) % (uint)items.Count);
                    (int id, Aabb2D _) = items[pick];
                    Aabb2D moved = (NextUInt(ref state) % 10u) == 0u
                        ? new Aabb2D(-4f, -4f, 2f, 2f)
                        : RandomBox(ref state);
                    bool expected = s_root.Contains(in moved);
                    tree.Update(handles[id], in moved).Should().Be(expected);
                    if (expected)
                    {
                        items[pick] = (id, moved);
                        tree.TryGetBounds(handles[id], out Aabb2D stored).Should().BeTrue();
                        stored.Should().Be(moved);
                    }
                }
                else if (kind == 2 && items.Count > 0)
                {
                    int pick = (int)(NextUInt(ref state) % (uint)items.Count);
                    int id = items[pick].Id;
                    tree.Remove(handles[id]).Should().BeTrue();
                    tree.IsAlive(handles[id]).Should().BeFalse();
                    tree.Remove(handles[id]).Should().BeFalse();
                    items.RemoveAt(pick);
                }
                else
                {
                    Aabb2D region = RandomRegion(ref state);
                    VerifyOverlapQuery(tree, items, in region);
                    VerifyNearestQuery(tree, items, ref state);
                }

                tree.Count.Should().Be(items.Count);
            }
        }
    }

    [Fact]
    public void HandleRecycle_OldHandlesStayDead()
    {
        uint state = Seed ^ 0x777U;
        using QuadTree<int, TightPlacementPolicy, FineSplitPolicy> tree = new(in s_root);
        List<QuadHandle> retired = [];
        QuadHandle previous = QuadHandle.Invalid;

        for (int i = 0; i < 64; i++)
        {
            Aabb2D box = RandomBox(ref state);
            QuadHandle handle = tree.Insert(in box, i);
            tree.Remove(handle).Should().BeTrue();
            retired.Add(handle);

            if (previous.IsValid)
            {
                previous.Index.Should().Be(handle.Index);
                previous.Generation.Should().NotBe(handle.Generation);
            }

            previous = handle;
        }

        foreach (QuadHandle handle in retired)
        {
            tree.IsAlive(handle).Should().BeFalse();
            tree.Remove(handle).Should().BeFalse();
            tree.TryGetValue(handle, out _).Should().BeFalse();
        }

        QuadHandle live = tree.Insert(Box(1f, 1f, 2f, 2f), 999);
        tree.IsAlive(live).Should().BeTrue();
        tree.Count.Should().Be(1);
        retired.Should().OnlyContain(h => h != live);
    }

    [Fact]
    public void StaticSplit_NeverMerges_StillCorrect()
    {
        uint state = Seed ^ 0x1234U;
        QuadTree<int, TightPlacementPolicy, StaticSplitPolicy> tree = new(
            in s_root,
            new QuadTreeConfig { InitialNodeCapacity = 4, InitialElementCapacity = 8 });

        using (tree)
        {
            QuadHandle[] handles = new QuadHandle[40];
            for (int i = 0; i < handles.Length; i++)
            {
                Aabb2D box = new(
                    NextRange(ref state, 100f, 120f),
                    NextRange(ref state, 100f, 120f),
                    NextRange(ref state, 120f, 140f),
                    NextRange(ref state, 120f, 140f));
                handles[i] = tree.Insert(in box, i);
            }

            int nodesAfterInsert = tree.NodeHighWater;
            nodesAfterInsert.Should().BeGreaterThan(4);

            for (int i = 0; i < handles.Length; i++)
            {
                tree.Remove(handles[i]).Should().BeTrue();
            }

            tree.Count.Should().Be(0);
            tree.NodeHighWater.Should().Be(nodesAfterInsert);
            tree.FreeNodeBlockHead.Should().Be(-1);

            QuadHandle again = tree.Insert(new Aabb2D(1f, 1f, 3f, 3f), 1);
            tree.IsAlive(again).Should().BeTrue();
            tree.Count.Should().Be(1);
        }
    }

    private static void VerifyOverlapQuery<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        in Aabb2D region)
        where TTree : IQuadIndex<int>
    {
        List<int> expected = [];
        foreach ((int id, Aabb2D box) in items)
        {
            if (box.Overlaps(in region))
            {
                expected.Add(id);
            }
        }

        int[] scratch = new int[items.Count + 128];
        SpanBufferVisitor<int> visitor = new(scratch);
        int matched = tree.QueryOverlaps(in region, ref visitor);
        matched.Should().Be(expected.Count);
        scratch[..visitor.Count].OrderBy(v => v).Should().Equal(expected.OrderBy(v => v));
        tree.CountOverlaps(in region).Should().Be(expected.Count);
    }

    private static void VerifyContainsQuery<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        in Aabb2D region)
        where TTree : IQuadIndex<int>
    {
        List<int> expected = [];
        foreach ((int id, Aabb2D box) in items)
        {
            if (region.Contains(in box))
            {
                expected.Add(id);
            }
        }

        int[] scratch = new int[items.Count + 128];
        SpanBufferVisitor<int> visitor = new(scratch);
        int matched = tree.QueryContains(in region, ref visitor);
        matched.Should().Be(expected.Count);
        scratch[..visitor.Count].OrderBy(v => v).Should().Equal(expected.OrderBy(v => v));
    }

    private static void VerifyCircleQuery<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        ref uint state)
        where TTree : IQuadIndex<int>
    {
        float cx = NextRange(ref state, 0f, 1000f);
        float cy = NextRange(ref state, 0f, 1000f);
        float radius = NextRange(ref state, 5f, 140f);
        float radiusSq = radius * radius;

        List<int> expected = [];
        foreach ((int id, Aabb2D box) in items)
        {
            if (PointToBoundsDistanceSquared(cx, cy, in box) <= radiusSq)
            {
                expected.Add(id);
            }
        }

        int[] scratch = new int[items.Count + 128];
        SpanBufferVisitor<int> visitor = new(scratch);
        int matched = tree.QueryCircle(cx, cy, radius, ref visitor);
        matched.Should().Be(expected.Count);
        scratch[..visitor.Count].OrderBy(v => v).Should().Equal(expected.OrderBy(v => v));
    }

    private static void VerifyNearestQuery<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        ref uint state)
        where TTree : IQuadIndex<int>
    {
        float px = NextRange(ref state, 0f, 1000f);
        float py = NextRange(ref state, 0f, 1000f);

        float best = float.PositiveInfinity;
        foreach ((int _, Aabb2D box) in items)
        {
            float d = PointToBoundsDistanceSquared(px, py, in box);
            if (d < best)
            {
                best = d;
            }
        }

        NearestQueryResult<int> result = tree.FindNearest(new Vec2(px, py));
        if (items.Count == 0)
        {
            result.IsFound.Should().BeFalse();
            return;
        }

        result.IsFound.Should().BeTrue();
        result.DistanceSquared.Should().BeApproximately(best, 1e-2f);
    }

    private static void VerifyPointQuery<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        ref uint state)
        where TTree : IQuadIndex<int>
    {
        float x = NextRange(ref state, 0f, 1000f);
        float y = NextRange(ref state, 0f, 1000f);

        List<int> expected = [];
        foreach ((int id, Aabb2D box) in items)
        {
            if (x >= box.Min.X && x <= box.Max.X && y >= box.Min.Y && y <= box.Max.Y)
            {
                expected.Add(id);
            }
        }

        int[] scratch = new int[items.Count + 128];
        SpanBufferVisitor<int> visitor = new(scratch);
        int matched = tree.QueryPoint(x, y, ref visitor);
        matched.Should().Be(expected.Count);
        scratch[..visitor.Count].OrderBy(v => v).Should().Equal(expected.OrderBy(v => v));
    }

    private static void VerifyRaycastFirst<TTree>(
        TTree tree,
        List<(int Id, Aabb2D Box)> items,
        ref uint state)
        where TTree : IQuadIndex<int>
    {
        Vec2 origin = new(NextRange(ref state, 0f, 1000f), NextRange(ref state, 0f, 1000f));
        float angle = NextUnit(ref state) * (MathF.PI * 2f);
        Vec2 direction = new(MathF.Cos(angle), MathF.Sin(angle));
        Ray2D ray = new(origin, direction);
        const float maxDistance = 150f;

        float best = float.PositiveInfinity;
        foreach ((int _, Aabb2D box) in items)
        {
            if (TryRayBox(in ray, maxDistance, in box, out float t) && t < best)
            {
                best = t;
            }
        }

        bool found = tree.TryRaycastFirst(in ray, maxDistance, out QuadHandle handle, out Aabb2D bounds, out int value, out float tHit);
        if (float.IsPositiveInfinity(best))
        {
            found.Should().BeFalse();
            return;
        }

        found.Should().BeTrue();
        tHit.Should().BeApproximately(best, 1e-2f);
        tree.IsAlive(handle).Should().BeTrue();
        tree.TryGetValue(handle, out int stored).Should().BeTrue();
        stored.Should().Be(value);
        bounds.Min.X.Should().BeLessThanOrEqualTo(bounds.Max.X);
    }

    private static bool TryRayBox(in Ray2D ray, float maxDistance, in Aabb2D box, out float tHit)
    {
        Vec2 origin = ray.Origin;
        Vec2 inv = ray.InvDirection;
        float tMin = 0f;
        float tMax = maxDistance;

        float x1 = (box.Min.X - origin.X) * inv.X;
        float x2 = (box.Max.X - origin.X) * inv.X;
        if (x1 > x2)
        {
            (x1, x2) = (x2, x1);
        }

        if (x1 > tMin)
        {
            tMin = x1;
        }

        if (x2 < tMax)
        {
            tMax = x2;
        }

        if (tMin > tMax)
        {
            tHit = 0f;
            return false;
        }

        float y1 = (box.Min.Y - origin.Y) * inv.Y;
        float y2 = (box.Max.Y - origin.Y) * inv.Y;
        if (y1 > y2)
        {
            (y1, y2) = (y2, y1);
        }

        if (y1 > tMin)
        {
            tMin = y1;
        }

        if (y2 < tMax)
        {
            tMax = y2;
        }

        if (tMin > tMax)
        {
            tHit = 0f;
            return false;
        }

        tHit = tMin;
        return true;
    }

    private static float PointToBoundsDistanceSquared(float px, float py, in Aabb2D box)
    {
        float dx = px < box.Min.X ? box.Min.X - px : (px > box.Max.X ? px - box.Max.X : 0f);
        float dy = py < box.Min.Y ? box.Min.Y - py : (py > box.Max.Y ? py - box.Max.Y : 0f);
        return (dx * dx) + (dy * dy);
    }

    private static Aabb2D RandomBox(ref uint state)
    {
        float minX = NextRange(ref state, 0f, 990f);
        float minY = NextRange(ref state, 0f, 990f);
        float sizeX = NextRange(ref state, 0f, 9f);
        float sizeY = NextRange(ref state, 0f, 9f);
        return new Aabb2D(minX, minY, minX + sizeX, minY + sizeY);
    }

    private static Aabb2D RandomRegion(ref uint state)
    {
        float cx = NextRange(ref state, 0f, 1000f);
        float cy = NextRange(ref state, 0f, 1000f);
        float half = NextRange(ref state, 5f, 90f);
        return new Aabb2D(cx - half, cy - half, cx + half, cy + half);
    }

    private static Aabb2D Box(float x, float y, float width, float height) =>
        new(x, y, x + width, y + height);

    private static float NextUnit(ref uint state) => (NextUInt(ref state) >> 8) * (1f / 16777216f);

    private static float NextRange(ref uint state, float min, float max) => min + (NextUnit(ref state) * (max - min));

    private static uint NextUInt(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state;
    }
}
