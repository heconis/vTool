using System.Drawing;

namespace VTool.App.Services;

public sealed class TaskTrayService : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private Action? _notificationAction;
    private bool _disposed;

    public TaskTrayService(Action showSettings, Action exitApplication)
    {
        ArgumentNullException.ThrowIfNull(showSettings);
        ArgumentNullException.ThrowIfNull(exitApplication);
        _icon = CreateApplicationIcon();
        var menu = new System.Windows.Forms.ContextMenuStrip();
        var settingsItem = menu.Items.Add("設定を開く");
        settingsItem.Font = new Font(settingsItem.Font, FontStyle.Bold);
        settingsItem.Click += (_, _) => showSettings();
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("vToolを終了").Click += (_, _) => exitApplication();
        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "vTool - 実行中",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => showSettings();
        _notifyIcon.BalloonTipClicked += (_, _) => _notificationAction?.Invoke();
    }

    public void ShowUpdateAvailable(Action openUpdateSettings)
    {
        ArgumentNullException.ThrowIfNull(openUpdateSettings);
        if (_disposed)
        {
            return;
        }

        _notificationAction = openUpdateSettings;
        _notifyIcon.ShowBalloonTip(
            8000,
            "vToolのアップデートがあります",
            "詳細は設定画面を確認してください。\nクリックして設定を開く",
            System.Windows.Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    private static Icon CreateApplicationIcon()
    {
        var executablePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(executablePath) && File.Exists(executablePath))
        {
            using var executableIcon = Icon.ExtractAssociatedIcon(executablePath);
            if (executableIcon is not null)
            {
                return (Icon)executableIcon.Clone();
            }
        }

        return (Icon)SystemIcons.Application.Clone();
    }
}
