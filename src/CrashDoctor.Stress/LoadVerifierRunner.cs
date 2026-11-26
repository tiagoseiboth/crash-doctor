using System.Diagnostics;
using CrashDoctor.Core.Models;
using CrashDoctor.Core.Security;
using CrashDoctor.Stress.Workloads;

namespace CrashDoctor.Stress;

public enum LoadTestProfile
{
    Cpu,
    Ram,
    Gpu,
    CombinedPsu
}

public sealed record LoadTestReport(
    LoadTestProfile Profile,
    TimeSpan Duration,
    bool AbortedByWatchdog,
    string? AbortReason,
    double? Idle12V,
    double? MinLoad12V,
    double? DroopPercent12V,
    double? MaxCpuTempC,
    double? MaxGpuEdgeTempC,
    double? MaxGpuHotspotTempC,
    double? MaxVrmTempC,
    int RamVerificationErrors,
    bool GpuWorkerAvailable,
    IReadOnlyList<TelemetrySample> Samples,
    string? AntiCheatWarning);

public sealed class LoadVerifierRunner(
    Func<CancellationToken, Task<TelemetrySample>> sampleProvider,
    WatchdogThresholds? thresholds = null)
{
    public static string? DetectRunningProtectedProcesses()
    {
        try
        {
            var found = Process.GetProcesses()
                .Select(p => p.ProcessName)
                .Where(AntiCheatGuard.IsProtectedProcessName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return found.Count > 0
                ? $"Processos de jogo/anti-cheat detectados ({string.Join(", ", found)}). Feche o jogo antes de rodar testes sob carga."
                : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<LoadTestReport> RunAsync(
        LoadTestProfile profile,
        TimeSpan? loadDuration = null,
        Action<TelemetrySample>? onSample = null,
        CancellationToken externalToken = default)
    {
        var antiCheatWarning = DetectRunningProtectedProcesses();
        var duration = loadDuration ?? TimeSpan.FromSeconds(30);
        var samples = new List<TelemetrySample>();
        var sw = Stopwatch.StartNew();

        // Fase 1: Baseline Idle (5s ou 1.5s minimo se duracao muito curta)
        var idleTime = duration < TimeSpan.FromSeconds(10) ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(5);
        var idleSamples = new List<TelemetrySample>();
        var idleEnd = DateTimeOffset.UtcNow + idleTime;
        while (DateTimeOffset.UtcNow < idleEnd && !externalToken.IsCancellationRequested)
        {
            var s = await sampleProvider(externalToken);
            idleSamples.Add(s);
            samples.Add(s);
            onSample?.Invoke(s);
            await Task.Delay(500, externalToken);
        }

        // Fase 2: Carga controlada com Watchdog
        var watchdog = new LoadWatchdog(thresholds);
        using var loadCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        loadCts.CancelAfter(duration);

        var loadSamples = new List<TelemetrySample>();
        int ramErrors = 0;
        bool gpuAvailable = true;

        var monitorTask = watchdog.MonitorAsync(sampleProvider, loadCts, TimeSpan.FromMilliseconds(250), s =>
        {
            lock (loadSamples) loadSamples.Add(s);
            lock (samples) samples.Add(s);
            onSample?.Invoke(s);
        });

        var workerTasks = new List<Task>();
        if (profile is LoadTestProfile.Cpu or LoadTestProfile.CombinedPsu)
            workerTasks.Add(CpuLoadWorker.RunAsync(null, loadCts.Token));

        if (profile == LoadTestProfile.Ram)
            workerTasks.Add(Task.Run(async () => ramErrors = await RamLoadWorker.RunAsync(256, loadCts.Token)));

        if (profile is LoadTestProfile.Gpu or LoadTestProfile.CombinedPsu)
            workerTasks.Add(Task.Run(async () => gpuAvailable = await GpuComputeLoadWorker.RunAsync(loadCts.Token)));

        var trip = await monitorTask;
        await Task.WhenAll(workerTasks.Select(t => t.ContinueWith(_ => { }, TaskScheduler.Default)));

        // Fase 3: Cooldown breve
        if (!externalToken.IsCancellationRequested)
        {
            var s = await sampleProvider(externalToken);
            samples.Add(s);
            onSample?.Invoke(s);
        }

        var idle12 = idleSamples.Where(s => s.Rail12V.HasValue).Select(s => s.Rail12V!.Value).DefaultIfEmpty().Average();
        double? idle12Opt = idleSamples.Any(s => s.Rail12V.HasValue) ? idle12 : null;
        var load12List = loadSamples.Where(s => s.Rail12V.HasValue).Select(s => s.Rail12V!.Value).ToList();
        double? minLoad12 = load12List.Count > 0 ? load12List.Min() : null;
        double? droopPct = (idle12Opt is > 0.1 && minLoad12.HasValue)
            ? Math.Round(((idle12Opt.Value - minLoad12.Value) / idle12Opt.Value) * 100.0, 2)
            : null;

        return new LoadTestReport(
            Profile: profile,
            Duration: sw.Elapsed,
            AbortedByWatchdog: trip?.ShouldAbort == true,
            AbortReason: trip?.Reason,
            Idle12V: idle12Opt,
            MinLoad12V: minLoad12,
            DroopPercent12V: droopPct,
            MaxCpuTempC: MaxOrNull(samples, s => s.CpuTempC),
            MaxGpuEdgeTempC: MaxOrNull(samples, s => s.GpuEdgeTempC),
            MaxGpuHotspotTempC: MaxOrNull(samples, s => s.GpuHotspotTempC),
            MaxVrmTempC: MaxOrNull(samples, s => s.VrmTempC),
            RamVerificationErrors: ramErrors,
            GpuWorkerAvailable: gpuAvailable,
            Samples: samples,
            AntiCheatWarning: antiCheatWarning);
    }

    private static double? MaxOrNull(List<TelemetrySample> samples, Func<TelemetrySample, double?> selector)
    {
        var vals = samples.Select(selector).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return vals.Count > 0 ? vals.Max() : null;
    }
}
