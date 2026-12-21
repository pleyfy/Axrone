namespace Axrone.Tween.Tests;

using System.Runtime.Intrinsics;

/// <summary>
/// Guards the two pump changes: a store-level callback count that selects the delivery-free path,
/// and the bulk pull API that lets a caller read values without one closure per tween.
/// </summary>
public class TweenSampleTests
{
    private static void InitializeLane(TweenStore store, uint index, float to, Action? onStepComplete = null)
    {
        store.Initialize(
            index,
            Vector128.Create(0f, 0f, 0f, 0f),
            Vector128.Create(to, to, to, to),
            DurationNs.FromSeconds(1f),
            DurationNs.Zero,
            DurationNs.Zero,
            EasingKind.Linear,
            null,
            PlaybackMode.Once,
            1,
            1f,
            1,
            null,
            null,
            null,
            null,
            null,
            null,
            onStepComplete,
            null);
    }

    [Fact]
    public void CallbackSlotCount_CountsOnlySlotsWithCallbacks_AndReturnsToZero()
    {
        using var store = new TweenStore(8);

        store.CallbackSlotCount.Should().Be(0);

        store.TryAllocate(out uint plain).Should().BeTrue();
        InitializeLane(store, plain, 1f);
        store.CallbackSlotCount.Should().Be(0, "a callback-free schedule must keep the delivery-free path available");

        store.TryAllocate(out uint observed).Should().BeTrue();
        InitializeLane(store, observed, 2f, () => { });
        store.CallbackSlotCount.Should().Be(1);

        store.TryAllocate(out uint alsoObserved).Should().BeTrue();
        InitializeLane(store, alsoObserved, 3f, () => { });
        store.CallbackSlotCount.Should().Be(2);

        store.Free(observed);
        store.Free(alsoObserved);
        store.Free(plain);

        // A counter that leaks upward would keep the pump paying per-tween delivery forever.
        store.CallbackSlotCount.Should().Be(0);
    }

    [Fact]
    public void CallbackSlotCount_DoubleRetire_CannotGoNegative()
    {
        using var store = new TweenStore(4);

        store.TryAllocate(out uint index).Should().BeTrue();
        InitializeLane(store, index, 1f, () => { });
        store.CallbackSlotCount.Should().Be(1);

        // The second retire loses the claim. If the decrement were not part of the claim, this would
        // drive the count negative and the pump would stop delivering for someone else's tween.
        store.Free(index);
        store.Free(index);

        store.CallbackSlotCount.Should().Be(0);
    }

    [Fact]
    public void CallbackSlotCount_RecycledSlotReusedWithCallback_CountsOnce()
    {
        using var store = new TweenStore(4);

        store.TryAllocate(out uint first).Should().BeTrue();
        InitializeLane(store, first, 1f, () => { });
        store.Free(first);

        store.TryAllocate(out uint again).Should().BeTrue();
        again.Should().Be(first, "a retired slot returns to the free list");
        InitializeLane(store, again, 2f, () => { });

        store.CallbackSlotCount.Should().Be(1);
        store.Free(again);
        store.CallbackSlotCount.Should().Be(0);
    }

    [Fact]
    public void SampleCurrents_WritesLanesInTickOrder_AndTruncatesToTheBuffer()
    {
        using var store = new TweenStore(8);
        var lanes = new float[12];

        for (int i = 0; i < 3; i++)
        {
            store.TryAllocate(out uint index).Should().BeTrue();
            InitializeLane(store, index, (i + 1) * 2f);
        }

        store.Update(DurationNs.FromSeconds(0.5f), 1f).Should().Be(0);

        store.SampleCurrents(lanes).Should().Be(3);
        lanes[0].Should().BeApproximately(1.0f, 1e-6f);
        lanes[4].Should().BeApproximately(2.0f, 1e-6f);
        lanes[8].Should().BeApproximately(3.0f, 1e-6f);

        // One lane set short of a fourth tween: partial write, reported count, no throw.
        var twoAndAHalf = new float[10];
        store.SampleCurrents(twoAndAHalf).Should().Be(2);
    }

