using Axrone.Simd;

namespace Axrone.Simd.Tests;

public sealed class KernelAndPolicyTests
{
    private static (SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> Table, SoaColumn<float> A, SoaColumn<float> B)
        CreatePair(int rows)
    {
        var builder = new SoaSchemaBuilder();
        SoaColumn<float> a = builder.Add<float>("a");
        SoaColumn<float> b = builder.Add<float>("b");
        var table = new SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth>(builder.Build(), rows);
        return (table, a, b);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(64)]
    public void FloatKernels_HandleAllLengths(int rows)
    {
        (SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table, SoaColumn<float> a, SoaColumn<float> b) = CreatePair(rows);
        using (table)
        {
            table.FillFloat(a, 2f);
            table.FillFloat(b, 3f);
            table.AddFloat(a, b);
            table.ScaleFloat(a, 0.5f);

            for (int i = 0; i < rows; i++)
                table.FloatColumn(a)[i].Should().Be(2.5f, $"row {i}");
            table.FloatColumnReadOnly(b).Length.Should().Be(rows);
        }
    }

    [Fact]
    public void CopyFloat_CopiesColumnContents()
    {
        (SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table, SoaColumn<float> a, SoaColumn<float> b) = CreatePair(5);
        using (table)
        {
            table.FloatColumn(a).Fill(8f);
            table.CopyFloat(b, a);
            table.FloatColumnReadOnly(b).ToArray().Should().Equal(8f, 8f, 8f, 8f, 8f);
        }
    }

    [Fact]
    public void Kernels_WorkThroughViewsToo()
    {
        (SoaTable<NativeAligned64, ZeroOnAllocation, ExactGrowth> table, SoaColumn<float> a, _) = CreatePair(4);
        using (table)
        {
            SoaView<NativeAligned64, ZeroOnAllocation, ExactGrowth> view = table.GetView();
            view.FillFloat(a, 1f);
            view.ScaleFloat(a, 4f);
            table.GetColumnSpan(a).ToArray().Should().Equal(4f, 4f, 4f, 4f);
        }
    }

    [Fact]
    public void GrowthPolicies_ProduceExpectedCapacities()
    {
        new ExactGrowth().Grow(4, 10).Should().Be(10);
        new DoubleGrowth().Grow(4, 10).Should().Be(10);
        new DoubleGrowth().Grow(4, 6).Should().Be(8);
        new DoubleGrowth().Grow(0, 3).Should().Be(3);
        new GeometricGrowth().Grow(4, 3).Should().Be(7);
        new GeometricGrowth().Grow(0, 2).Should().Be(2);
    }

    [Fact]
    public void AlignmentPolicies_ReportPowersOfTwo()
    {
        default(NativeAligned64).Alignment.Should().Be(64);
        default(NativeAligned32).Alignment.Should().Be(32);
        default(NativeAligned16).Alignment.Should().Be(16);
        default(Unaligned).Alignment.Should().Be(1);
    }

    [Fact]
    public void AlignmentProbe_MatchesPrimitiveAlignments()
    {
        AlignmentProbe<float>.Alignment.Should().Be(4);
        AlignmentProbe<double>.Alignment.Should().Be(8);
        AlignmentProbe<byte>.Alignment.Should().Be(1);
        AlignmentProbe<int>.Alignment.Should().Be(4);
        AlignmentProbe<long>.Alignment.Should().Be(8);
    }

    [Fact]
    public void Substrate_RejectsNonPowerOfTwoAlignment()
    {
        Action validate = () => SoaSlabSubstrate.ValidateAlignment(24);
        validate.Should().Throw<ArgumentOutOfRangeException>();
        SoaSlabSubstrate.ValidateAlignment(64).Should().Be(64);
    }

    [Fact]
    public void GenericCopyKernel_CopiesUnmanagedColumns()
    {
        int[] source = [1, 2, 3];
        int[] destination = new int[3];
        SimdColumnKernels.Copy(source, destination);
        destination.Should().Equal(1, 2, 3);
    }
}
