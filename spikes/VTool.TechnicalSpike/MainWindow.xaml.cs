using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VTool.TechnicalSpike;

public partial class MainWindow : Window
{
    private readonly AudioLevelMonitor _audio = new();
    private readonly TechnicalDiagnostics _diagnostics;
    private readonly Stopwatch _renderWatch = Stopwatch.StartNew();
    private readonly DispatcherTimer _animationTimer;
    private readonly string? _diagnosticsPath;
    private SettingsWindow? _settingsWindow;
    private Point _dragStart;
    private double _startX;
    private double _startY;
    private double _level;
    private bool _talking;
    private bool _dragging;
    private long _lastAudioTimestamp;
    private long _renderFrames;

    public MainWindow(string? diagnosticsPath = null)
    {
        InitializeComponent();
        _diagnosticsPath = diagnosticsPath;
        _diagnostics = new TechnicalDiagnostics(_audio);
        AvatarImage.Source = AvatarSpriteFactory.Create(false);

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _animationTimer.Tick += Animate;

        Loaded += OnLoaded;
        Closed += OnClosed;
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

    public long RenderFrames => Interlocked.Read(ref _renderFrames);

    public double LastUiLatencyMilliseconds { get; private set; }

    public TimeSpan RunningTime => _renderWatch.Elapsed;

    public double StartupMilliseconds { get; private set; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        using (var process = Process.GetCurrentProcess())
        {
            StartupMilliseconds = (DateTime.Now - process.StartTime).TotalMilliseconds;
        }
        _audio.LevelAvailable += OnAudioLevel;
        _audio.StartDefaultCapture();
        _animationTimer.Start();
        CompositionTarget.Rendering += OnRendering;

        if (_diagnosticsPath is not null)
        {
            var loopbackProbe = LoopbackProbe.RunAsync(TimeSpan.FromSeconds(1));
            ShowSettings();
            await Task.Delay(TimeSpan.FromSeconds(5));
            await _diagnostics.WriteAsync(
                _diagnosticsPath,
                this,
                _settingsWindow is { IsVisible: true },
                await loopbackProbe);
            Close();
        }
    }

    private void OnAudioLevel(object? sender, AudioLevelEventArgs e)
    {
        _level = e.Peak;
        _lastAudioTimestamp = e.Timestamp;
        Dispatcher.BeginInvoke(() =>
        {
            LastUiLatencyMilliseconds = Stopwatch.GetElapsedTime(_lastAudioTimestamp).TotalMilliseconds;
        }, DispatcherPriority.Render);
    }

    private void Animate(object? sender, EventArgs e)
    {
        var nowTalking = _level >= 0.035;
        if (nowTalking != _talking)
        {
            _talking = nowTalking;
            AvatarImage.Source = AvatarSpriteFactory.Create(_talking);
        }

        var seconds = _renderWatch.Elapsed.TotalSeconds;
        var bounce = _talking ? Math.Abs(Math.Sin(seconds * 10)) * 18 : Math.Sin(seconds * 2.2) * 3;
        AvatarTranslation.Y = -bounce;
        AvatarImage.Opacity = _talking ? 1 : 0.72;
    }

    private void OnRendering(object? sender, EventArgs e) => Interlocked.Increment(ref _renderFrames);

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1)
        {
            return;
        }

        _dragging = true;
        _dragStart = e.GetPosition(this);
        _startX = AvatarTranslation.X;
        _startY = AvatarTranslation.Y;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(this);
        AvatarTranslation.X = _startX + current.X - _dragStart.X;
        AvatarTranslation.Y = _startY + current.Y - _dragStart.Y;
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var next = Math.Clamp(AvatarScale.ScaleX + (e.Delta > 0 ? 0.05 : -0.05), 0.2, 3.0);
        AvatarScale.ScaleX = next;
        AvatarScale.ScaleY = next;
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_audio, this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        _animationTimer.Stop();
        _audio.Dispose();
        _settingsWindow?.Close();
    }
}
