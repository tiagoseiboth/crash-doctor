using System.Windows;
using CrashDoctor.App.Cli;
using CrashDoctor.App.Services;
using CrashDoctor.App.ViewModels;
using CrashDoctor.App.Views;

namespace CrashDoctor.App;

public partial class App : Application
{
    private TrayIconManager? _tray;
    private MainViewModel? _mainVm;
    private MainWindow? _mainWindow;
    private bool _isExiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length > 0 && !e.Args.Any(a => a.Equals("--gui", StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var exitCode = await CliRouter.RunAsync(e.Args);
            Shutdown(exitCode);
            return;
        }

        ShutdownMode = ShutdownMode.OnMainWindowClose;
        _mainVm = MainViewModel.CreateDefault(MinimizeToTray);
        _mainWindow = new MainWindow { DataContext = _mainVm };
        MainWindow = _mainWindow;

        _tray = new TrayIconManager(RestoreFromTray, ExitApplication);
        _mainWindow.Closing += (_, args) =>
        {
            if (!_isExiting && _mainVm.BlackBox.IsRecording)
            {
                args.Cancel = true;
                MinimizeToTray();
            }
        };

        if (e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)))
        {
            await _mainVm.BlackBox.StartRecorderAsync();
            _mainWindow.Hide();
            _tray.ShowBalloon("CrashDoctor", "Caixa-Preta iniciada em segundo plano na bandeja.");
        }
        else
        {
            _mainWindow.Show();
        }
    }

    private void MinimizeToTray()
    {
        _mainWindow?.Hide();
        _tray?.ShowBalloon("CrashDoctor", "Executando na bandeja do sistema.");
    }

    private void RestoreFromTray()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private async void ExitApplication()
    {
        _isExiting = true;
        if (_mainVm is not null) await _mainVm.DisposeAsync();
        _tray?.Dispose();
        Shutdown(0);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_mainVm is not null) await _mainVm.DisposeAsync();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
