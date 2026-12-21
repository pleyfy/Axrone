using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Order;

namespace Axrone.Numeric.Benchmarks;

[ShortRunJob]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[MemoryDiagnoser]
public class NumericBenchmarks
{
    private Mat4 _a = Mat4.CreateRotationY(0.3f) * Mat4.CreateTranslation(1f, 2f, 3f);
    private Mat4 _b = Mat4.CreateRotationX(-0.7f) * Mat4.CreateScale(2f, 3f, 4f);
    private Vec3 _v = new(1f, 2f, 3f);
    private Quat _q1 = Quat.CreateFromAxisAngle(new Vec3(0f, 1f, 0f), 0.5f);
    private readonly Quat _rotated = Quat.CreateFromAxisAngle(new Vec3(1f, 0f, 0f), 2.9f);
    private Quat _q2 => new(-_rotated.X, -_rotated.Y, -_rotated.Z, -_rotated.W);
    private PerlinNoise _noise = new(42, 4, 1f, 0.5f, 2f, 1f);
    private readonly Rgba32[] _colors = new Rgba32[256];
    private readonly Rgba128Float[] _linear = new Rgba128Float[256];

    public NumericBenchmarks()
    {
        for (int i = 0; i < _colors.Length; i++)
        {
            _colors[i] = new Rgba32((byte)i, (byte)(255 - i), (byte)(i / 2), 255);
        }
    }

    [Benchmark]
    public Mat4 Mat4_Multiply() => _a * _b;

    [Benchmark]
    public bool Mat4_Invert() => _a.Invert(out _);

    [Benchmark]
    public Mat4 Mat4_Lerp() => Mat4.Lerp(_a, _b, 0.37f);

    [Benchmark]
    public Vec3 Vec3_Normalize() => Vec3.Normalize(_v);

    [Benchmark]
    public float Vec3_Dot() => Vec3.Dot(_v, _v);

    [Benchmark]
    public Quat Quat_Slerp_Shortest() => Quat.Slerp<ShortestPathPolicy>(_q1, _q2, 0.42f);

    [Benchmark]
    public Quat Quat_Slerp_Direct() => Quat.Slerp<DirectPathPolicy>(_q1, _q2, 0.42f);

    [Benchmark]
    public float Perlin_Fbm3D() => _noise.Fbm3D(12.5f, -7.25f, 3.75f);

    [Benchmark]
    public void Color_SrgbBatchToLinear() =>
        SrgbToLinearTransformer.TransformBatch(_colors, _linear);
}
