using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Text.Json;
using VTool.App.Rendering;
using VTool.App.ViewModels;
using VTool.Core.Models;

namespace VTool.App;

public partial class CharacterOutputWindow : Window
{
    public event EventHandler? RestartFirstRunRequested;

    private readonly CharacterOutputViewModel _viewModel;
    private readonly string? _alphaDiagnosticsPath;
    private readonly DispatcherTimer _avatarSaveTimer;
    private readonly DispatcherTimer _windowSaveTimer;
    private Direct3DCharacterRenderer? _renderer;
    private readonly FrameSchedule _frames = new();
    private IntPtr _handle;
    private (int Width, int Height) _clientSize;
    internal long PresentedFrames => _renderer?.FrameCount ?? 0;
    internal long LastPresentTimestamp { get; private set; }
    internal string? RendererError => _renderer?.LastError;
    private GlobalHotkeyController? _hotkeys;
    private SettingsWindow? _settingsWindow;
    private Point _pointerStart;
    private Point _lastPointer;
    private Point _lastClickPosition;
    private long _lastClickTimestamp;
    private bool _pointerPressed;
    private bool _dragging;
    private bool _loaded;
    private bool _closing;
    private bool _closeApproved;
    private WindowState _lastVisibleWindowState = WindowState.Normal;

    public CharacterOutputWindow(CharacterOutputViewModel viewModel, string? alphaDiagnosticsPath = null)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _alphaDiagnosticsPath = alphaDiagnosticsPath;
        InitializeComponent();
        DataContext = viewModel;
        WindowPlacementController.Restore(this, viewModel.InitialWindowPlacement);
        _lastVisibleWindowState = WindowState;