    [Fact]
    public void Pump_DeliveryFreePath_ProducesTheSameLanesAsTheCallbackPath()
    {
        const int Tweens = 64;
        var pulled = new float[Tweens * 4];
        var pushed = new float[Tweens * 4];
        var sink = new float[Tweens];
        DurationNs step = DurationNs.FromMilliseconds(16.666f);

        using var quiet = new TweenEngine(Tweens + 4);
        using var loud = new TweenEngine(Tweens + 4);

        for (int i = 0; i < Tweens; i++)
        {
            int slot = i;
            quiet.Play(new TweenBuilder().From(0f).To((float)(i + 1)).DurationSeconds(4f).Ease(EasingKind.EaseInOutCubic).Build());

            // Identical schedule, but every tween carries an OnUpdate closure, so this store must
            // take the delivering path and land on exactly the same numbers.
            loud.Play(new TweenBuilder()
                .From(0f)
                .To((float)(i + 1))
                .DurationSeconds(4f)
                .Ease(EasingKind.EaseInOutCubic)
                .OnUpdate((float v) => sink[slot] = v)
                .Build());
        }

        // 60 steps of 16.666 ms on a 4 s tween: every slot is still live at the sample, so dense
        // order cannot shift under the comparison.
        for (int frame = 0; frame < 60; frame++)
        {
            quiet.Update(step);
            loud.Update(step);
        }

        quiet.SampleCurrents(pulled).Should().Be(Tweens);
        loud.SampleCurrents(pushed).Should().Be(Tweens);

        for (int i = 0; i < Tweens; i++)
        {
            pulled[i * 4].Should().Be(pushed[i * 4], $"tween {i} must not move because delivery was skipped");
            sink[i].Should().Be(pushed[i * 4], "the pushed value must equal the store's own lane");
        }
    }

    [Fact]
    public void Pump_MixedCallbacks_DeliversToEveryRegisteredTween()
    {
        const int Tweens = 16;
        var delivered = new bool[Tweens];
        var values = new float[Tweens];
        var lanes = new float[Tweens * 4];

        using var engine = new TweenEngine(Tweens + 4);
        for (int i = 0; i < Tweens; i++)
        {
            int slot = i;
            TweenBuilder builder = new TweenBuilder().From(0f).To(8f).DurationSeconds(1f).Ease(EasingKind.Linear);
            if ((i % 2) == 0)
            {
                // Half the store carries a callback, so the whole store keeps the delivering path;
                // the callback-free slots must still be protected by their own null test.
                builder.OnUpdate((float v) =>
                {
                    delivered[slot] = true;
                    values[slot] = v;
                });
            }

            engine.Play(builder.Build());
        }

        for (int frame = 0; frame < 10; frame++)
        {
            engine.Update(DurationNs.FromMilliseconds(16.666f));
        }

        for (int i = 0; i < Tweens; i++)
        {
            if ((i % 2) == 0)
            {
                delivered[i].Should().BeTrue();
                values[i].Should().BePositive();
            }
        }

        engine.SampleCurrents(lanes).Should().Be(Tweens);
        for (int i = 0; i < Tweens; i++)
        {
            if ((i % 2) == 0)
            {
                values[i].Should().Be(lanes[(i * 4)], "the pushed value and the pulled lane must be the same number");
            }
        }
    }

    [Fact]
    public async Task LateAwait_StillSeesTheSettledOutcome_WhenNobodyEverAwaited()
    {
        // The settle path skips the awaiter dictionary probe when it is empty. A tween that
        // completed with zero awaiters must still be answerable afterwards, which is the
        // recent-settled ring's job, so the ring has to survive that shortening.
        var clock = new ManualTweenClock();
        using var engine = new TweenEngine(8, clock);
        TweenHandle handle = engine.Play(new TweenBuilder().From(0f).To(1f).DurationSeconds(1f).Ease(EasingKind.Linear).Build());

        engine.Update(DurationNs.FromSeconds(2f));
        engine.ActiveCount.Should().Be(0);

        (await engine.AwaitAsync(handle.Id).WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
    }

    [Fact]
    public async Task LateAwait_StillSeesCancellation_WhenNobodyEverAwaited()
    {
        var clock = new ManualTweenClock();
        using var engine = new TweenEngine(8, clock);
        TweenHandle handle = engine.Play(new TweenBuilder().From(0f).To(1f).DurationSeconds(10f).Ease(EasingKind.Linear).Build());

        engine.Cancel(handle.Id);

        (await engine.AwaitAsync(handle.Id).WaitAsync(TimeSpan.FromSeconds(5))).Should().BeFalse();
    }
}
