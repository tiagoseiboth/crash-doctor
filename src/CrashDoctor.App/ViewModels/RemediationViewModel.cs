using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.App.Services;
using CrashDoctor.Core.Models;
using CrashDoctor.Remediation;

namespace CrashDoctor.App.ViewModels;

public sealed record SnapshotListItem(string FilePath, string DisplayTitle, DateTimeOffset AppliedAtUtc);

public sealed partial class RemediationViewModel : ObservableObject
{
    private readonly CrashDoctorAppServices _services;

    [ObservableProperty] private FixAction? _selectedFix;
    [ObservableProperty] private string _selectedFixPreview = string.Empty;
    [ObservableProperty] private bool _createRestorePoint = true;
    [ObservableProperty] private string _executionLog = "Selecione uma correcao para visualizar o script exato e aplicar com backup.";

    public ObservableCollection<FixAction> Fixes { get; } = [];
    public ObservableCollection<string> RecommendedIds { get; } = [];
    public ObservableCollection<SnapshotListItem> Snapshots { get; } = [];

    public RemediationViewModel(CrashDoctorAppServices services)
    {
        _services = services;
        foreach (var f in RemediationManager.LoadCatalog(services.FixesCatalogPath))
            Fixes.Add(f);
        SelectedFix = Fixes.FirstOrDefault();
        RefreshSnapshots();
    }

    partial void OnSelectedFixChanged(FixAction? value)
    {
        SelectedFixPreview = value is null ? string.Empty : RemediationManager.BuildPreview(value);
    }

    public void UpdateRecommendations(DiagnosticReport report)
    {
        RecommendedIds.Clear();
        foreach (var id in report.Hypotheses.SelectMany(h => h.SuggestedFixIds).Distinct(StringComparer.OrdinalIgnoreCase))
            RecommendedIds.Add(id);
    }

    public void SelectFixById(string fixId)
    {
        var match = Fixes.FirstOrDefault(f => f.Id.Equals(fixId, StringComparison.OrdinalIgnoreCase));
        if (match is not null) SelectedFix = match;
    }

    [RelayCommand]
    private async Task ApplySelectedFixAsync()
    {
        if (SelectedFix is null) return;

        if (!SelectedFix.GuidanceOnly)
        {
            var confirm = MessageBox.Show(
                $"Deseja aplicar '{SelectedFix.Title}'?\n\nUm backup completo para Rollback sera gravado antes de qualquer alteracao.",
                "Confirmar Correcao Assistida",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
        }

        var result = await _services.Remediation.ApplyAsync(SelectedFix, CreateRestorePoint, CancellationToken.None);
        ExecutionLog = result.Success
            ? $"[SUCESSO] {result.OutputLog}\nSnapshot: {result.SnapshotPath ?? "N/A"}"
            : $"[ERRO] {result.ErrorMessage}\n{result.OutputLog}";
        RefreshSnapshots();
    }

    [RelayCommand]
    private async Task RollbackSnapshotAsync(SnapshotListItem? item)
    {
        if (item is null) return;
        var ok = await _services.Remediation.RollbackAsync(item.FilePath, CancellationToken.None);
        ExecutionLog = ok
            ? $"[ROLLBACK CONCLUIDO] Estado restaurado para '{item.DisplayTitle}'."
            : $"[ERRO] Nao foi possivel reverter '{item.DisplayTitle}'.";
    }

    [RelayCommand]
    public void RefreshSnapshots()
    {
        Snapshots.Clear();
        foreach (var (path, snap) in _services.Remediation.ListSnapshots())
        {
            Snapshots.Add(new SnapshotListItem(path, $"{snap.FixTitle} ({snap.AppliedAtUtc.ToLocalTime():dd/MM HH:mm:ss})", snap.AppliedAtUtc));
        }
    }
}
