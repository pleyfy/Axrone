namespace Axrone.Geometry;

public interface IQuadPlacementPolicy
{
    static abstract bool CanRootChildrenOverlap(in Aabb2D worldBounds, in Aabb2D query);

    static abstract uint ComputeChildMask(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        in Aabb2D query);

    static abstract void GetChildBounds(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        int childOffset,
        out float minX,
        out float minY,
        out float maxX,
        out float maxY);

    static abstract int SelectChild(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item);

    static abstract bool FitsInNode(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item);
}

public readonly struct TightPlacementPolicy : IQuadPlacementPolicy
{
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool CanRootChildrenOverlap(in Aabb2D worldBounds, in Aabb2D query) =>
        worldBounds.Overlaps(in query);

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static uint ComputeChildMask(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        in Aabb2D query)
    {
        uint xMask = (query.Min.X < parentCx ? 0b0101u : 0u) | (query.Max.X >= parentCx ? 0b1010u : 0u);
        uint yMask = (query.Min.Y < parentCy ? 0b0011u : 0u) | (query.Max.Y >= parentCy ? 0b1100u : 0u);
        return xMask & yMask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void GetChildBounds(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        int childOffset,
        out float minX,
        out float minY,
        out float maxX,
        out float maxY)
    {
        bool east = (childOffset & 1) != 0;
        bool north = (childOffset & 2) != 0;
        minX = east ? parentCx : parentCx - parentHx;
        maxX = east ? parentCx + parentHx : parentCx;
        minY = north ? parentCy : parentCy - parentHy;
        maxY = north ? parentCy + parentHy : parentCy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int SelectChild(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item)
    {
        bool west = item.Max.X < nodeCx;
        bool east = item.Min.X >= nodeCx;
        bool south = item.Max.Y < nodeCy;
        bool north = item.Min.Y >= nodeCy;

        if ((west | east) && (south | north))
        {
            return (east ? 1 : 0) | (north ? 2 : 0);
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool FitsInNode(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item) =>
        item.Min.X >= nodeCx - nodeHx && item.Max.X <= nodeCx + nodeHx &&
        item.Min.Y >= nodeCy - nodeHy && item.Max.Y <= nodeCy + nodeHy;
}

public readonly struct LoosePlacementPolicy : IQuadPlacementPolicy
{
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool CanRootChildrenOverlap(in Aabb2D worldBounds, in Aabb2D query) => true;

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static uint ComputeChildMask(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        in Aabb2D query)
    {
        float chx = parentHx * 0.5f;
        float chy = parentHy * 0.5f;
        float lhx = chx * 2f;
        float lhy = chy * 2f;

        float wCx = parentCx - chx;
        float eCx = parentCx + chx;
        float sCy = parentCy - chy;
        float nCy = parentCy + chy;

        bool wHit = query.Min.X <= wCx + lhx && query.Max.X >= wCx - lhx;
        bool eHit = query.Min.X <= eCx + lhx && query.Max.X >= eCx - lhx;
        bool sHit = query.Min.Y <= sCy + lhy && query.Max.Y >= sCy - lhy;
        bool nHit = query.Min.Y <= nCy + lhy && query.Max.Y >= nCy - lhy;

        uint xMask = (wHit ? 0b0101u : 0u) | (eHit ? 0b1010u : 0u);
        uint yMask = (sHit ? 0b0011u : 0u) | (nHit ? 0b1100u : 0u);
        return xMask & yMask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static void GetChildBounds(
        float parentCx,
        float parentCy,
        float parentHx,
        float parentHy,
        int childOffset,
        out float minX,
        out float minY,
        out float maxX,
        out float maxY)
    {
        float chx = parentHx * 0.5f;
        float chy = parentHy * 0.5f;
        float lhx = chx * 2f;
        float lhy = chy * 2f;
        float ccx = (childOffset & 1) != 0 ? parentCx + chx : parentCx - chx;
        float ccy = (childOffset & 2) != 0 ? parentCy + chy : parentCy - chy;
        minX = ccx - lhx;
        maxX = ccx + lhx;
        minY = ccy - lhy;
        maxY = ccy + lhy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static int SelectChild(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item)
    {
        float chx = nodeHx * 0.5f;
        float chy = nodeHy * 0.5f;
        int east = item.Center.X >= nodeCx ? 1 : 0;
        int north = item.Center.Y >= nodeCy ? 2 : 0;

        float ccx = east != 0 ? nodeCx + chx : nodeCx - chx;
        float ccy = north != 0 ? nodeCy + chy : nodeCy - chy;
        float lhx = chx * 2f;
        float lhy = chy * 2f;

        if (item.Min.X >= ccx - lhx && item.Max.X <= ccx + lhx &&
            item.Min.Y >= ccy - lhy && item.Max.Y <= ccy + lhy)
        {
            return east | north;
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static bool FitsInNode(
        float nodeCx,
        float nodeCy,
        float nodeHx,
        float nodeHy,
        in Aabb2D item)
    {
        float lhx = nodeHx * 2f;
        float lhy = nodeHy * 2f;
        return item.Min.X >= nodeCx - lhx && item.Max.X <= nodeCx + lhx &&
               item.Min.Y >= nodeCy - lhy && item.Max.Y <= nodeCy + lhy;
    }
}

public interface IQuadSubdivisionPolicy
{
    static abstract int MaxLeafItems { get; }

    static abstract int MaxDepth { get; }

    static abstract bool MergeOnRemove { get; }

    static abstract int MergeThreshold { get; }
}

public readonly struct BalancedSplitPolicy : IQuadSubdivisionPolicy
{
    public static int MaxLeafItems => 8;

    public static int MaxDepth => 12;

    public static bool MergeOnRemove => true;

    public static int MergeThreshold => 4;
}

public readonly struct FineSplitPolicy : IQuadSubdivisionPolicy
{
    public static int MaxLeafItems => 4;

    public static int MaxDepth => 16;

    public static bool MergeOnRemove => true;

    public static int MergeThreshold => 2;
}

public readonly struct StaticSplitPolicy : IQuadSubdivisionPolicy
{
    public static int MaxLeafItems => 16;

    public static int MaxDepth => 10;

    public static bool MergeOnRemove => false;

    public static int MergeThreshold => 0;
}
