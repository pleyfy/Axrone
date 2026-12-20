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
