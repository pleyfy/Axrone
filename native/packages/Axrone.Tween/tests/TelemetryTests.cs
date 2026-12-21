namespace Axrone.Tween.Tests;

using System.Diagnostics.Metrics;

public class TelemetryTests
{
    private static TweenSpec Quick() =>
        new TweenBuilder().From(0f).To(1f).DurationSeconds(1f).Build();

    [Fact]
    public void Meter_CountsSchedules()
    {
        long submitted = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == "Axrone.Tween.TelemetryTest")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, state) =>
        {
            if (instrument.Name == "tween.submitted")
            {
                Interlocked.Add(ref submitted, measurement);
            }
        });
        listener.Start();

        using var engine = new TweenEngine(16, null, "Axrone.Tween.TelemetryTest");
        engine.Play(Quick());
        engine.Play(Quick());

        SpinWait.SpinUntil(() => Interlocked.Read(ref submitted) == 2, TimeSpan.FromSeconds(15)).Should().BeTrue();
    }
}
