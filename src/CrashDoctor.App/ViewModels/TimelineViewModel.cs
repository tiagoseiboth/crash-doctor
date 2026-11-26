using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CrashDoctor.Core.Models;

namespace CrashDoctor.App.ViewModels;

public sealed partial class TimelineViewModel : ObservableObject
{
    private IReadOnlyList<CrashTimelineCluster> _allClusters = [];

    [ObservableProperty] private string _searchFilter = string.Empty;
    [ObservableProperty] private string _severityFilter = "Todos";
    [ObservableProperty] private CrashTimelineCluster? _selectedCluster;

    public string[] AvailableSeverities { get; } = ["Todos", "Critical", "Error", "Warning"];
    public ObservableCollection<CrashTimelineCluster> FilteredClusters { get; } = [];
    public ObservableCollection<ConfigAuditItem> ConfigAuditItems { get; } = [];

    partial void OnSearchFilterChanged(string value) => ApplyFilter();
    partial void OnSeverityFilterChanged(string value) => ApplyFilter();

    public void UpdateFromReport(DiagnosticReport report)
    {
        _allClusters = report.TimelineClusters;
        ConfigAuditItems.Clear();
        foreach (var item in report.ConfigAudit)
            ConfigAuditItems.Add(item);

        ApplyFilter();
        SelectedCluster = FilteredClusters.FirstOrDefault();
    }

    private void ApplyFilter()
    {
        FilteredClusters.Clear();
        foreach (var c in _allClusters)
        {
            if (SeverityFilter != "Todos" && !c.PrimaryEvent.Severity.ToString().Equals(SeverityFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(SearchFilter))
            {
                var matches = c.PrimaryEvent.Summary.Contains(SearchFilter, StringComparison.OrdinalIgnoreCase) ||
                              c.PrimaryEvent.ProviderName.Contains(SearchFilter, StringComparison.OrdinalIgnoreCase) ||
                              (c.PrimaryEvent.ModuleOrDriver?.Contains(SearchFilter, StringComparison.OrdinalIgnoreCase) ?? false);
                if (!matches) continue;
            }

            FilteredClusters.Add(c);
        }
    }
}
