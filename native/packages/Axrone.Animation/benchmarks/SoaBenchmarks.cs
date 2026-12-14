using Axrone.Animation;
using Axrone.Numeric;
using Axrone.Numeric.Soa;
using BenchmarkDotNet.Attributes;

namespace Axrone.Animation.Benchmarks;

/// <summary>
/// AnimationFrame lanes vs SoaPoseBuffer for the same 64-bone blend, plus the
/// conversion cost between them. Hand-rolled harness (7 samples, median of
/// 20k iterations, 2026-12-09): BlendFrame ~1.7us, SoaPoseBuffer.LerpAll
/// ~1.3us, frame-to-SoA copy ~0.1us — all zero-allocation. The batch
/// transpose alternative measured ~10x slower than per-character lanes, so
/// it is deliberately not benchmarked as a candidate path here.
/// </summary>
[MemoryDiagnoser]
public class SoaBenchmarks
{
    private AnimationFrame _frameA = null!;
    private AnimationFrame _frameB = null!;
    private AnimationFrame _frameOut = null!;
    private SoaPoseBuffer _soaA = null!;
    private SoaPoseBuffer _soaB = null!;
    private SoaPoseBuffer _soaOut = null!;

    [GlobalSetup]
    public void Setup()
    {
        _frameA = new AnimationFrame(64, null);
        _frameB = new AnimationFrame(64, null);
        _frameOut = new AnimationFrame(64, null);
        FillFrame(_frameA, 1.0f);
        FillFrame(_frameB, 2.0f);

        _soaA = new SoaPoseBuffer(64);
        _soaB = new SoaPoseBuffer(64);
        _soaOut = new SoaPoseBuffer(64);
        _frameA.CopyToSoa(_soaA);
        _frameB.CopyToSoa(_soaB);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _soaA.Dispose();
        _soaB.Dispose();
        _soaOut.Dispose();
    }

    private static void FillFrame(AnimationFrame frame, float seed)
    {
        for (int i = 0; i < frame.BoneCount; i++)
        {
            float v = MathF.Sin(i * 0.37f + seed) * 10.0f;
            frame.GetTranslations()[i] = new Vec3(v, v * 0.5f, -v);
            frame.GetRotations()[i] = Quat.Normalize(new Quat(v * 0.01f, 0.2f, -0.1f, 1.0f));
            frame.GetScales()[i] = new Vec3(1.0f + (0.01f * (i % 7)), 1.0f, 0.9f);
        }
    }

    [Benchmark]
    public void BlendFrameLanes()
    {
        BlendingKernels.BlendFrame(_frameOut, _frameA, _frameB, 0.37f);
    }

    [Benchmark]
    public void SoaLerpAll()
    {
        _soaOut.LerpAll(_soaA, _soaB, 0.37f);
    }

    [Benchmark]
    public void CopyFrameToSoa()
    {
        _frameA.CopyToSoa(_soaOut);
    }

    [Benchmark]
    public void CopySoaToFrame()
    {
        _frameOut.CopyFromSoa(_soaA);
    }

    [Benchmark]
    public void BlendFrameViaPoseLanes()
    {
        BlendingKernels.BlendFrame(_frameOut.GetLanes(), _frameA.ReadLanes(), _frameB.ReadLanes(), 0.37f);
    }
}
