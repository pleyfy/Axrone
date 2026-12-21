namespace Axrone.Animation.Tests;

/// <summary>
/// A blend fan-out above the stack budget used to allocate a fresh weight array on every call in
/// GetDuration and ComputeRootDelta, while only Evaluate reused a per-node buffer. These tests pin
/// both halves of the fix: steady state allocates nothing, and reusing the buffer never reads a lane
/// that the current call did not write.
/// </summary>
public class BlendTreeFanOutTests
{
    private const int FanOut = AnimationConstants.MaxStackScratchFrames + 1;

    private static Rig TwoBone() => new(new RigId("fanout"), [
        new BoneInfo { Name = "root", ParentIndex = -1 },
        new BoneInfo { Name = "child", ParentIndex = 0 },
    ]);

    private static Dictionary<CurveId, int> NoCurves() => new();

    private static AnimationClip SlideClip(float toX) => new(
        new ClipId($"slide-{toX:0.###}"), 1.0f,
        [new AnimationChannel(1, ChannelTarget.Translation, InterpolationMode.Linear, [0.0f, 1.0f], [0.0f, 0.0f, 0.0f, toX, 0.0f, 0.0f])]);

    private static ParameterStore Parameters()
    {
        var definitions = new Dictionary<string, ParameterType>
        {
            ["aimX"] = ParameterType.Float,
            ["aimY"] = ParameterType.Float,
        };
        for (int i = 0; i < FanOut; i++)
        {
            definitions[$"w{i}"] = ParameterType.Float;
        }

        return new ParameterStore(definitions);
    }

    private static Blend2DMotionNode Blend2D()
    {
        var entries = new (Vec2 Position, MotionNode Child)[FanOut];
        for (int i = 0; i < FanOut; i++)
        {
            // Spread over a grid so no query point coincides with a position: the exact-hit
            // short circuit would return before touching the weight lanes under test.
            entries[i] = (new Vec2((i % 9) / 8f, (i / 9) / 8f), (MotionNode)new ClipMotionNode(SlideClip(i)) { IsLooping = false });
        }

        return new Blend2DMotionNode("aimX", "aimY", entries);
    }

    private static DirectMotionNode Direct()
    {
        var entries = new (string Parameter, MotionNode Child)[FanOut];
        for (int i = 0; i < FanOut; i++)
        {
            entries[i] = ($"w{i}", (MotionNode)new ClipMotionNode(SlideClip(i)) { IsLooping = false });
        }

        return new DirectMotionNode(entries);
    }

    private static void SetBlend2DInput(ParameterStore parameters, float x, float y)
    {
        parameters.SetFloat("aimX", x);
        parameters.SetFloat("aimY", y);
    }

    private static void SetDirectInput(ParameterStore parameters, float scale)
    {
        for (int i = 0; i < FanOut; i++)
        {
            parameters.SetFloat($"w{i}", 0.01f + (scale * (i + 1)));
        }
    }

    /// <summary>
    /// A node whose weight buffer has been reused for a different input must produce exactly what a
    /// freshly built node produces for that same input - bit for bit. Anything else means a lane the
    /// current call never wrote is still feeding the blend.
    /// </summary>
    [Fact]
    public void Blend2D_FanOutBeyondStackBudget_KeepsReusedBufferClean()
    {
        FanOut.Should().Be(AnimationConstants.MaxStackScratchFrames + 1);
        Rig rig = TwoBone();
        var parameters = Parameters();

        var warm = Blend2D();
        var cold = Blend2D();

        SetBlend2DInput(parameters, 0.13f, 0.77f);
        var warmFrame = new AnimationFrame(2, NoCurves());
        var warmArena = new FrameArena(2, NoCurves(), capacity: 128);
        for (int i = 0; i < 32; i++)
        {
            warm.Evaluate(0.5f, warmFrame, warmArena, rig, parameters, 0);
        }

        SetBlend2DInput(parameters, 0.61f, 0.22f);
        warm.Evaluate(0.25f, warmFrame, warmArena, rig, parameters, 0);

        var coldFrame = new AnimationFrame(2, NoCurves());
        var coldArena = new FrameArena(2, NoCurves(), capacity: 128);
        cold.Evaluate(0.25f, coldFrame, coldArena, rig, parameters, 0);

        float warmX = warmFrame.ReadTranslations()[1].X;
        float coldX = coldFrame.ReadTranslations()[1].X;
        warmX.Should().Be(coldX);
        float.IsFinite(warmX).Should().BeTrue();
        warmX.Should().BeInRange(0f, FanOut);
    }

