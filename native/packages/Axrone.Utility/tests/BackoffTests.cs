namespace Axrone.Utility.Tests.Backoff;

using System.Diagnostics;
using Axrone.Utility.Backoff;
using Axrone.Utility.Backoff.SpinPolicies;

public class SpinPolicyTests
{
    [Fact]
    public void ProgressiveSpinBackoff_InitializeAdvanceReset()
    {
        ProgressiveSpinBackoff.Initialize(out int state);
        state.Should().Be(0);

        for (int i = 0; i < 25; i++)
        {
            ProgressiveSpinBackoff.Advance(ref state);
        }
        state.Should().Be(25);

        ProgressiveSpinBackoff.Reset(ref state);
        state.Should().Be(0);
    }

    [Fact]
    public void AdaptiveSpinBackoff_InitializeAdvanceReset()
    {
        AdaptiveSpinBackoff.Initialize(out int state);
        state.Should().Be(0);

        for (int i = 0; i < 35; i++)
        {
            AdaptiveSpinBackoff.Advance(ref state);
        }
        state.Should().Be(35);

        AdaptiveSpinBackoff.Reset(ref state);
        state.Should().Be(0);
    }

    [Fact]
    public void AggressiveSpinBackoff_InitializeAdvanceReset()
    {
        AggressiveSpinBackoff.Initialize(out int state);
        state.Should().Be(0);

        AggressiveSpinBackoff.Advance(ref state);
        state.Should().Be(1);

        AggressiveSpinBackoff.Reset(ref state);
        state.Should().Be(0);
    }

    [Fact]
    public void YieldingBackoff_InitializeAdvanceReset()
    {
        YieldingBackoff.Initialize(out int state);
        state.Should().Be(0);

        YieldingBackoff.Advance(ref state);
        state.Should().Be(1);

        YieldingBackoff.Reset(ref state);
        state.Should().Be(0);
    }

    [Fact]
    public void AllSpinPolicies_ImplementISpinBackoff()
    {
        void ValidatePolicy<T>() where T : struct, ISpinBackoff
        {
            T.Initialize(out int state);
            state.Should().Be(0);
            T.Advance(ref state);
            state.Should().Be(1);
            T.Reset(ref state);
            state.Should().Be(0);
        }

        ValidatePolicy<ProgressiveSpinBackoff>();
        ValidatePolicy<AdaptiveSpinBackoff>();
        ValidatePolicy<AggressiveSpinBackoff>();
        ValidatePolicy<YieldingBackoff>();
    }
}

public class FastPcgRngTests
{
    [Fact]
    public void Next_IsDeterministic()
    {
        ulong state1 = 42;
        ulong state2 = 42;

        for (int i = 0; i < 100; i++)
        {
            FastPcgRng.Next(ref state1).Should().Be(FastPcgRng.Next(ref state2));
        }
    }

    [Fact]
    public void Next_ProducesDistinctValues()
    {
        ulong state = 12345;
        var seen = new HashSet<ulong>();
        for (int i = 0; i < 1000; i++)
        {
            seen.Add(FastPcgRng.Next(ref state));
        }
        seen.Count.Should().Be(1000);
    }

    [Fact]
    public void NextDouble_ReturnsValuesInRange()
    {
        ulong state = 99;
        for (int i = 0; i < 1000; i++)
        {
            double value = FastPcgRng.NextDouble(ref state);
            value.Should().BeInRange(0.0, 1.0);
        }
    }
}

public class MicroPauseTests
{
    [Fact]
    public void Execute_DoesNotThrow()
    {
        Action act = () => MicroPause.Execute(4);
        act.Should().NotThrow();
    }

    [Fact]
    public void Execute_ZeroCount_DoesNotThrow()
    {
        Action act = () => MicroPause.Execute(0);
        act.Should().NotThrow();
    }
}

public class ProgressiveValueSpinnerTests
{
    [Fact]
    public void SpinOnce_IncrementsIteration()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        spinner.Iteration.Should().Be(0);

        spinner.SpinOnce();
        spinner.Iteration.Should().Be(1);

        for (int i = 0; i < 10; i++) spinner.SpinOnce();
        spinner.Iteration.Should().Be(11);
    }

    [Fact]
    public void Reset_ResetsIteration()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        for (int i = 0; i < 5; i++) spinner.SpinOnce();
        spinner.Iteration.Should().Be(5);

        spinner.Reset();
        spinner.Iteration.Should().Be(0);
    }

    [Fact]
    public void SpinUntil_TruePredicate_ReturnsTrue()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        bool result = spinner.SpinUntil(() => true, TimeSpan.FromMilliseconds(100));
        result.Should().BeTrue();
    }

    [Fact]
    public void SpinUntil_Timeout_ReturnsFalse()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        bool result = spinner.SpinUntil(() => false, TimeSpan.FromMilliseconds(10));
        result.Should().BeFalse();
    }

    [Fact]
    public void SpinUntil_WithCancellation_RespectsToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var spinner = new ProgressiveValueSpinner(4, 8);
        bool result = spinner.SpinUntil(() => false, TimeSpan.FromSeconds(5), cts.Token);
        result.Should().BeFalse();
    }

    [Fact]
    public void TrySpinOnce_BeforeDeadline_ReturnsTrue()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        spinner.TrySpinOnce(deadline).Should().BeTrue();
    }

    [Fact]
    public void TrySpinOnce_AfterDeadline_ReturnsFalse()
    {
        var spinner = new ProgressiveValueSpinner(4, 8);
        long deadline = Stopwatch.GetTimestamp() - 1;
        spinner.TrySpinOnce(deadline).Should().BeFalse();
    }
}
