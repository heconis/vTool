using System.Windows;
using System.Windows.Threading;

namespace VTool.TechnicalSpike;

public partial class SettingsWindow : Window
{
    private readonly AudioLevelMonitor _audio;
    private readonly MainWindow _output;
    private readonly TechnicalSpikeStateStore _stateStore;
    private readonly GitHubUpdateService _updateService = new();
    private readonly DispatcherTimer _refreshTimer;
    private double _latestLevel;

    internal SettingsWindow(
        AudioLevelMonitor audio,
        MainWindow output,
        TechnicalSpikeStateStore stateStore)
    {
        InitializeComponent();
        _audio = audio;
        _output = output;
        _stateStore = stateStore;
        _audio.LevelAvailable += OnLevelAvailable;
        DeviceList.ItemsSource = _audio.CaptureDevices();
        ActiveDeviceText.Text = _audio.ActiveDeviceName ?? "利用可能な既定デバイスがありません";
        PersistenceMarkerText.Text = $"識別子: {_stateStore.Current.PersistenceMarker}";
        PersistenceValueText.Text = _stateStore.Current.UserValue;
        UpdateStatusText.Text = _stateStore.Current.UpdateResultMessage
            ?? "更新は自動適用されません。まず更新を確認してください。";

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
        var latency = _output.AudioLatency;
        LatencyStatusText.Text = latency.Samples == 0
            ? "音声→描画遅延: 計測待ち"
            : $"推定入力→描画 p95: {latency.EstimatedInputToPresentP95Milliseconds:F1} ms "
              + $"(コールバック後 {latency.CallbackToPresentP95Milliseconds:F1} ms)";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void SavePersistenceButton_Click(object sender, RoutedEventArgs e)
    {
        _stateStore.SaveUserValue(PersistenceValueText.Text);
        PersistenceMarkerText.Text = $"保存しました: {_stateStore.Current.PersistenceMarker}";
    }

    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        ApplyUpdateButton.IsEnabled = false;
        UpdateErrorDetails.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "GitHub Releasesを確認しています…";
        try
        {
            var result = await _updateService.CheckAsync();
            UpdateStatusText.Text = result.Message;
            ApplyUpdateButton.IsEnabled = result.AvailableVersion is not null;
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = "アップデートを確認できませんでした。現在のバージョンで動作を継続します。";
            UpdateErrorDetailText.Text = exception.Message;
            UpdateErrorDetails.Visibility = Visibility.Visible;
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void ApplyUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        ApplyUpdateButton.IsEnabled = false;
        UpdateErrorDetails.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "更新をダウンロードしています…";
        try
        {
            await _updateService.DownloadAndApplyAsync(
                progress =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        UpdateProgress.Value = progress;
                        UpdateStatusText.Text = $"更新をダウンロードしています… {progress}%";
                    });
                },
                targetVersion => _stateStore.RecordUpdateAttempt(targetVersion));
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text = "アップデートできませんでした。現在のバージョンで動作を継続します。";
            UpdateErrorDetailText.Text = exception.Message;
            UpdateErrorDetails.Visibility = Visibility.Visible;
            CheckUpdateButton.IsEnabled = true;
            ApplyUpdateButton.IsEnabled = true;
        }
    }
}
