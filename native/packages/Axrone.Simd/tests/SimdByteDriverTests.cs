using System.Numerics;
using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Characterization tests for the byte driver against scalar reference loops.
/// The generated pattern uses step 37 modulo 251 (coprime), so values are
/// distinct for lengths up to 251 and first/last occurrence indices are exact.
/// </summary>
public sealed class SimdByteDriverTests
{
    private static byte[] ByteData(int length, int seed)
    {
        var data = new byte[length];
        for (int i = 0; i < length; i++)
            data[i] = (byte)(((i * 37) + (seed * 101)) % 251);
        return data;
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(15, 1)]
    [InlineData(16, 2)]
    [InlineData(17, 0)]
    [InlineData(63, 1)]
    [InlineData(64, 2)]
    [InlineData(65, 0)]
    [InlineData(100, 1)]
    [InlineData(131, 2)]
    [InlineData(131, 3)]
    public void IndexOf_MatchesScalarSearch(int length, int positionKind)
    {
        byte[] data = ByteData(length, 5);
        int expectedIndex;
        byte target;
        if (length == 0 || positionKind == 3)
        {
            expectedIndex = -1;
            target = 255;
        }
        else
        {
            expectedIndex = positionKind == 0 ? 0 : positionKind == 1 ? length / 2 : length - 1;
            target = data[expectedIndex];
        }

        SimdByteDriver.IndexOfByte<MaxWidthPolicy>(data, target).Should().Be(expectedIndex);
        SimdByteDriver.LastIndexOfByte<MaxWidthPolicy>(data, target).Should().Be(expectedIndex);
        SimdBytes.IndexOf(data, target).Should().Be(expectedIndex);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(100)]
    [InlineData(131)]
    public void CountByte_MatchesScalarCount(int length)
    {
        var data = new byte[length];
        int expected = 0;
        for (int i = 0; i < length; i++)
        {
            data[i] = (byte)(i % 7);
            if (data[i] == 3)
                expected++;
        }

        SimdByteDriver.CountByte<MaxWidthPolicy>(data, 3).Should().Be(expected);
        SimdByteDriver.CountByte<MaxWidthPolicy>(data, 200).Should().Be(0);
        SimdBytes.Count(data, 3).Should().Be(expected);
    }

    [Fact]
    public void EqualsBytes_MatchesSpanEquality()
    {
        byte[] a = ByteData(131, 9);
        byte[] same = a.ToArray();
        byte[] different = a.ToArray();
        different[^1] ^= 0xFF;

        SimdBytes.Equals(a, same).Should().BeTrue();
        SimdBytes.Equals(a, different).Should().BeFalse();
        SimdBytes.Equals(a, a.AsSpan(0, 64)).Should().BeFalse();
        SimdBytes.Equals(ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty).Should().BeTrue();
        SimdBytes.Equals(a, a).Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(131)]
    [InlineData(1000)]
    public void XorAndPopCount_MatchScalarReference(int length)
    {
        byte[] data = ByteData(length, 13);

        byte expectedXor = 0;
        long expectedPop = 0;
        foreach (byte b in data)
        {
            expectedXor ^= b;
            expectedPop += BitOperations.PopCount((uint)b);
        }

        SimdBytes.XorChecksum(data).Should().Be(expectedXor);
        SimdBytes.PopCount(data).Should().Be(expectedPop);
    }

    [Fact]
    public void PopCount_LongInput_ChunkWideningStaysExact()
    {
        byte[] data = ByteData(4097, 17);
        long expected = 0;
        foreach (byte b in data)
            expected += BitOperations.PopCount((uint)b);

        // 4097 bytes = 256 vector chunks: exercises the 15-chunk widening cadence.
        SimdBytes.PopCount(data).Should().Be(expected);
        SimdByteDriver.PopCountBytes<ScalarWidthPolicy>(data).Should().Be(expected);
    }

    [Fact]
    public void ScalarWidthPolicy_MatchesScalarReference()
    {
        byte[] data = ByteData(100, 19);
        byte target = data[42];

        SimdByteDriver.IndexOfByte<ScalarWidthPolicy>(data, target).Should().Be(42);
        SimdByteDriver.CountByte<ScalarWidthPolicy>(data, target).Should().Be(1);
        SimdByteDriver.LastIndexOfByte<ScalarWidthPolicy>(data, 255).Should().Be(-1);
    }
}
