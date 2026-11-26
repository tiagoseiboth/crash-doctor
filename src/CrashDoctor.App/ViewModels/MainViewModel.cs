using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.App.Services;
using CrashDoctor.Core.Models;

namespace CrashDoctor.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly CrashDoctorAppServices _services;

    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Pronto • 100% User-Mode (Zero Kernel Driver)";
    [ObservableProperty] private DiagnosticReport? _lastReport;

    public OverviewViewModel Overview { get; }
    public TimelineViewModel Timeline { get; }
    public PsuStressViewModel PsuStress { get; }
    public BlackBoxViewModel BlackBox { get; }
    public RemediationViewModel Remediation { get; }
    public SettingsExportViewModel SettingsExport { get; }

    public MainViewModel(CrashDoctorAppServices services, Action minimizeToTrayCallback)
    {
        _services = services;
        Overview = new OverviewViewModel(RunQuickScanAsync, NavigateToFix);
        Timeline = new TimelineViewModel();
        PsuStress = new PsuStressViewModel(services);
        BlackBox = new BlackBoxViewModel(services, minimizeToTrayCallback);
        Remediation = new RemediationViewModel(services);
        SettingsExport = new SettingsExportViewModel(services, () => LastReport);
    }

    public static MainViewModel CreateDefault(Action minimizeToTrayCallback)
        => new(new CrashDoctorAppServices(), minimizeToTrayCallback);

    [RelayCommand]
    public async Task RunQuickScanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = "Coletando logs do Windows, minidumps, configuracoes e Caixa-Preta...";

        try
        {
            var report = await _services.RunFullScanAsync(
                SettingsExport.DaysBack,
                SettingsExport.AllowOnlineSymbols,
                CancellationToken.None);

            LastReport = report;
            Overview.UpdateFromReport(report);
            Timeline.UpdateFromReport(report);
            Remediation.UpdateRecommendations(report);
            if (_services.LastLiveSample is not null)
                PsuStress.ApplySample(_services.LastLiveSample);
            StatusText = $"Varredura concluida: {report.Hypotheses.Count} hipoteses | {report.TimelineClusters.Count} clusters de eventos.";
        }
        catch (Exception ex)
        {
            StatusText = $"Erro na varredura: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NavigateToFix(string fixId)
    {
        Remediation.SelectFixById(fixId);
        SelectedTabIndex = 4;
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
