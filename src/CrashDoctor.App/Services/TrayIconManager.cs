using System.Windows;

namespace CrashDoctor.App.Services;

public sealed class TrayIconManager : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _notifyIcon;

    public TrayIconManager(Action restoreWindow, Action exitApplication)
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Restaurar CrashDoctor", null, (_, _) => Application.Current.Dispatcher.Invoke(restoreWindow));
        menu.Items.Add("Encerrar", null, (_, _) => Application.Current.Dispatcher.Invoke(exitApplication));

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Shield,
            Text = "CrashDoctor — Diagnostico & Caixa-Preta",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => Application.Current.Dispatcher.Invoke(restoreWindow);
    }

    public void ShowBalloon(string title, string text)
    {
        _notifyIcon.ShowBalloonTip(2500, title, text, System.Windows.Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
