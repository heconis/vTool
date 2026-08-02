using System.Numerics;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using VTool.App.Rendering;
using VTool.App.Services;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;

namespace VTool.App.ViewModels;

public sealed class CharacterOutputViewModel : ObservableObject, IDisposable
{
    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly ApplicationSettingsRepository _applicationSettingsRepository;
    private readonly ProfileRepository _profileRepository;
    private readonly RollingFileLogger _logger;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly bool _reducedMotion;
    private CharacterProfile _profile;
    private ApplicationSettings _applicationSettings;
    private AvatarPlacement _avatar;
    private double _audioLevel;
    private double _reactionBrightness = 0.72;
    private double _reactionOffsetY;
    private long _profileRevision;
    private long _savedProfileRevision;
    private long _settingsRevision;
    private long _savedSettingsRevision;
    private bool _profileSaveFailed;
    private bool _settingsSaveFailed;
    private bool _disposed;

    public CharacterOutputViewModel(
        CharacterProfile profile,
        ApplicationSettings applicationSettings,
        string normalImagePath,
        IAudioInputMonitor audioInputMonitor,
        ApplicationSettingsRepository applicationSettingsRepository,
        ProfileRepository profileRepository,
        RollingFileLogger logger)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _applicationSettings = applicationSettings ?? throw new ArgumentNullException(nameof(applicationSettings));
        _audioInputMonitor = audioInputMonitor ?? throw new ArgumentNullException(nameof(audioInputMonitor));
        _applicationSettingsRepository = applicationSettingsRepository
            ?? throw new ArgumentNullException(nameof(applicationSettingsRepository));
        _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _avatar = profile.Display.Avatar;
        _reducedMotion = profile.Motion.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        CharacterImage = BitmapLoader.Load(normalImagePath);
        _audioInputMonitor.LevelChanged += OnAudioLevelChanged;
    }

    public BitmapSource CharacterImage { get; }

    public WindowPlacement InitialWindowPlacement => _applicationSettings.OutputWindow;

    public AvatarPlacement Avatar => _avatar;

    public bool HasUnsavedChanges => _profileSaveFailed
        || _settingsSaveFailed
        || _profileRevision != _savedProfileRevision
        || _settingsRevision != _savedSettingsRevision;

    public bool IsTransparentBackground
    {
        get => _profile.Display.BackgroundMode == BackgroundMode.Transparent;
        set
        {
            var mode = value ? BackgroundMode.Transparent : BackgroundMode.Solid;
            if (_profile.Display.BackgroundMode == mode)
            {
                return;
            }

            _profile = _profile with
            {
                Display = _profile.Display with { BackgroundMode = mode },
            };
            MarkProfileChanged();
            OnPropertyChanged();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public bool IsAvatarLocked
    {
        get => _avatar.Locked;
        set
        {
            if (_avatar.Locked == value)
            {
                return;
            }

            UpdateAvatar(_avatar with { Locked = value });
            OnPropertyChanged();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public void StartAudio()
    {
        var microphone = _profile.Audio.Microphone;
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

    internal void LogRendererFailure(Exception exception) =>
        _logger.Error("output.rendererFailed", "Direct3D output is unavailable; using WPF fallback.", exception);

    internal CharacterRenderState CreateRenderState()
    {
        var background = ParseColor(_profile.Display.BackgroundColor);
        return new CharacterRenderState(
            (float)_avatar.Scale,
            (float)_avatar.OffsetX,
            (float)_avatar.OffsetY,
            (float)_reactionBrightness,
            (float)(_reactionOffsetY / 720d),
            _profile.Display.BackgroundMode,
            background);
    }

    public void MoveAvatar(double normalizedX, double normalizedY)
    {
        if (_avatar.Locked)
        {
            return;
        }

        var next = OutputInteractionCalculator.Move(_avatar, normalizedX, normalizedY);
        UpdateAvatar(next);
    }

    public void ScaleAvatar(double wheelNotches)
    {
        if (_avatar.Locked)
        {
            return;
        }

        UpdateAvatar(OutputInteractionCalculator.Scale(_avatar, wheelNotches));
    }

    public void ResetAvatarPlacement()
    {
        UpdateAvatar(new AvatarPlacement { Locked = _avatar.Locked });
        _ = SaveProfileCoreAsync(CancellationToken.None);
    }

    public Task<bool> SaveAvatarAsync(CancellationToken cancellationToken = default) =>
        SaveProfileCoreAsync(cancellationToken);

    public async Task<bool> SaveWindowPlacementAsync(
        WindowPlacement placement,
        CancellationToken cancellationToken = default)
    {
        if (placement != _applicationSettings.OutputWindow)
        {
            _applicationSettings = _applicationSettings with { OutputWindow = placement };
            _settingsRevision++;
        }

        return await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
    }

    public async Task<bool> SaveAllAsync(
        WindowPlacement placement,
        CancellationToken cancellationToken = default)
    {
        var profileSaved = await SaveProfileCoreAsync(cancellationToken).ConfigureAwait(true);
        var settingsSaved = await SaveWindowPlacementAsync(placement, cancellationToken).ConfigureAwait(true);
        return profileSaved && settingsSaved;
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

    private void UpdateAvatar(AvatarPlacement next)
    {
        if (next == _avatar)
        {
            return;
        }

        _avatar = next;
        MarkProfileChanged();
        OnPropertyChanged(nameof(Avatar));
    }

    private async Task<bool> SaveProfileCoreAsync(CancellationToken cancellationToken)
    {
        await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_profileRevision == _savedProfileRevision)
            {
                return !_profileSaveFailed;
            }

            var revision = _profileRevision;
            var now = DateTimeOffset.UtcNow;
            var updated = _profile with
            {
                UpdatedAtUtc = now,
                Display = _profile.Display with { Avatar = _avatar },
            };
            await _profileRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(true);
            if (_profileRevision == revision)
            {
                _profile = updated;
            }

            _savedProfileRevision = revision;
            _profileSaveFailed = false;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            return true;
        }
        catch (Exception exception)
        {
            _profileSaveFailed = true;
            _logger.Error("output.profileSaveFailed", "Could not save avatar placement.", exception);
            OnPropertyChanged(nameof(HasUnsavedChanges));
            return false;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private async Task<bool> SaveSettingsCoreAsync(CancellationToken cancellationToken)
    {
        await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (_settingsRevision == _savedSettingsRevision)
            {
                return !_settingsSaveFailed;
            }

            var revision = _settingsRevision;
            await _applicationSettingsRepository.SaveAsync(
                _applicationSettings,
                cancellationToken).ConfigureAwait(true);
            _savedSettingsRevision = revision;
            _settingsSaveFailed = false;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            return true;
        }
        catch (Exception exception)
        {
            _settingsSaveFailed = true;
            _logger.Error("output.windowSaveFailed", "Could not save output window placement.", exception);
            OnPropertyChanged(nameof(HasUnsavedChanges));
            return false;
        }
        finally
        {
            _saveGate.Release();
        }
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
            _reactionBrightness = _profile.Motion.BrightnessEnabled ? reaction.Brightness : 1;
            _reactionOffsetY = _profile.Motion.JumpEnabled ? reaction.OffsetY : 0;
        });
    }

    private void MarkProfileChanged()
    {
        _profileRevision++;
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    private static Vector4 ParseColor(string value)
    {
        if (value.Length != 9 || value[0] != '#')
        {
            return new Vector4(0.918f, 0.961f, 1, 1);
        }

        return new Vector4(
            byte.Parse(value.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f,
            byte.Parse(value.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f,
            byte.Parse(value.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f,
            byte.Parse(value.AsSpan(7, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f);
    }
}
