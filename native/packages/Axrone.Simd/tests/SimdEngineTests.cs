using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axrone.Simd;
using FluentAssertions;
using Xunit;

namespace Axrone.Simd.Tests;

/// <summary>
/// Characterization tests for the arena/engine slice: bump allocation,
/// epoch-stamped handles, LIFO scope rewinding, checkpoint rollback and
/// aligned-buffer lifetime rules.
/// </summary>
public sealed class SimdEngineTests
{
    private static unsafe nint PtrOf<T>(Span<T> span) where T : unmanaged
        => (nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(span));

    [Fact]
    public void Allocate_Is64AlignedAndSized()
    {
        using var engine = new SimdEngine();
        Span<float> span = engine.Allocate<float>(100);
        span.Length.Should().Be(100);
        (PtrOf(span) % 64).Should().Be(0);
        engine.UsedBytes.Should().BeGreaterThan(0);
    }

    [Fact]
    public void AllocateZeroed_ZeroesReusedMemory()
    {
        using var engine = new SimdEngine();
        engine.Allocate<float>(32).Fill(9f);
        engine.Reset();

        Span<float> reused = engine.AllocateZeroed<float>(32);
        reused.ToArray().Should().Equal(new float[32]);
    }

    [Fact]
    public void ZeroedPolicy_GuaranteesZeroedAllocations()
    {
        using var engine = SimdEngine.CreateZeroedAvx256();
        SimdEngine<MaxWidthPolicy, DefaultMemoryPolicy, StrictMathPolicy>.GuaranteesZeroedAllocations.Should().BeFalse();
        SimdEngine<Avx2WidthPolicy, ZeroedAlignedMemoryPolicy, StrictMathPolicy>.GuaranteesZeroedAllocations.Should().BeTrue();

        engine.Allocate<float>(16).Fill(7f);
        engine.Reset();
        engine.Allocate<float>(16).ToArray().Should().Equal(new float[16]);
    }

