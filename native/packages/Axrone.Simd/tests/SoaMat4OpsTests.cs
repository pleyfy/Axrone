using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

public sealed class SoaMat4OpsTests
{
    [Fact]
    public void MatrixInverse_RoundTripsIdentity()
    {
        Span<float> source = stackalloc float[16];
        Span<float> inverse = stackalloc float[16];
        Span<float> product = stackalloc float[16];

        SoaMat4Ops.Compose(source, 0, 4f, -2f, 7f, 0f, 0f, 0f, 1f, 1f, 1f, 1f);
        SoaMat4Ops.TryInvert(inverse, 0, source, 0).Should().BeTrue();
        SoaMat4Ops.Multiply(product, 0, source, 0, inverse, 0);

        for (int index = 0; index < 16; index++)
        {
            float expected = index % 5 == 0 ? 1f : 0f;
            product[index].Should().BeApproximately(expected, 1e-4f);
        }
    }
}
