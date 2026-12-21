using Axrone.Numeric;

namespace Axrone.Numeric.Soa.Tests;

public sealed class SoaPoseBufferTests
{
    [Fact]
    public void PoseBuffer_ResetsAndLerps()
    {
        using var pose = new SoaPoseBuffer(3);
        using var other = new SoaPoseBuffer(3);
        using var blended = new SoaPoseBuffer(3);

        pose.Bone(1).SetTranslation(1f, 2f, 3f);
        pose.Bone(1).SetScale(2f, 2f, 2f);
        other.Bone(1).SetTranslation(5f, 6f, 7f);
        other.Bone(1).SetScale(4f, 4f, 4f);

        blended.LerpAll(pose, other, 0.5f);

        blended.Translations[1].Should().Be(new Vec3(3f, 4f, 5f));
        blended.Scales[1].Should().Be(new Vec3(3f, 3f, 3f));
        blended.Bone(1).Pose.Should().BeSameAs(blended);

        blended.ResetToRest();
        blended.Translations[1].Should().Be(new Vec3(0f, 0f, 0f));
        blended.Rotations[1].Should().Be(new Quat(0f, 0f, 0f, 1f));
        blended.Scales[1].Should().Be(new Vec3(1f, 1f, 1f));
    }

    [Fact]
    public void PoseBuffer_SlerpTakesShortestPath()
    {
        using var left = new SoaPoseBuffer(1);
        using var right = new SoaPoseBuffer(1);
        using var blended = new SoaPoseBuffer(1);

        right.Bone(0).SetRotation(0f, 0f, 0f, -1f);
        blended.LerpAll(left, right, 0.5f);

        blended.Rotations[0].W.Should().BeApproximately(1f, 1e-6f);
        blended.Rotations[0].X.Should().BeApproximately(0f, 1e-6f);
    }

    [Fact]
    public void PoseBuffer_BoneHandleCopiesAndValidates()
    {
        using var pose = new SoaPoseBuffer(2);
        pose.Bone(0).SetTranslation(1f, 1f, 1f);
        pose.Bone(1).CopyFrom(pose.Bone(0));
        pose.Translations[1].Should().Be(new Vec3(1f, 1f, 1f));

        Action bad = () => pose.Bone(2);
        bad.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void PoseBuffer_CopyFromCopiesLanes()
    {
        using var source = new SoaPoseBuffer(2);
        using var target = new SoaPoseBuffer(2);
        source.Bone(0).SetTranslation(4f, 5f, 6f);
        source.Bone(0).SetRotation(0f, 1f, 0f, 0f);

        target.CopyFrom(source);

        target.Translations[0].Should().Be(new Vec3(4f, 5f, 6f));
        target.Rotations[0].Y.Should().Be(1f);
    }

    [Fact]
    public void PoseBuffer_DisposedThrows()
    {
        var pose = new SoaPoseBuffer(1);
        pose.Dispose();
        Action access = () => _ = pose.Translations;
        access.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void PoseLanes_FromSoaAliasesStorage()
    {
        using var pose = new SoaPoseBuffer(2);
        PoseLanes lanes = PoseLanes.FromSoa(pose);
        lanes.BoneCount.Should().Be(2);
        lanes.Curves.Length.Should().Be(0);

        lanes.Translations[1] = new Vec3(7f, 8f, 9f);
        pose.Translations[1].Should().Be(new Vec3(7f, 8f, 9f));

        ReadOnlyPoseLanes readOnly = lanes.AsReadOnly();
        readOnly.Translations[1].Should().Be(new Vec3(7f, 8f, 9f));
        ReadOnlyPoseLanes.FromSoa(pose).Rotations[0].Should().Be(new Quat(0f, 0f, 0f, 1f));
    }

    [Fact]
    public void PoseLanes_RejectsUndersizedSpans()
    {
        Action invalid = () => _ = new PoseLanes(new float[3], new float[8], new float[6], default, boneCount: 2);
        invalid.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MatrixPalette_ComposesAndMultiplies()
    {
        using var pose = new SoaPoseBuffer(1);
        using var identityPose = new SoaPoseBuffer(1);
        using var palette = new SoaMatrixPalette(1);
        using var parent = new SoaMatrixPalette(1);

        pose.Bone(0).SetTranslation(1f, 2f, 3f);
        pose.Bone(0).SetScale(2f, 2f, 2f);
        palette.ComposeFrom(pose);

        Span<float> matrix = palette.Slice(0);
        matrix[0].Should().BeApproximately(2f, 1e-5f);
        matrix[5].Should().BeApproximately(2f, 1e-5f);
        matrix[10].Should().BeApproximately(2f, 1e-5f);
        matrix[3].Should().BeApproximately(1f, 1e-5f);
        matrix[7].Should().BeApproximately(2f, 1e-5f);
        matrix[11].Should().BeApproximately(3f, 1e-5f);

        parent.ComposeFrom(identityPose);
        palette.MultiplyParent(parent);
        palette.Slice(0)[3].Should().BeApproximately(1f, 1e-5f);
    }

    [Fact]
    public void ScratchPool_SlotsAreDistinctAndClearable()
    {
        SoaScratchPool pool = SoaScratchPool.Shared;
        pool.Vec3(0)[0] = 3f;
        pool.Quat(0)[3] = 1f;
        pool.Mat4(0)[0] = 1f;

        pool.Vec3(0)[0].Should().Be(3f);
        pool.Quat(0)[3].Should().Be(1f);
        pool.Mat4(0)[0].Should().Be(1f);

        pool.Clear();
        pool.Vec3(0)[0].Should().Be(0f);
    }

    [Fact]
    public void PoseLerpAll_DoesNotAllocate()
    {
        using var a = new SoaPoseBuffer(16);
        using var b = new SoaPoseBuffer(16);
        using var target = new SoaPoseBuffer(16);

        target.LerpAll(a, b, 0.5f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < 100; index++)
            target.LerpAll(a, b, 0.25f);
        long after = GC.GetAllocatedBytesForCurrentThread();

        (after - before).Should().Be(0);
    }
}
