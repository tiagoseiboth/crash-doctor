using CrashDoctor.Core.Models;

namespace CrashDoctor.Stress;

public sealed record WatchdogTripResult(bool ShouldAbort, string? Reason);

public sealed class LoadWatchdog(WatchdogThresholds? thresholds = null)
{
    private readonly WatchdogThresholds _thresholds = thresholds ?? WatchdogThresholds.Default;

    public WatchdogTripResult Evaluate(TelemetrySample sample)
    {
        if (sample.CpuTempC is double cpu && cpu >= _thresholds.MaxCpuTempC)
            return new WatchdogTripResult(true, $"Temperatura da CPU atingiu {cpu:F1}°C (limite >= {_thresholds.MaxCpuTempC:F0}°C).");

        if (sample.GpuEdgeTempC is double gpuEdge && gpuEdge >= _thresholds.MaxGpuEdgeTempC)
            return new WatchdogTripResult(true, $"Temperatura GPU Edge atingiu {gpuEdge:F1}°C (limite >= {_thresholds.MaxGpuEdgeTempC:F0}°C).");

        if (sample.GpuHotspotTempC is double hotspot && hotspot >= _thresholds.MaxGpuHotspotTempC)
            return new WatchdogTripResult(true, $"Temperatura GPU Hotspot atingiu {hotspot:F1}°C (limite >= {_thresholds.MaxGpuHotspotTempC:F0}°C).");

        if (sample.VrmTempC is double vrm && vrm >= _thresholds.MaxVrmTempC)
            return new WatchdogTripResult(true, $"Temperatura de VRM atingiu {vrm:F1}°C (limite >= {_thresholds.MaxVrmTempC:F0}°C).");

        if (sample.Rail12V is double r12 && r12 < _thresholds.MinRail12V)
            return new WatchdogTripResult(true, $"Trilha +12V caiu para {r12:F3}V (piso seguro < {_thresholds.MinRail12V:F2}V).");

        if (sample.GpuInput12V is double g12 && g12 < _thresholds.MinRail12V)
            return new WatchdogTripResult(true, $"Entrada 12V da GPU caiu para {g12:F3}V (piso seguro < {_thresholds.MinRail12V:F2}V).");

        return new WatchdogTripResult(false, null);
    }

    public async Task<WatchdogTripResult?> MonitorAsync(
        Func<CancellationToken, Task<TelemetrySample>> sampleProvider,
        CancellationTokenSource abortCts,
        TimeSpan interval,
        Action<TelemetrySample>? onSample)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(abortCts.Token))
            {
                var sample = await sampleProvider(abortCts.Token);
                onSample?.Invoke(sample);

                var trip = Evaluate(sample);
                if (trip.ShouldAbort)
                {
                    await abortCts.CancelAsync();
                    return trip;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }

        return null;
    }
}
