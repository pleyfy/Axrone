namespace Axrone.Geometry;

/// <summary>Builder state before any choice is made.</summary>
public readonly struct QuadUnconfigured;

/// <summary>Builder state after the root bounds are chosen.</summary>
public readonly struct QuadBoundsConfigured;

/// <summary>Builder state after the tuning is supplied.</summary>
public readonly struct QuadFullyConfigured;

/// <summary>
/// Compile-time typestate builder for <see cref="QuadTree{T}"/>.
/// The stage parameter only permits <c>Build</c> once root bounds (and
/// optionally tuning) are configured, so a boundless tree cannot be constructed.
/// </summary>
/// <typeparam name="T">Payload type carried alongside the point.</typeparam>
/// <typeparam name="TStage">Configuration stage marker.</typeparam>
public readonly struct QuadTreeBuilder<T, TStage>
    where T : unmanaged
{
    internal Aabb2D Bounds { get; }

    internal QuadTreeConfig Config { get; }

    internal QuadTreeBuilder(in Aabb2D bounds, in QuadTreeConfig config)
    {
        Bounds = bounds;
        Config = config;
    }

    /// <summary>Starts a builder with the default tuning.</summary>
    public static QuadTreeBuilder<T, QuadUnconfigured> Create()
    {
        return new(default, new QuadTreeConfig());
    }

    /// <summary>Chooses the root bounds, advancing to the bounds-configured stage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QuadTreeBuilder<T, QuadBoundsConfigured> WithBounds(in Aabb2D bounds) =>
        new(bounds, Config);

    /// <summary>Supplies the tuning, advancing to the fully-configured stage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QuadTreeBuilder<T, QuadFullyConfigured> WithConfig(in QuadTreeConfig config) =>
        new(Bounds, config);

    internal QuadTree<T> BuildCore()
    {
        return new QuadTree<T>(Bounds, Config);
    }
}

/// <summary>Build entry points enabled once the builder stage permits them.</summary>
public static class QuadTreeBuilderExtensions
{
    /// <summary>Builds the tree from a bounds-configured builder.</summary>
    public static QuadTree<T> Build<T>(
        this QuadTreeBuilder<T, QuadBoundsConfigured> builder)
        where T : unmanaged
    {
        return builder.BuildCore();
    }

    /// <summary>Builds the tree from a fully-configured builder.</summary>
    public static QuadTree<T> Build<T>(
        this QuadTreeBuilder<T, QuadFullyConfigured> builder)
        where T : unmanaged
    {
        return builder.BuildCore();
    }
}
