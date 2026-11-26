using CrashDoctor.Core.Interfaces;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Recorder;

public sealed class BlackBoxRecorderService(
    Func<CancellationToken, Task<TelemetrySample>> sampleProvider,
    ITelemetryStore store,
    TimeSpan? interval = null) : IAsyncDisposable
{
    private readonly TimeSpan _interval = interval ?? TimeSpan.FromSeconds(1);
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public bool IsRunning { get; private set; }
    public long SamplesRecorded { get; private set; }
    public TelemetrySample? LastSample { get; private set; }

    public event Action<TelemetrySample>? SampleCaptured;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (IsRunning) return;
        await store.InitializeAsync(cancellationToken);

        _cts = new CancellationTokenSource();
        IsRunning = true;
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token), CancellationToken.None);
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    var sample = await sampleProvider(ct);
                    await store.AppendAsync(sample, ct);
                    SamplesRecorded++;
                    LastSample = sample;
                    SampleCaptured?.Invoke(sample);

                    if (SamplesRecorded % 60 == 0 && store is SqliteTelemetryStore sqlite)
                        await sqlite.PruneAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Nao interrompe a Caixa-Preta se um tick de sensor falhar pontualmente
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsRunning = false;
        }
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;
        await _cts.CancelAsync();
        if (_loopTask is not null)
        {
            try { await _loopTask; } catch { }
        }
        _cts.Dispose();
        _cts = null;
        _loopTask = null;
        IsRunning = false;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
