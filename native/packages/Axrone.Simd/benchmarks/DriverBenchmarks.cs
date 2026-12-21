using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;

namespace Axrone.Simd.Benchmarks;

/// <summary>
/// Tier and kernel benchmarks for the policy vector driver: scalar reference,
/// public facade (MaxWidth), and direct width-policy invocations, plus the
/// legacy 256-bit IntegrateVelocity loop shape as the Axpy reference.
/// </summary>
[MemoryDiagnoser]
public class DriverBenchmarks
{
    [Params(64, 1024, 16384)]
    public int Size { get; set; }

    private float[] _a = null!;
    private float[] _b = null!;
    private float[] _dst = null!;

    [GlobalSetup]
    public void Setup()
    {
        _a = new float[Size];
        _b = new float[Size];
        _dst = new float[Size];
        for (int i = 0; i < Size; i++)
        {
            _a[i] = i * 0.001f - 1f;
            _b[i] = 2f - (i * 0.0005f);
        }
    }

    [Benchmark(Baseline = true)]
    public float Add_ScalarLoop()
    {
        for (int i = 0; i < Size; i++)
            _dst[i] = _a[i] + _b[i];
        return _dst[0];
    }

    [Benchmark]
    public float Add_SimdFloat32()
    {
        SimdFloat32.VectorAdd(_a, _b, _dst);
        return _dst[0];
    }

    [Benchmark]
    public float Add_DriverMaxWidth()
    {
        SimdVectorDriver.Binary<MaxWidthPolicy, float, AddOp<float>>(_a, _b, _dst);
        return _dst[0];
    }

    [Benchmark]
    public float Add_DriverAvx2()
    {
        SimdVectorDriver.Binary<Avx2WidthPolicy, float, AddOp<float>>(_a, _b, _dst);
        return _dst[0];
    }

    [Benchmark]
    public float Add_DriverScalarPolicy()
    {
        SimdVectorDriver.Binary<ScalarWidthPolicy, float, AddOp<float>>(_a, _b, _dst);
        return _dst[0];
    }

    [Benchmark]
    public float Axpy_SimdFloat32()
    {
        SimdFloat32.Axpy(0.016f, _b, _a, _dst);
        return _dst[0];
    }

    [Benchmark]
    public float Axpy_Legacy256Loop()
    {
        // Replica of the pre-consolidation Batching IntegrateVelocity body.
        nuint length = (nuint)Size;
        nuint index = 0;
        ref float dstRef = ref MemoryMarshal.GetReference(_dst.AsSpan());
        ref float xRef = ref MemoryMarshal.GetReference(_b.AsSpan());
        ref float yRef = ref MemoryMarshal.GetReference(_a.AsSpan());
        if (Vector256.IsHardwareAccelerated && length >= (nuint)Vector256<float>.Count)
        {
            var step = (nuint)Vector256<float>.Count;
            var dt = Vector256.Create(0.016f);
            nuint limit = length - step + 1;
            for (; index < limit; index += step)
            {
                var y = Vector256.LoadUnsafe(ref yRef, index);
                var x = Vector256.LoadUnsafe(ref xRef, index);
                Vector256.Add(y, Vector256.Multiply(x, dt)).StoreUnsafe(ref dstRef, index);
            }
        }

        if (Vector128.IsHardwareAccelerated && length - index >= (nuint)Vector128<float>.Count)
        {
            var step = (nuint)Vector128<float>.Count;
            var dt = Vector128.Create(0.016f);
            nuint limit = length - step + 1;
            for (; index < limit; index += step)
            {
                var y = Vector128.LoadUnsafe(ref yRef, index);
                var x = Vector128.LoadUnsafe(ref xRef, index);
                Vector128.Add(y, Vector128.Multiply(x, dt)).StoreUnsafe(ref dstRef, index);
            }
        }

        for (; index < length; index++)
            Unsafe.Add(ref dstRef, index) += Unsafe.Add(ref xRef, index) * 0.016f;

        return _dst[0];
    }

    [Benchmark]
    public float Sum_SimdFloat32()
        => SimdFloat32.ComputeSum(_a);

    [Benchmark]
    public float Sum_ScalarLoop()
    {
        float sum = 0f;
        for (int i = 0; i < Size; i++)
            sum += _a[i];
        return sum;
    }

    [Benchmark]
    public float Lerp_SimdFloat32()
    {
        SimdFloat32.VectorLerp(_a, _b, 0.37f, _dst);
        return _dst[0];
    }
}

/// <summary>Byte driver benchmarks against runtime/library baselines.</summary>
[MemoryDiagnoser]
public class ByteBenchmarks
{
    private const int Size = 4096;

    private byte[] _data = null!;
    private byte[] _copy = null!;

    [GlobalSetup]
    public void Setup()
    {
        _data = new byte[Size];
        for (int i = 0; i < Size; i++)
            _data[i] = (byte)(1 + (i % 100));
        _data[4000] = 0xAB;
        _copy = _data.ToArray();
    }

    [Benchmark(Baseline = true)]
    public int IndexOf_Array()
        => Array.IndexOf(_data, (byte)0xAB);

    [Benchmark]
    public int IndexOf_SimdBytes()
        => SimdBytes.IndexOf(_data, 0xAB);

    [Benchmark]
    public long PopCount_SimdBytes()
        => SimdBytes.PopCount(_data);

    [Benchmark]
    public long PopCount_Scalar()
    {
        long total = 0;
        foreach (byte b in _data)
            total += BitOperations.PopCount((uint)b);
        return total;
    }

    [Benchmark]
    public bool Equals_SimdBytes()
        => SimdBytes.Equals(_data, _copy);

    [Benchmark]
    public bool Equals_SpanSequenceEqual()
        => _data.AsSpan().SequenceEqual(_copy);
}
