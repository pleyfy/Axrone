using Axrone.Simd;

namespace Axrone.Simd.Tests;

public sealed class SoaSchemaTests
{
    private static (SoaSchema Schema, SoaColumn<float> Pos, SoaColumn<float> Weight, SoaColumn<int> Flags) CreateSchema()
    {
        var builder = new SoaSchemaBuilder();
        SoaColumn<float> pos = builder.Add<float>("pos");
        SoaColumn<float> weight = builder.Add<float>("weight");
        SoaColumn<int> flags = builder.Add<int>("flags");
        return (builder.Build(), pos, weight, flags);
    }

    [Fact]
    public void Builder_AssignsSequentialIndicesAndNames()
    {
        (SoaSchema schema, SoaColumn<float> pos, SoaColumn<float> weight, SoaColumn<int> flags) = CreateSchema();

        schema.Count.Should().Be(3);
        pos.Index.Should().Be(0);
        weight.Index.Should().Be(1);
        flags.Index.Should().Be(2);
        pos.Name.Should().Be("pos");
        schema.IndexOf("weight").Should().Be(1);
        schema.IndexOf("missing").Should().Be(-1);
    }

    [Fact]
    public void Builder_DuplicateNameThrows()
    {
        var builder = new SoaSchemaBuilder();
        builder.Add<float>("pos");
        Action add = () => builder.Add<float>("pos");
        add.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Schema_GetColumn_VerifiesElementType()
    {
        (SoaSchema schema, _, _, _) = CreateSchema();
        schema.GetColumn<float>(0).Name.Should().Be("pos");
        Action wrong = () => schema.GetColumn<int>(0);
        wrong.Should().Throw<InvalidOperationException>();
        Action missing = () => schema.GetColumn<float>("nope");
        missing.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Schema_RejectsForeignColumnHandle()
    {
        (SoaSchema schema, _, _, _) = CreateSchema();
        var other = new SoaSchemaBuilder();
        SoaColumn<float> foreign = other.Add<float>("pos");
        using var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(schema, 4);
        Action access = () => table.GetColumnSpan(foreign);
        access.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Schema_DescriptorsCarrySizesAndAlignments()
    {
        (SoaSchema schema, _, _, _) = CreateSchema();
        schema[0].ElementType.Should().Be<float>();
        schema[0].ElementSize.Should().Be(4);
        schema[2].ElementType.Should().Be<int>();
    }

    [Fact]
    public void EmptySchema_HasNoColumns()
    {
        SoaSchema.Empty.Count.Should().Be(0);
        SoaSchema.Empty.IndexOf("anything").Should().Be(-1);
    }
}