    [Fact]
    public void Direct_FanOutBeyondStackBudget_KeepsReusedBufferClean()
    {
        Rig rig = TwoBone();
        var parameters = Parameters();

        var warm = Direct();
        var cold = Direct();

        SetDirectInput(parameters, 0.004f);
        var warmFrame = new AnimationFrame(2, NoCurves());
        var warmArena = new FrameArena(2, NoCurves(), capacity: 128);
        for (int i = 0; i < 32; i++)
        {
            warm.Evaluate(0.5f, warmFrame, warmArena, rig, parameters, 0);
        }

        SetDirectInput(parameters, 0.031f);
        warm.Evaluate(0.75f, warmFrame, warmArena, rig, parameters, 0);

        var coldFrame = new AnimationFrame(2, NoCurves());
        var coldArena = new FrameArena(2, NoCurves(), capacity: 128);
        cold.Evaluate(0.75f, coldFrame, coldArena, rig, parameters, 0);

        warmFrame.ReadTranslations()[1].X.Should().Be(coldFrame.ReadTranslations()[1].X);
    }

    [Fact]
    public void Blend2D_FanOutBeyondStackBudget_IsAllocationFreeInSteadyState()
    {
        Rig rig = TwoBone();
        var parameters = Parameters();
        SetBlend2DInput(parameters, 0.47f, 0.31f);

        var node = Blend2D();
        var frame = new AnimationFrame(2, NoCurves());
        var arena = new FrameArena(2, NoCurves(), capacity: 128);

        // Every method that used to rent a float[childCount] per call.
        for (int i = 0; i < 16; i++)
        {
            node.Evaluate(0.5f, frame, arena, rig, parameters, 0);
            node.GetDuration(parameters);
            node.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out _, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            node.Evaluate(0.5f, frame, arena, rig, parameters, 0);
            node.GetDuration(parameters);
            node.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out _, out _);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        (after - before).Should().Be(0);
    }

    [Fact]
    public void Direct_FanOutBeyondStackBudget_IsAllocationFreeInSteadyState()
    {
        Rig rig = TwoBone();
        var parameters = Parameters();
        SetDirectInput(parameters, 0.011f);

        var node = Direct();
        var frame = new AnimationFrame(2, NoCurves());
        var arena = new FrameArena(2, NoCurves(), capacity: 128);

        for (int i = 0; i < 16; i++)
        {
            node.Evaluate(0.5f, frame, arena, rig, parameters, 0);
            node.GetDuration(parameters);
            node.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out _, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            node.Evaluate(0.5f, frame, arena, rig, parameters, 0);
            node.GetDuration(parameters);
            node.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out _, out _);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        (after - before).Should().Be(0);
    }

    [Fact]
    public void Blend2D_FanOut_DurationAndRootDelta_AgreeWithFreshNode()
    {
        Rig rig = TwoBone();
        var parameters = Parameters();
        SetBlend2DInput(parameters, 0.44f, 0.19f);

        var warm = Blend2D();
        var cold = Blend2D();
        var frame = new AnimationFrame(2, NoCurves());
        var arena = new FrameArena(2, NoCurves(), capacity: 128);
        for (int i = 0; i < 24; i++)
        {
            warm.Evaluate(0.5f, frame, arena, rig, parameters, 0);
            warm.GetDuration(parameters);
        }

        warm.GetDuration(parameters).Should().Be(cold.GetDuration(parameters));

        warm.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out Vec3 warmDelta, out Quat warmRot);
        cold.ComputeRootDelta(0.0f, 0.5f, rig, parameters, out Vec3 coldDelta, out Quat coldRot);
        warmDelta.X.Should().Be(coldDelta.X);
        warmDelta.Y.Should().Be(coldDelta.Y);
        warmRot.W.Should().Be(coldRot.W);
    }
}
