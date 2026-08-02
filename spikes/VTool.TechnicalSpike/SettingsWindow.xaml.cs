using System.Windows;
using System.Windows.Threading;

namespace VTool.TechnicalSpike;

public partial class SettingsWindow : Window
{
    private readonly AudioLevelMonitor _audio;
    private readonly MainWindow _output;
    private readonly DispatcherTimer _refreshTimer;
    private double _latestLevel;

    internal SettingsWindow(AudioLevelMonitor audio, MainWindow output)
    {
        InitializeComponent();
        _audio = audio;
        _output = output;
        _audio.LevelAvailable += OnLevelAvailable;
        DeviceList.ItemsSource = _audio.CaptureDevices();
        ActiveDeviceText.Text = _audio.ActiveDeviceName ?? "利用可能な既定デバイスがありません";

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        _refreshTimer.Tick += RefreshMetrics;
        _refreshTimer.Start();
        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            _audio.LevelAvailable -= OnLevelAvailable;
        };
    }

    private void OnLevelAvailable(object? sender, AudioLevelEventArgs e) => _latestLevel = e.Peak;

    private void RefreshMetrics(object? sender, EventArgs e)
    {
        AudioProgress.Value = _latestLevel;
        AudioStatusText.Text = _audio.LastError is null
            ? $"音声コールバック: {_audio.CallbackCount:N0} 回"
            : $"音声エラー: {_audio.LastError}";

        var seconds = Math.Max(_output.RunningTime.TotalSeconds, 0.001);
        RenderStatusText.Text = _output.RendererError is null
            ? $"Direct3D描画: {_output.RenderFrames / seconds:F1} fps / {_output.GraphicsAdapter}"
            : $"Direct3D描画エラー: {_output.RendererError}";
        LatencyStatusText.Text = $"音声コールバック→UI反映: {_output.LastUiLatencyMilliseconds:F1} ms";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
