using Axrone.Simd;

namespace Axrone.Simd.Tests;

public sealed class SoaViewTests
{
    private static (SoaSchema Schema, SoaColumn<float> Pos, SoaColumn<float> Weight) CreateSchema()
    {
        var builder = new SoaSchemaBuilder();
        SoaColumn<float> pos = builder.Add<float>("pos");
        SoaColumn<float> weight = builder.Add<float>("weight");
        return (builder.Build(), pos, weight);
    }

    [Fact]
    public void View_ReadsAndWritesThroughTable()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();

        view.Length.Should().Be(4);
        view.GetColumn<float>(pos)[1] = 6f;
        table.GetColumnSpan(pos)[1].Should().Be(6f);
        view.Schema.Should().BeSameAs(schema);
    }

    [Fact]
    public void View_RowAccess_ReadWrite()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();

        view.GetRow(2).Get(pos) = 11f;
        ref float weightCell = ref view.GetRow(2).Get(weight);
        weightCell = 12f;

        table.GetColumnSpan(pos)[2].Should().Be(11f);
        table.GetColumnSpan(weight)[2].Should().Be(12f);
    }

    [Fact]
    public void View_RowOutOfRangeThrows()
    {
        (SoaSchema schema, _, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();
        Action row = () => view.GetRow(4);
        row.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void View_EnumeratorWalksAllRows()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 3);
        table.GetColumnSpan(pos)[0] = 1f;
        table.GetColumnSpan(pos)[1] = 2f;
        table.GetColumnSpan(pos)[2] = 3f;

        var seen = new List<float>();
        foreach (SoaRowRef<NativeAligned64, ZeroOnAllocation, ExactGrowth> row in table.GetView())
            seen.Add(row.Get(pos));

        seen.Should().Equal(1f, 2f, 3f);
    }

    [Fact]
    public void View_GoesStaleAfterGrowth()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();
        table.EnsureCapacity(16);

        Action access = () => view.GetColumn<float>(pos);
        access.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void View_GoesStaleAfterSetLength()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();
        table.SetLength(2);

        Action access = () => view.GetColumn<float>(pos);
        access.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void View_GoesStaleAfterDispose()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();
        table.Dispose();

        Action access = () => view.GetColumn<float>(pos);
        access.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void DefaultView_ThrowsOnAccess_ButReportsZeroLength()
    {
        SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = default;
        view.Length.Should().Be(0);
        Action access = () => view.GetColumn<float>(0);
        access.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ReadOnlyView_RowAndColumnAccess()
    {
        (SoaSchema schema, SoaColumn<float> pos, _) = CreateSchema();
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 3);
        table.GetColumnSpan(pos)[1] = 4f;

        SoaReadOnlyView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetReadOnlyView();
        view.Length.Should().Be(3);
        view.GetColumnReadOnly<float>(pos)[1].Should().Be(4f);
        view.GetRow(1).Get(pos).Should().Be(4f);

        int count = 0;
        foreach (SoaReadOnlyRowRef<NativeAligned64, ZeroOnAllocation, ExactGrowth> row in view)
        {
            _ = row.Get(pos);
            count++;
        }
        count.Should().Be(3);
    }
}
