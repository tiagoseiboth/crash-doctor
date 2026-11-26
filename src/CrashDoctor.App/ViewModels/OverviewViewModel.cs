using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.Core.Models;

namespace CrashDoctor.App.ViewModels;

public sealed partial class OverviewViewModel(
    Func<Task> runScanCallback,
    Action<string> openFixCallback) : ObservableObject
{
    [ObservableProperty] private string _osVersion = "Aguardando varredura...";
    [ObservableProperty] private string _cpuName = "-";
    [ObservableProperty] private string _ramSummary = "-";
    [ObservableProperty] private string _biosVersion = "-";
    [ObservableProperty] private string _gpuSummary = "-";
    [ObservableProperty] private string _securityModeSummary = "100% User-Mode";
    [ObservableProperty] private bool _hasReport;
    [ObservableProperty] private bool _hasWarnings;

    public ObservableCollection<string> CoverageWarnings { get; } = [];
    public ObservableCollection<CollectorResult<int>> CollectorStatuses { get; } = [];
    public ObservableCollection<DiagnosticHypothesis> Hypotheses { get; } = [];

    public void UpdateFromReport(DiagnosticReport report)
    {
        OsVersion = report.Hardware.OsVersion;
        CpuName = report.Hardware.CpuName;
        RamSummary = report.Hardware.RamSummary;
        BiosVersion = report.Hardware.BiosVersion;
        GpuSummary = report.Hardware.Gpus.Count > 0
            ? string.Join(" | ", report.Hardware.Gpus.Select(g => $"{g.Name} ({g.DriverVersion})"))
            : "Nenhuma GPU listada";
        SecurityModeSummary = $"Modo Seguranca: {(report.Hardware.IsSafeMode ? "Sim" : "Nao")} | HVCI: {(report.Hardware.IsHvciEnabled ? "Ativo" : "Inativo")}";

        CoverageWarnings.Clear();
        foreach (var w in report.CoverageWarnings) CoverageWarnings.Add(w);
        HasWarnings = CoverageWarnings.Count > 0;

        CollectorStatuses.Clear();
        foreach (var c in report.CollectorStatuses) CollectorStatuses.Add(c);

        Hypotheses.Clear();
        foreach (var h in report.Hypotheses) Hypotheses.Add(h);

        HasReport = true;
    }

    [RelayCommand]
    private Task RunScanAsync() => runScanCallback();

    [RelayCommand]
    private void OpenFix(string? fixId)
    {
        if (!string.IsNullOrWhiteSpace(fixId))
            openFixCallback(fixId);
    }
}
