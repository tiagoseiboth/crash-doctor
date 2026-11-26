using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.App.Services;
using CrashDoctor.Core.Models;
using CrashDoctor.Stress;

namespace CrashDoctor.App.ViewModels;

public sealed partial class PsuStressViewModel(CrashDoctorAppServices services) : ObservableObject
{
    private CancellationTokenSource? _testCts;

    [ObservableProperty] private bool _isTesting;
    [ObservableProperty] private LoadTestProfile _selectedProfile = LoadTestProfile.CombinedPsu;
    [ObservableProperty] private int _durationSeconds = 30;
    [ObservableProperty] private double _maxCpuTempC = WatchdogThresholds.Default.MaxCpuTempC;
    [ObservableProperty] private double _maxGpuEdgeTempC = WatchdogThresholds.Default.MaxGpuEdgeTempC;
    [ObservableProperty] private double _maxGpuHotspotTempC = WatchdogThresholds.Default.MaxGpuHotspotTempC;
    [ObservableProperty] private double _maxVrmTempC = WatchdogThresholds.Default.MaxVrmTempC;
    [ObservableProperty] private double _minRail12V = WatchdogThresholds.Default.MinRail12V;

    [ObservableProperty] private string _live12VText = "N/D";
    [ObservableProperty] private string _live5VText = "N/D";
    [ObservableProperty] private string _live3V3Text = "N/D";
    [ObservableProperty] private string _liveGpu12VText = "N/D";
    [ObservableProperty] private string _liveCpuTempText = "N/D";
    [ObservableProperty] private string _liveGpuTempText = "N/D";
    [ObservableProperty] private string _liveHotspotText = "N/D";
    [ObservableProperty] private string _liveVrmTempText = "N/D";
    [ObservableProperty] private string _coverageBanner = "Clique em 'Ler Sensores Agora' para verificar cobertura ATX.";
    [ObservableProperty] private string _antiCheatBanner = "";
    [ObservableProperty] private string _testResultSummary = "Nenhum teste sob carga executado nesta sessao.";

    public LoadTestProfile[] AvailableProfiles { get; } = Enum.GetValues<LoadTestProfile>();

    [RelayCommand]
    private async Task RefreshSensorsAsync()
    {
        var sample = await services.Sensors.SampleAsync(CancellationToken.None);
        ApplySample(sample);
        AntiCheatBanner = LoadVerifierRunner.DetectRunningProtectedProcesses() ?? "Nenhum jogo/anti-cheat protegido detectado em execucao.";
    }

    [RelayCommand]
    private async Task StartTestAsync()
    {
        if (IsTesting) return;
        IsTesting = true;
        _testCts = new CancellationTokenSource();
        TestResultSummary = $"Executando perfil {SelectedProfile} (Baseline Idle -> Carga {DurationSeconds}s com Watchdog ativo)...";

        try
        {
            var thresholds = new WatchdogThresholds(MaxCpuTempC, MaxGpuEdgeTempC, MaxGpuHotspotTempC, MaxVrmTempC, MinRail12V);
            var runner = new LoadVerifierRunner(ct => services.Sensors.SampleAsync(ct), thresholds);
            var report = await runner.RunAsync(
                SelectedProfile,
                TimeSpan.FromSeconds(Math.Clamp(DurationSeconds, 5, 300)),
                s => System.Windows.Application.Current.Dispatcher.Invoke(() => ApplySample(s)),
                _testCts.Token);

            AntiCheatBanner = report.AntiCheatWarning ?? "Nenhum processo protegido detectado.";
            TestResultSummary =
                $"Perfil: {report.Profile} | Duracao: {report.Duration.TotalSeconds:F1}s | " +
                $"Abortado pelo Watchdog: {(report.AbortedByWatchdog ? $"SIM ({report.AbortReason})" : "Nao")}\n" +
                $"+12V Idle: {(report.Idle12V.HasValue ? $"{report.Idle12V:F3}V" : "N/D")} | " +
                $"+12V Min Carga: {(report.MinLoad12V.HasValue ? $"{report.MinLoad12V:F3}V" : "N/D")} | " +
                $"Droop: {(report.DroopPercent12V.HasValue ? $"{report.DroopPercent12V:F2}%" : "N/D")}\n" +
                $"Picos — CPU: {(report.MaxCpuTempC?.ToString("F1") ?? "N/D")}°C | " +
                $"GPU Edge: {(report.MaxGpuEdgeTempC?.ToString("F1") ?? "N/D")}°C | " +
                $"Hotspot: {(report.MaxGpuHotspotTempC?.ToString("F1") ?? "N/D")}°C | " +
                $"VRM: {(report.MaxVrmTempC?.ToString("F1") ?? "N/D")}°C | Erros RAM: {report.RamVerificationErrors}";
        }
        catch (OperationCanceledException)
        {
            TestResultSummary = "Teste sob carga interrompido manualmente pelo usuario.";
        }
        finally
        {
            _testCts?.Dispose();
            _testCts = null;
            IsTesting = false;
        }
    }

    [RelayCommand]
    private void AbortTest() => _testCts?.Cancel();

    public void ApplySample(TelemetrySample s)
    {
        Live12VText = s.Rail12V.HasValue ? $"{s.Rail12V:F3} V" : "N/D";
        Live5VText = s.Rail5V.HasValue ? $"{s.Rail5V:F3} V" : "N/D";
        Live3V3Text = s.Rail3V3.HasValue ? $"{s.Rail3V3:F3} V" : "N/D";
        LiveGpu12VText = s.GpuInput12V.HasValue ? $"{s.GpuInput12V:F3} V" : "N/D";
        LiveCpuTempText = s.CpuTempC.HasValue ? $"{s.CpuTempC:F1} °C" : "N/D";
        LiveGpuTempText = s.GpuEdgeTempC.HasValue ? $"{s.GpuEdgeTempC:F1} °C" : "N/D";
        LiveHotspotText = s.GpuHotspotTempC.HasValue ? $"{s.GpuHotspotTempC:F1} °C" : "N/D";
        LiveVrmTempText = s.VrmTempC.HasValue ? $"{s.VrmTempC:F1} °C" : "N/D";

        if (string.IsNullOrWhiteSpace(AntiCheatBanner))
            AntiCheatBanner = LoadVerifierRunner.DetectRunningProtectedProcesses() ?? "Nenhum jogo/anti-cheat protegido detectado em execucao.";

        CoverageBanner = s.HasAtxVoltageCoverage
            ? $"Cobertura ATX (+12V/+5V/+3.3V) ativa ({s.RawReadings.Count} sensores lidos)."
            : $"Cobertura ATX indisponivel ({services.Sensors.GetStatusSummary()}). Abra o HWiNFO64 (Somente Sensores + Shared Memory) para ler +12V/+5V/+3.3V.";
    }
}
