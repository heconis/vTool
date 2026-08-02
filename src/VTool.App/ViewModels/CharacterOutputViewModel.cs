using System.Windows;
using System.Windows.Media.Imaging;
using VTool.App.Services;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;

namespace VTool.App.ViewModels;

public sealed class CharacterOutputViewModel : ObservableObject, IDisposable
{
    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly RollingFileLogger _logger;
    private readonly bool _reducedMotion;
    private double _audioLevel;
    private double _previewOpacity = 0.72;
    private double _previewOffsetY;
    private bool _disposed;

    public CharacterOutputViewModel(
        CharacterProfile profile,
        string normalImagePath,
        IAudioInputMonitor audioInputMonitor,
        RollingFileLogger logger)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _audioInputMonitor = audioInputMonitor ?? throw new ArgumentNullException(nameof(audioInputMonitor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reducedMotion = profile.Motion.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        CharacterImage = BitmapLoader.Load(normalImagePath);
        _audioInputMonitor.LevelChanged += OnAudioLevelChanged;
    }

    public CharacterProfile Profile { get; }

    public BitmapSource CharacterImage { get; }

    public double PreviewOpacity
    {
        get => _previewOpacity;
        private set => SetProperty(ref _previewOpacity, value);
    }

    public double PreviewOffsetY
    {
        get => _previewOffsetY;
        private set => SetProperty(ref _previewOffsetY, value);
    }

    public void StartAudio()
    {
        var microphone = Profile.Audio.Microphone;
        if (microphone.Selection == AudioEndpointSelection.NotConfigured)
        {
            return;
        }

        try
        {
            var devices = _audioInputMonitor.GetActiveCaptureDevices();
            var selected = microphone.Selection == AudioEndpointSelection.SystemDefault
                ? devices.FirstOrDefault(device => device.IsSystemDefault) ?? devices.FirstOrDefault()
                : devices.FirstOrDefault(device =>
                    string.Equals(device.EndpointId, microphone.EndpointId, StringComparison.Ordinal));
            if (selected is not null)
            {
                _audioInputMonitor.Start(selected.EndpointId);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("output.microphoneStartFailed", "Output started without microphone reaction.", exception);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _audioInputMonitor.LevelChanged -= OnAudioLevelChanged;
        _audioInputMonitor.Stop();
    }

    private void OnAudioLevelChanged(object? sender, double level)
    {
        _ = Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed)
            {
                return;
            }

            _audioLevel = level >= _audioLevel ? level : Math.Max(level, _audioLevel * 0.72);
            var reaction = AvatarReactionCalculator.Calculate(_audioLevel, _reducedMotion);
            PreviewOpacity = reaction.Brightness;
            PreviewOffsetY = reaction.OffsetY;
        });
    }
}