    [Fact]
    public void TryAllocate_BadCountsReturnFalse()
    {
        using var engine = new SimdEngine();
        engine.TryAllocate<float>(-1, out Span<float> negative).Should().BeFalse();
        negative.Length.Should().Be(0);
        engine.TryAllocate<float>(0, out Span<float> empty).Should().BeTrue();
        empty.Length.Should().Be(0);
        Action allocate = () => engine.Allocate<float>(-1);
        allocate.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Handles_InvalidatedByReset()
    {
        using var engine = new SimdEngine();
        SimdVectorHandle<float> handle = engine.AllocateHandle<float>(16);
        engine.TryResolve(handle, out Span<float> resolved).Should().BeTrue();
        resolved.Length.Should().Be(16);

        engine.Reset();

        engine.TryResolve(handle, out _).Should().BeFalse();
        Action resolve = () => engine.Resolve(handle);
        resolve.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Scope_RewindsCursorAndInvalidatesHandles()
    {
        using var engine = new SimdEngine();
        nint scopedPtr;
        SimdVectorHandle<float> scopedHandle;
        var scope = engine.BeginScope();
        {
            Span<float> inner = engine.Allocate<float>(24);
            scopedPtr = PtrOf(inner);
            scopedHandle = engine.AllocateHandle<float>(8);
            engine.TryResolve(scopedHandle, out _).Should().BeTrue();
        }

        scope.Dispose();

        engine.TryResolve(scopedHandle, out _).Should().BeFalse();
        Span<float> after = engine.Allocate<float>(24);
        PtrOf(after).Should().Be(scopedPtr);
    }

    [Fact]
    public void Scope_NestedLifoOrderEnforced()
    {
        using var engine = new SimdEngine();
        var outer = engine.BeginScope();
        var inner = engine.BeginScope();
        bool threw = false;
        try
        {
            outer.Dispose();
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        threw.Should().BeTrue();
        inner.Dispose();
        outer.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Checkpoint_RollbackRewindsCursor()
    {
        using var engine = new SimdEngine();
        engine.Allocate<float>(16);
        SimdCheckpoint checkpoint = engine.CaptureCheckpoint();
        nint rolledPtr = PtrOf(engine.Allocate<float>(32));

        engine.Rollback(checkpoint);

        PtrOf(engine.Allocate<float>(32)).Should().Be(rolledPtr);
        Action badRollback = () => engine.Rollback(default);
        badRollback.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Checkpoint_ForeignEngineRejected()
    {
        using var engine = new SimdEngine();
        using var other = new SimdEngine();
        SimdCheckpoint foreign = other.CaptureCheckpoint();
        Action rollback = () => engine.Rollback(foreign);
        rollback.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void LargeAllocation_GrowsAcrossSlabs()
    {
        using var engine = new SimdEngine();
        Span<float> big = engine.Allocate<float>(300_000);
        big.Length.Should().Be(300_000);
        big[0] = 1f;
        big[^1] = 2f;
        big[0].Should().Be(1f);
        big[^1].Should().Be(2f);
        engine.UsedBytes.Should().BeGreaterThanOrEqualTo(300_000 * 4);
        engine.TotalAllocatedBytes.Should().BeGreaterThanOrEqualTo(engine.UsedBytes);
    }

    [Fact]
    public void TrimExcess_ReleasesTrailingSlabs()
    {
        using var engine = new SimdEngine();
        engine.Allocate<float>(100_000);
        long before = engine.TotalAllocatedBytes;
        engine.Reset();
        engine.TrimExcess();
        engine.TotalAllocatedBytes.Should().BeLessThan(before);
        engine.UsedBytes.Should().Be(0);
    }

    [Fact]
    public void Dispose_BlocksAllocationAndIsIdempotent()
    {
        var engine = new SimdEngine();
        engine.Dispose();
        engine.IsDisposed.Should().BeTrue();
        Action allocate = () => engine.Allocate<float>(4);
        allocate.Should().Throw<ObjectDisposedException>();
        Action again = () => engine.Dispose();
        again.Should().NotThrow();
    }

    [Fact]
    public unsafe void AlignedBuffer_Lifecycle()
    {
        var buffer = new SimdAlignedBuffer<float>(100, zeroMemory: true);
        buffer.ElementCount.Should().Be(100);
        buffer.ByteLength.Should().Be(400);
        ((nuint)buffer.Address % 64).Should().Be(0);
        buffer.Span[42] = 3.5f;
        buffer.Span[42].Should().Be(3.5f);
        buffer.AsBytes().Length.Should().Be(400);

        buffer.Dispose();
        buffer.IsDisposed.Should().BeTrue();
        buffer.ElementCount.Should().Be(0);
        Action span = () => _ = buffer.Span;
        span.Should().Throw<ObjectDisposedException>();
        buffer.Dispose();

        using var empty = new SimdAlignedBuffer<float>(0);
        empty.Span.Length.Should().Be(0);
        ((nuint)empty.Address).Should().Be(0);

        Action negative = () => _ = new SimdAlignedBuffer<float>(-1);
        negative.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EngineNumericSmoke_MatchesDirectDrivers()
    {
        using var engine = new SimdEngine();
        float[] a = [1f, 2f, 3f, 4f];
        float[] b = [5f, 6f, 7f, 8f];
        float[] result = new float[4];

        engine.Sum(a).Should().Be(10f);
        engine.Dot(a, b).Should().Be(70f);
        engine.Add(a, b, result);
        result.Should().Equal(6f, 8f, 10f, 12f);
        engine.IndexOfByte("hello"u8, (byte)'l').Should().Be(2);
        engine.PopCountBytes([0xFF, 0x0F]).Should().Be(12);
    }

    [Fact]
    public void AllocateView_ExposesAlignedSpan()
    {
        using var engine = new SimdEngine();
        SimdVectorSpan<double> view = engine.AllocateView<double>(10);
        view.ElementCount.Should().Be(10);
        view.IsAligned64.Should().BeTrue();
        view.Fill(1.5);
        view.Span[9].Should().Be(1.5);
    }
}
