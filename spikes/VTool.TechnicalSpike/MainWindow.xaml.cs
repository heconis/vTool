using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace VTool.TechnicalSpike;

public partial class MainWindow : Window
{
    private readonly AudioLevelMonitor _audio = new();
    private readonly AudioLatencyTracker _audioLatency = new();
    private readonly TechnicalDiagnostics _diagnostics;
    private readonly TechnicalSpikeStateStore _stateStore;
    private readonly Stopwatch _renderWatch = Stopwatch.StartNew();
    private readonly string? _diagnosticsPath;
    private Direct3DOutputRenderer? _renderer;
    private string? _rendererError;
    private SettingsWindow? _settingsWindow;
    private Point _dragStart;
    private float _startX;
    private float _startY;
    private AudioRenderSample? _latestAudioSample;
    private float _offsetX;
    private float _offsetY;
    private float _scale = 0.75f;
    private bool _dragging;
    private long _lastAudioTimestamp;
    private long _lastPresentedAudioTimestamp;

    internal MainWindow(TechnicalSpikeStateStore stateStore, string? diagnosticsPath = null)
    {
        InitializeComponent();
        _stateStore = stateStore;
        _diagnosticsPath = diagnosticsPath;
        _diagnostics = new TechnicalDiagnostics(_audio);

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        SizeChanged += (_, _) => ResizeRenderer();
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseLeftButtonUp += (_, _) =>
        {
            _dragging = false;
            ReleaseMouseCapture();
        };
        MouseMove += OnMouseMove;
        MouseWheel += OnMouseWheel;
        MouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                ShowSettings();
            }
        };
    }

    public long RenderFrames => _renderer?.FrameCount ?? 0;

    public string? RendererError => _renderer?.LastError ?? _rendererError;

    public string? GraphicsAdapter => _renderer?.AdapterName;

    internal AlphaInspection? AlphaInspection => _renderer?.InspectAlpha();

    internal AudioLatencySummary AudioLatency => _audioLatency.Snapshot();

    public double LastUiLatencyMilliseconds { get; private set; }

    public TimeSpan RunningTime => _renderWatch.Elapsed;

    public double StartupMilliseconds { get; private set; }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        WindowStyleController.DisableMinimize(handle);

        try
        {
            _renderer = new Direct3DOutputRenderer(handle);
            ResizeRenderer();
        }
        catch (Exception exception)
        {
            _renderer?.Dispose();
            _renderer = null;
            _rendererError = exception.ToString();
            Debug.WriteLine(exception);
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        using (var process = Process.GetCurrentProcess())
        {
            StartupMilliseconds = (DateTime.Now - process.StartTime).TotalMilliseconds;
        }

        _audio.LevelAvailable += OnAudioLevel;
        _audio.StartDefaultCapture();
        CompositionTarget.Rendering += Animate;

        if (_diagnosticsPath is not null)
        {
            var loopbackProbe = LoopbackProbe.RunAsync(TimeSpan.FromSeconds(1));
            ShowSettings();
            await Task.Delay(TimeSpan.FromSeconds(5));
            await _diagnostics.WriteAsync(
                _diagnosticsPath,
                this,
                _settingsWindow is { IsVisible: true },
                await loopbackProbe,
                _stateStore);
            Close();
        }
    }

    private void OnAudioLevel(object? sender, AudioLevelEventArgs e)
    {
        Volatile.Write(
            ref _latestAudioSample,
            new AudioRenderSample(e.Peak, e.Timestamp, e.BufferDurationMilliseconds));
        _lastAudioTimestamp = e.Timestamp;
        Dispatcher.BeginInvoke(() =>
        {
            LastUiLatencyMilliseconds = Stopwatch.GetElapsedTime(_lastAudioTimestamp).TotalMilliseconds;
        }, DispatcherPriority.Render);
    }

    private void Animate(object? sender, EventArgs e)
    {
        var renderer = _renderer;
        if (renderer is null)
        {
            return;
        }

        var sample = Volatile.Read(ref _latestAudioSample);
        renderer.Render(new RenderState(
            (float)(sample?.Peak ?? 0),
            (float)_renderWatch.Elapsed.TotalSeconds,
            _scale,
            _offsetX,
            _offsetY));

        if (sample is not null && sample.Timestamp != _lastPresentedAudioTimestamp && renderer.LastError is null)
        {
            _lastPresentedAudioTimestamp = sample.Timestamp;
            _audioLatency.Record(
                sample.BufferDurationMilliseconds,
                Stopwatch.GetElapsedTime(sample.Timestamp).TotalMilliseconds);
        }
    }

    private void ResizeRenderer()
    {
        if (_renderer is null)
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero && WindowStyleController.TryGetClientSize(handle, out var width, out var height))
        {
            _renderer.Resize((int)width, (int)height);
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1)
        {
            return;
        }

        _dragging = true;
        _dragStart = e.GetPosition(this);
        _startX = _offsetX;
        _startY = _offsetY;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(this);
        _offsetX = _startX + (float)((current.X - _dragStart.X) / Math.Max(ActualWidth, 1));
        _offsetY = _startY + (float)((current.Y - _dragStart.Y) / Math.Max(ActualHeight, 1));
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        _scale = Math.Clamp(_scale + (e.Delta > 0 ? 0.05f : -0.05f), 0.2f, 3f);
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_audio, this, _stateStore);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= Animate;
        _audio.Dispose();
        _renderer?.Dispose();
        _settingsWindow?.Close();
    }

    private sealed record AudioRenderSample(double Peak, long Timestamp, double BufferDurationMilliseconds);
}
