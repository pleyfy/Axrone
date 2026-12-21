using Axrone.Simd;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axrone.Simd.Tests;

public sealed class SoaTableTests
{
    private static (SoaSchema Schema, SoaColumn<float> Pos, SoaColumn<float> Weight) CreateSchema()
    {
        var builder = new SoaSchemaBuilder();
        SoaColumn<float> pos = builder.Add<float>("pos");
        SoaColumn<float> weight = builder.Add<float>("weight");
        return (builder.Build(), pos, weight);
    }

    private static SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> CreateTable(SoaSchema schema, int capacity)
        => new(schema, capacity);

    [Fact]
    public void Ctor_SetsLengthEqualToCapacity_AndZeroFills()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 8);

        table.Length.Should().Be(8);
        table.Capacity.Should().Be(8);
        table.GetColumnSpan(pos).ToArray().Should().Equal(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
    }

    [Fact]
    public void Columns_AreIndependentStorage()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);

        table.GetColumnSpan(pos)[2] = 7f;
        table.GetColumnSpan(weight)[2].Should().Be(0f);
        table.GetColumnSpan(pos)[2].Should().Be(7f);
    }

    [Fact]
    public void GetColumnSpan_WrongTypeThrows()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);
        Action access = () => table.GetColumnSpan<int>(0);
        access.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void GetColumnSpan_IndexOutOfRangeThrows()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);
        Action access = () => table.GetColumnSpan<float>(9);
        access.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SetLength_SpansFollowVisibleRows()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 8);
        table.GetColumnSpan(pos)[3] = 3f;

        table.SetLength(4);
        table.Length.Should().Be(4);
        table.GetColumnSpan(pos).Length.Should().Be(4);

        table.SetLength(8);
        table.GetColumnSpan(pos)[3].Should().Be(3f);
        table.GetColumnSpan(pos)[7].Should().Be(0f);
    }

    [Fact]
    public void SetLength_BeyondCapacityThrows()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);
        Action set = () => table.SetLength(5);
        set.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EnsureCapacity_PreservesData_AndZeroesNewRows()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);
        table.GetColumnSpan(pos).Fill(2f);
        table.GetColumnSpan(weight)[0] = 1f;

        table.EnsureCapacity(10);

        table.Capacity.Should().Be(10);
        table.Length.Should().Be(4);
        table.GetColumnSpan(pos).ToArray().Should().Equal(2f, 2f, 2f, 2f);
        table.SetLength(10);
        table.GetColumnSpan(pos)[9].Should().Be(0f);
        table.GetColumnSpan(weight)[0].Should().Be(1f);
    }

    [Fact]
    public void EnsureCapacity_NoZeroing_KeepsDataAndLength()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, NoZeroing, DoubleGrowth>(schema, 4);
        table.GetColumnSpan(pos)[1] = 5f;

        table.EnsureCapacity(16);

        table.Capacity.Should().BeGreaterThanOrEqualTo(16);
        table.Length.Should().Be(4);
        table.GetColumnSpan(pos)[1].Should().Be(5f);
    }

    [Fact]
    public void DisposedTable_ThrowsOnAccess_AndDoubleDisposeIsSafe()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 4);
        table.Dispose();
        Action access = () => table.GetColumnSpan<float>(0);
        access.Should().Throw<ObjectDisposedException>();
        table.Dispose();
    }

    [Fact]
    public void ZeroCapacityTable_Works()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 0);
        table.Length.Should().Be(0);
        table.GetColumnSpan(pos).Length.Should().Be(0);
        table.EnsureCapacity(3);
        table.SetLength(3);
        table.GetColumnSpan(pos).Length.Should().Be(3);
    }

    [Fact]
    public void EmptySchemaTable_Works()
    {
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(SoaSchema.Empty, 4);
        table.Length.Should().Be(4);
        Action access = () => table.GetColumnSpan<float>(0);
        access.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public unsafe void Aligned64_SlabAndColumnsAre64Aligned()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight) = CreateSchema();
        using SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table = CreateTable(schema, 8);

        Span<float> posSpan = table.GetColumnSpan(pos);
        Span<float> weightSpan = table.GetColumnSpan(weight);
        nint posPtr = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(posSpan));
        nint weightPtr = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(weightSpan));
        (posPtr % 64).Should().Be(0);
        (weightPtr % 64).Should().Be(0);
        (weightPtr - posPtr).Should().Be(64);
    }

    [Fact]
    public unsafe void Aligned16_ColumnsAre16Aligned()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight) = CreateSchema();
        using var table = new SoaTable<NativeAligned16, ZeroOnAllocation, ExactGrowth>(schema, 2);

        Span<float> posSpan = table.GetColumnSpan(pos);
        Span<float> weightSpan = table.GetColumnSpan(weight);
        nint posPtr = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(posSpan));
        nint weightPtr = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(weightSpan));
        (posPtr % 16).Should().Be(0);
        (weightPtr % 16).Should().Be(0);
    }

    [Fact]
    public void UnalignedPolicy_TableWorks()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<Unaligned, ZeroOnAllocation, ExactGrowth>(schema, 4);
        table.GetColumnSpan(pos)[0] = 1.5f;
        table.GetColumnSpan(pos)[0].Should().Be(1.5f);
    }

    [Fact]
    public void FromBuffer_RoundTrips_AndCannotGrow()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        byte[] buffer = new byte[4096];
        SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table =
            SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>.FromBuffer(buffer, schema, 4);
        table.GetColumnSpan(pos)[1] = 9f;
        BitConverter.GetBytes(9f).Should().Equal(buffer.AsSpan(4, 4).ToArray());

        Action grow = () => table.EnsureCapacity(100);
        grow.Should().Throw<InvalidOperationException>();
        table.Dispose();

        // Buffer is caller-owned: still writable after table disposal.
        buffer[0] = 0xFF;
        buffer[0].Should().Be(0xFF);
    }

    [Fact]
    public void FromBuffer_TooSmallBufferThrows()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        Action create = () => SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>.FromBuffer(new byte[8], schema, 64);
        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Facade_SingleColumnTable()
    {
        using var table = new SoaTable<float>(4);
        table.Length.Should().Be(4);
        table.GetColumnSpan()[2] = 3f;
        table.GetColumnSpan()[2].Should().Be(3f);
        table.GetColumnReadOnly()[2].Should().Be(3f);
    }
}
