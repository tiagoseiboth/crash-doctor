using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CrashDoctor.App.Services;
using CrashDoctor.Recorder;
using Microsoft.Win32;

namespace CrashDoctor.App.ViewModels;

public sealed partial class BlackBoxViewModel : ObservableObject
{
    private readonly CrashDoctorAppServices _services;
    private readonly Action _minimizeToTrayCallback;

    [ObservableProperty] private bool _isRecording;
    [ObservableProperty] private long _samplesRecorded;
    [ObservableProperty] private string _lastSampleText = "Nenhuma amostra gravada nesta sessao.";
    [ObservableProperty] private bool _isScheduledTaskRegistered;
    [ObservableProperty] private string _statusMessage;

    public BlackBoxViewModel(CrashDoctorAppServices services, Action minimizeToTrayCallback)
    {
        _services = services;
        _minimizeToTrayCallback = minimizeToTrayCallback;
        _isScheduledTaskRegistered = ScheduledTaskHelper.IsRegistered();
        _statusMessage = $"Banco WAL: {services.DatabasePath}";
        _services.Recorder.SampleCaptured += sample =>
        {
            System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                SamplesRecorded = _services.Recorder.SamplesRecorded;
                LastSampleText = $"[{sample.TimestampUtc.ToLocalTime():HH:mm:ss}] +12V={sample.Rail12V?.ToString("F3") ?? "N/D"}V | CPU={sample.CpuTempC?.ToString("F1") ?? "N/D"}°C | GPU={sample.GpuEdgeTempC?.ToString("F1") ?? "N/D"}°C";
            });
        };
    }

    [RelayCommand]
    public async Task StartRecorderAsync()
    {
        if (IsRecording) return;
        await _services.Recorder.StartAsync(CancellationToken.None);
        IsRecording = _services.Recorder.IsRunning;
        StatusMessage = "Caixa-Preta gravando continuamente (SQLite WAL synchronous=FULL).";
    }

    [RelayCommand]
    private async Task StopRecorderAsync()
    {
        await _services.Recorder.StopAsync();
        IsRecording = false;
        StatusMessage = "Gravacao continua pausada.";
    }

    [RelayCommand]
    private void MinimizeToTray() => _minimizeToTrayCallback();

    [RelayCommand]
    private void ToggleScheduledTask()
    {
        if (IsScheduledTaskRegistered)
        {
            var (ok, msg) = ScheduledTaskHelper.Unregister();
            IsScheduledTaskRegistered = ScheduledTaskHelper.IsRegistered();
            StatusMessage = ok ? "Tarefa agendada removida." : msg;
        }
        else
        {
            var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "CrashDoctor.exe");
            var (ok, msg) = ScheduledTaskHelper.RegisterOnLogon(exe);
            IsScheduledTaskRegistered = ScheduledTaskHelper.IsRegistered();
            StatusMessage = ok ? "Tarefa agendada criada para iniciar Caixa-Preta no logon." : msg;
        }
    }

    [RelayCommand]
    private async Task ImportHWiNFOCsvAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar Log CSV do HWiNFO64",
            Filter = "Arquivos CSV (*.csv)|*.csv|Todos (*.*)|*.*"
        };
        if (dlg.ShowDialog() != true) return;

        var count = await _services.ImportHWiNFOCsvAsync(dlg.FileName, CancellationToken.None);
        StatusMessage = $"{count} amostras do HWiNFO CSV importadas para a Caixa-Preta.";
    }
}
