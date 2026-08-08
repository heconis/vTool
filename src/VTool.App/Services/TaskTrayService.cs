using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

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
        _icon = CreateMicrophoneIcon();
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

    private static Icon CreateMicrophoneIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var fill = new SolidBrush(Color.FromArgb(52, 160, 219)))
        using (var stroke = new Pen(Color.White, 2.2f))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            graphics.FillEllipse(fill, 1, 1, 30, 30);
            graphics.DrawRoundRect(stroke, new RectangleF(11, 6, 10, 14), 5);
            graphics.DrawArc(stroke, 8, 10, 16, 15, 0, 180);
            graphics.DrawLine(stroke, 16, 25, 16, 28);
            graphics.DrawLine(stroke, 11, 28, 21, 28);
        }

        var handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

internal static class GraphicsExtensions
{
    public static void DrawRoundRect(this Graphics graphics, Pen pen, RectangleF rectangle, float radius)
    {
        using var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
    }
}
