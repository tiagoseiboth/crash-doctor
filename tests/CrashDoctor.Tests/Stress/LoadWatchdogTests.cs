using CrashDoctor.Core.Models;
using CrashDoctor.Stress;
using Xunit;

namespace CrashDoctor.Tests.Stress;

public sealed class LoadWatchdogTests
{
    [Fact]
    public void EvaluateSample_HotspotExceedsLimit_TriggersImmediateTripWithReason()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        var sample = new TelemetrySample(
            DateTimeOffset.UtcNow, 75, 90, 80, 84, 104.5, 250, 99, 72, 12.01, 5.00, 3.31, 12.00, true, []);

        var trip = watchdog.Evaluate(sample);

        Assert.True(trip.ShouldAbort);
        Assert.Contains("Hotspot", trip.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateSample_Rail12VBelowSafetyFloor_TriggersImmediateTrip()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        var sample = new TelemetrySample(
            DateTimeOffset.UtcNow, 70, 90, 80, 70, 82, 240, 99, 68, 11.30, 4.99, 3.30, 11.30, true, []);

        var trip = watchdog.Evaluate(sample);

        Assert.True(trip.ShouldAbort);
        Assert.Contains("+12V", trip.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateSample_AllReadingsWithinSafeLimits_DoesNotTrip()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        var sample = new TelemetrySample(
            DateTimeOffset.UtcNow, 74, 85, 95, 71, 86, 200, 98, 70, 11.92, 5.00, 3.31, 11.90, true, []);

        var trip = watchdog.Evaluate(sample);

        Assert.False(trip.ShouldAbort);
        Assert.Null(trip.Reason);
    }

    [Fact]
    public async Task MonitorAsync_SimulatedThermalSpike_CancelsAbortTokenImmediately()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        using var abortCts = new CancellationTokenSource();
        int tick = 0;

        Task<TelemetrySample> Provider(CancellationToken _)
        {
            tick++;
            var cpuTemp = tick >= 2 ? 95.5 : 65.0;
            return Task.FromResult(new TelemetrySample(
                DateTimeOffset.UtcNow, cpuTemp, 110, 95, 65, 75, 150, 50, 60, 11.95, 5.0, 3.3, null, true, []));
        }

        var trip = await watchdog.MonitorAsync(Provider, abortCts, TimeSpan.FromMilliseconds(20), null);

        Assert.True(abortCts.IsCancellationRequested);
        Assert.NotNull(trip);
        Assert.True(trip!.ShouldAbort);
        Assert.Contains("CPU", trip.Reason, StringComparison.OrdinalIgnoreCase);
    }
}