        _avatarSaveTimer = CreateDebounceTimer(TimeSpan.FromMilliseconds(450), SaveAvatarAsync);
        _windowSaveTimer = CreateDebounceTimer(TimeSpan.FromMilliseconds(600), SaveWindowAsync);
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        Closing += OnClosing;
        SizeChanged += OnWindowPlacementChanged;
        LocationChanged += OnWindowPlacementChanged;
        StateChanged += OnWindowStateChanged;
        PreviewMouseLeftButtonDown += OnMouseLeftButtonDown;
        PreviewMouseMove += OnMouseMove;
        PreviewMouseLeftButtonUp += OnMouseLeftButtonUp;
        PreviewMouseWheel += OnMouseWheel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.ExpressionHotkeysChanged += OnExpressionHotkeysChanged;
    }

    public void StartAudio() => _viewModel.StartAudio();

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        _handle = helper.Handle;
        WindowStyleController.DisableMinimize(helper.Handle);
        HwndSource.FromHwnd(helper.Handle)?.AddHook(WindowMessageHook);
        _hotkeys = new GlobalHotkeyController(helper.Handle);
        RebuildHotkeys();
        try
        {
            _renderer = new Direct3DCharacterRenderer(helper.Handle, _viewModel.CharacterImage);
            ResizeRenderer();
        }
        catch (Exception exception)
        {
            _renderer?.Dispose();
            _renderer = null;
            ShowFallbackImage();
            _viewModel.LogRendererFailure(exception);
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loaded = true;
        CompositionTarget.Rendering += RenderFrame;
        if (_alphaDiagnosticsPath is not null)
        {
            await WriteAlphaDiagnosticsAsync(_alphaDiagnosticsPath).ConfigureAwait(true);
        }
    }

    private IntPtr WindowMessageHook(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (WindowStyleController.IsMinimizeRequest(message, wParam))
        {
            handled = true;
        }
        else if (message == GlobalHotkeyController.HotkeyMessage
            && _hotkeys?.TryResolve(wParam, out var target) == true)
        {
            if (target.OpensSettings)
            {
                ShowSettings();
            }
            else if (target.ExpressionId is { } expressionId)
            {
                _viewModel.SelectExpressionFromHotkey(expressionId);
            }

            handled = true;
        }

        return IntPtr.Zero;
    }

    private void RenderFrame(object? sender, EventArgs e)
    {
        _viewModel.AdvanceAnimation();
        PresentCurrentState();
    }

    private void PresentCurrentState()
    {
        if (_renderer is null) return;
        ResizeRenderer();
        var state = _viewModel.CreateRenderState();
        var now = Stopwatch.GetTimestamp();
        if (!_frames.ShouldPresent(state, now)) return;

        _renderer.Render(state);
        if (_renderer.LastError is null)
        {
            LastPresentTimestamp = Stopwatch.GetTimestamp();
            _frames.Presented(state, now);
        }
        else
        {
            _frames.Invalidate();
        }
    }

    private void ResizeRenderer()
    {
        if (_renderer is null)
        {
            return;
        }

        if (_handle != IntPtr.Zero
            && WindowStyleController.TryGetClientSize(_handle, out var width, out var height)
            && _clientSize != (width, height))
        {
            _renderer.Resize(width, height);
            _clientSize = (width, height);
            _frames.Invalidate();
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var current = e.GetPosition(this);
        var timestamp = Environment.TickCount64;
        var isDoubleClick = e.ClickCount > 1
            || (_lastClickTimestamp > 0
                && timestamp - _lastClickTimestamp <= WindowStyleController.DoubleClickTime
                && Math.Abs(current.X - _lastClickPosition.X) <= WindowStyleController.DoubleClickWidth
                && Math.Abs(current.Y - _lastClickPosition.Y) <= WindowStyleController.DoubleClickHeight);
        if (isDoubleClick)
        {
            _lastClickTimestamp = 0;
            _pointerPressed = false;
            _dragging = false;
            ReleaseMouseCapture();
            ShowSettings();
            e.Handled = true;
            return;
        }

        _lastClickTimestamp = timestamp;
        _lastClickPosition = current;

        if (_viewModel.Avatar.Locked)
        {
            return;
        }

        _pointerPressed = true;
        _pointerStart = current;
        _lastPointer = _pointerStart;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_pointerPressed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(this);
        if (!_dragging
            && Math.Abs(current.X - _pointerStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(current.Y - _pointerStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragging = true;
        _viewModel.MoveAvatar(
            (current.X - _lastPointer.X) / Math.Max(ActualWidth, 1),
            (current.Y - _lastPointer.Y) / Math.Max(ActualHeight, 1));
        _lastPointer = current;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var shouldSave = _dragging;
        _pointerPressed = false;
        _dragging = false;
        ReleaseMouseCapture();
        if (shouldSave)
        {
            RestartTimer(_avatarSaveTimer);
        }
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        _viewModel.ScaleAvatar(e.Delta / 120d);
        RestartTimer(_avatarSaveTimer);
        e.Handled = true;
    }

    public void ShowSettings(SettingsSection? section = null)
    {
        if (_closing) return;

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_viewModel, this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (!_settingsWindow.IsVisible)
        {
            _settingsWindow.Show();
        }

        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }

        _settingsWindow.Activate();
        if (section is not null)
        {
            _settingsWindow.ShowSection(section.Value);
        }
    }

    public void RequestFirstRunRestart() => RestartFirstRunRequested?.Invoke(this, EventArgs.Empty);

    private void OnWindowPlacementChanged(object? sender, EventArgs e)
    {
        if (!_loaded || _closing || WindowState == WindowState.Minimized)
        {
            return;
        }

        RestartTimer(_windowSaveTimer);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _lastVisibleWindowState;
            return;
        }

        _lastVisibleWindowState = WindowState;
        OnWindowPlacementChanged(sender, e);
    }

    // Setup has already committed the replacement profile. Do not overwrite it
    // with the outgoing window's settings or stop the shared monitor later.
    internal void CloseForReplacement()
    {
        _closeApproved = true;
        Close();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeApproved) return;
        e.Cancel = true;
        if (_closing) return;

        _closing = true;
        IsEnabled = false;
        if (_settingsWindow is not null) _settingsWindow.IsEnabled = false;
        _avatarSaveTimer.Stop();
        _windowSaveTimer.Stop();
        // Always leave the first Closing event before invoking Close again.
        await Dispatcher.Yield();
        while (true)
        {
            var placement = WindowPlacementController.Capture(this);
            if (await _viewModel.SaveAllAsync(placement))
            {
                if (!_viewModel.HasUnsavedChanges && placement == WindowPlacementController.Capture(this))
                    break;
                continue;
            }

            if (!ConfirmRetry()) break;
        }

        _closeApproved = true;
        Close();
    }

    internal Func<bool> ConfirmRetry { get; init; } = () => MessageBox.Show(
        "設定を保存できませんでした。もう一度保存しますか？\n\n「いいえ」を選ぶと、今回の変更を保存せず終了します。",
        "vTool", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private void OnClosed(object? sender, EventArgs e)
    {
        CompositionTarget.Rendering -= RenderFrame;
        _avatarSaveTimer.Stop();
        _windowSaveTimer.Stop();
        _settingsWindow?.Close();
        _renderer?.Dispose();
        _hotkeys?.Dispose();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.ExpressionHotkeysChanged -= OnExpressionHotkeysChanged;
        _viewModel.Dispose();
    }

    private void OnExpressionHotkeysChanged(object? sender, EventArgs e) => RebuildHotkeys();

    private void RebuildHotkeys()
    {
        if (_hotkeys is not null)
        {
            _viewModel.SetHotkeyRegistrationFailures(
                _hotkeys.Rebuild(_viewModel.HotkeyRegistrations));
        }
    }

    internal void SuspendHotkeysForCapture() => _hotkeys?.Rebuild([]);

    internal void ResumeHotkeysAfterCapture() => RebuildHotkeys();

    private void ShowFallbackImage()
    {
        FallbackImage.Source = _viewModel.CharacterImage;
        FallbackImage.Visibility = Visibility.Visible;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CharacterOutputViewModel.CharacterImage))
        {
            return;
        }

        try
        {
            if (_renderer is null)
            {
                ShowFallbackImage();
                return;
            }

            _renderer.UpdateAvatarImage(_viewModel.CharacterImage);
            _frames.Invalidate();
            // Mouth and expression textures can arrive between WPF render ticks.
            if (_loaded) PresentCurrentState();
            if (FallbackImage.Source is not null)
            {
                FallbackImage.Visibility = Visibility.Collapsed;
                FallbackImage.Source = null;
            }
        }
        catch (Exception exception)
        {
            _viewModel.LogRendererFailure(exception);
            ShowFallbackImage();
        }
    }

    private async Task WriteAlphaDiagnosticsAsync(string path)
    {
        await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
        var renderer = _renderer;
        if (renderer is null)
        {
            await File.WriteAllTextAsync(
                path,
                JsonSerializer.Serialize(new { passed = false, error = "rendererUnavailable" })).ConfigureAwait(true);
            Close();
            return;
        }

        var transparent = _viewModel.CreateRenderState() with
        {
            BackgroundMode = VTool.Core.Models.BackgroundMode.Transparent,
        };
        renderer.Render(transparent);
        renderer.Render(transparent);
        renderer.Render(transparent);
        var inspection = renderer.InspectAlpha();
        var result = new
        {
            passed = inspection?.Passed == true && renderer.FrameCount > 10,
            backgroundAlpha = inspection?.BackgroundAlpha,
            characterAlpha = inspection?.CharacterAlpha,
            frameCount = renderer.FrameCount,
            rendererError = renderer.LastError,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(
            path,
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(true);
        Close();
    }

    private async Task SaveAvatarAsync() =>
        await _viewModel.SaveAvatarAsync().ConfigureAwait(true);

    private async Task SaveWindowAsync() =>
        await _viewModel.SaveWindowPlacementAsync(
            WindowPlacementController.Capture(this)).ConfigureAwait(true);

    private static DispatcherTimer CreateDebounceTimer(TimeSpan interval, Func<Task> action)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            await action().ConfigureAwait(true);
        };
        return timer;
    }

    private static void RestartTimer(DispatcherTimer timer)
    {
        timer.Stop();
        timer.Start();
    }
}
