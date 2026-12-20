namespace Axrone.Geometry;

public readonly struct QuadUnconfigured;

public readonly struct QuadBoundsConfigured;

public readonly struct QuadFullyConfigured;

public readonly struct QuadTreeBuilder<TStage>
    where TStage : struct
{
    internal Aabb2D Bounds { get; }

    internal QuadTreeConfig Config { get; }

    internal QuadTreeBuilder(in Aabb2D bounds, in QuadTreeConfig config)
    {
        Bounds = bounds;
        Config = config;
    }

    public QuadTreeBuilder<QuadBoundsConfigured> WithBounds(in Aabb2D bounds) => new(in bounds, Config);

    public QuadTreeBuilder<QuadFullyConfigured> WithConfig(in QuadTreeConfig config) => new(Bounds, in config);
}

public static class QuadTreeBuilder
{
    public static QuadTreeBuilder<QuadUnconfigured> Create() => new(default, new QuadTreeConfig());
}

public static class QuadTreeBuilderExtensions
{
    public static QuadTree<TValue> Build<TValue>(this QuadTreeBuilder<QuadBoundsConfigured> builder)
        where TValue : unmanaged
    {
        Aabb2D bounds = builder.Bounds;
        QuadTreeConfig config = builder.Config;
        return new QuadTree<TValue>(in bounds, in config);
    }

    public static QuadTree<TValue> Build<TValue>(this QuadTreeBuilder<QuadFullyConfigured> builder)
        where TValue : unmanaged
    {
        Aabb2D bounds = builder.Bounds;
        QuadTreeConfig config = builder.Config;
        return new QuadTree<TValue>(in bounds, in config);
    }

    public static QuadTree<TValue, TPlacement, TSplit> Build<TValue, TPlacement, TSplit>(this QuadTreeBuilder<QuadBoundsConfigured> builder)
        where TValue : unmanaged
        where TPlacement : struct, IQuadPlacementPolicy
        where TSplit : struct, IQuadSubdivisionPolicy
    {
        Aabb2D bounds = builder.Bounds;
        QuadTreeConfig config = builder.Config;
        return new QuadTree<TValue, TPlacement, TSplit>(in bounds, in config);
    }

    public static QuadTree<TValue, TPlacement, TSplit> Build<TValue, TPlacement, TSplit>(this QuadTreeBuilder<QuadFullyConfigured> builder)
        where TValue : unmanaged
        where TPlacement : struct, IQuadPlacementPolicy
        where TSplit : struct, IQuadSubdivisionPolicy
    {
        Aabb2D bounds = builder.Bounds;
        QuadTreeConfig config = builder.Config;
        return new QuadTree<TValue, TPlacement, TSplit>(in bounds, in config);
    }
}
