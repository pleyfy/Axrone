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
