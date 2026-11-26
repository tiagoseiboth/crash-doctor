using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.App.Services;
using CrashDoctor.Core.Models;
using Microsoft.Win32;

namespace CrashDoctor.App.ViewModels;

public sealed partial class SettingsExportViewModel(
    CrashDoctorAppServices services,
    Func<DiagnosticReport?> getReportCallback) : ObservableObject
{
    [ObservableProperty] private int _daysBack = 14;
    [ObservableProperty] private bool _allowOnlineSymbols;
    [ObservableProperty] private string _outputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CrashDoctor-Laudos");
    [ObservableProperty] private string _exportStatus = "Execute uma varredura para habilitar a exportacao de laudos.";

    public int[] AvailableDays { get; } = [7, 14, 30];

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Selecionar pasta para exportar laudos" };
        if (dlg.ShowDialog() == true)
            OutputDirectory = dlg.FolderName;
    }

    [RelayCommand]
    private Task ExportAllAsync() => ExportFormatsAsync(["html", "markdown", "json"]);

    [RelayCommand]
    private Task ExportHtmlAsync() => ExportFormatsAsync(["html"]);

    [RelayCommand]
    private Task ExportMarkdownAsync() => ExportFormatsAsync(["markdown"]);

    [RelayCommand]
    private Task ExportJsonAsync() => ExportFormatsAsync(["json"]);

    private async Task ExportFormatsAsync(string[] formats)
    {
        var report = getReportCallback();
        if (report is null)
        {
            ExportStatus = "Nenhum diagnostico em memoria ainda. Clique em 'Executar Varredura Completa' primeiro.";
            return;
        }

        var files = await services.ExportReportAsync(report, formats, OutputDirectory, CancellationToken.None);
        ExportStatus = "Exportado com sucesso:\n" + string.Join("\n", files);
    }
}
