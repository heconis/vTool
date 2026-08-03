using System.Collections.ObjectModel;
using System.Numerics;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using VTool.App.Rendering;
using VTool.App.Services;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;

namespace VTool.App.ViewModels;

public sealed class CharacterOutputViewModel : ObservableObject, IDisposable
{
    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly ApplicationSettingsRepository _applicationSettingsRepository;
    private readonly ProfileRepository _profileRepository;
    private readonly RollingFileLogger _logger;
    private readonly AppDataPaths _paths;
    private readonly ManagedImageImporter _imageImporter;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly bool _reducedMotion;
    private CharacterProfile _profile;
    private CharacterProfile _lastSavedProfile;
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
    private bool _isSaving;
    private string? _operationError;
    private BitmapSource _characterImage;
    private string _imageFileName;
    private AudioInputDevice? _selectedMicrophone;
    private string _voiceStatus = "待機中";
    private bool _suppressMicrophoneSelection;
    private bool _disposed;

    public CharacterOutputViewModel(
        CharacterProfile profile,
        ApplicationSettings applicationSettings,
        string normalImagePath,
        IAudioInputMonitor audioInputMonitor,
        ApplicationSettingsRepository applicationSettingsRepository,
        ProfileRepository profileRepository,
        AppDataPaths paths,
        ManagedImageImporter imageImporter,
        RollingFileLogger logger)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _lastSavedProfile = profile;
        _applicationSettings = applicationSettings ?? throw new ArgumentNullException(nameof(applicationSettings));
        _audioInputMonitor = audioInputMonitor ?? throw new ArgumentNullException(nameof(audioInputMonitor));
        _applicationSettingsRepository = applicationSettingsRepository
            ?? throw new ArgumentNullException(nameof(applicationSettingsRepository));
        _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _imageImporter = imageImporter ?? throw new ArgumentNullException(nameof(imageImporter));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _avatar = profile.Display.Avatar;
        _reducedMotion = profile.Motion.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        _characterImage = BitmapLoader.Load(normalImagePath);
        _imageFileName = FindNormalAsset(profile)?.OriginalFileName ?? Path.GetFileName(normalImagePath);
        _audioInputMonitor.LevelChanged += OnAudioLevelChanged;
    }

    public BitmapSource CharacterImage
    {
        get => _characterImage;
        private set => SetProperty(ref _characterImage, value);
    }

    public string ImageFileName
    {
        get => _imageFileName;
        private set => SetProperty(ref _imageFileName, value);
    }

    public ObservableCollection<AudioInputDevice> Microphones { get; } = [];

    public AudioInputDevice? SelectedMicrophone
    {
        get => _selectedMicrophone;
        set
        {
            if (!SetProperty(ref _selectedMicrophone, value) || _suppressMicrophoneSelection)
            {
                return;
            }

            _ = ChangeMicrophoneAsync(value);
        }
    }

    public double AudioLevel
    {
        get => _audioLevel;
        private set => SetProperty(ref _audioLevel, value);
    }

    public string VoiceStatus
    {
        get => _voiceStatus;
        private set => SetProperty(ref _voiceStatus, value);
    }

    public double PreviewOpacity => _reactionBrightness;

    public double PreviewOffsetY => _reactionOffsetY;

    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (SetProperty(ref _isSaving, value))
            {
                OnPropertyChanged(nameof(SaveStatusText));
            }
        }
    }

    public bool HasSaveError => _profileSaveFailed || _settingsSaveFailed;

    public bool HasOperationError => OperationError is not null;

    public string SaveStatusText => HasSaveError
        ? "設定を保存できませんでした"
        : IsSaving ? "保存しています…" : "自動保存されています";

    public string? OperationError
    {
        get => _operationError;
        private set
        {
            if (SetProperty(ref _operationError, value))
            {
                OnPropertyChanged(nameof(HasSaveError));
                OnPropertyChanged(nameof(HasOperationError));
                OnPropertyChanged(nameof(SaveStatusText));
            }
        }
    }

    public WindowPlacement InitialWindowPlacement => _applicationSettings.OutputWindow;

    public SettingsSection InitialSettingsSection => _applicationSettings.SettingsWindow.LastSection;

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

    public string BackgroundColor => _profile.Display.BackgroundColor;

    public bool IsBrightnessEnabled
    {
        get => _profile.Motion.BrightnessEnabled;
        set
        {
            if (_profile.Motion.BrightnessEnabled == value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { BrightnessEnabled = value } };
            MarkProfileChanged();
            OnPropertyChanged();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public bool IsJumpEnabled
    {
        get => _profile.Motion.JumpEnabled;
        set
        {
            if (_profile.Motion.JumpEnabled == value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { JumpEnabled = value } };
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

    public void RefreshMicrophones()
    {
        try
        {
            var devices = _audioInputMonitor.GetActiveCaptureDevices();
            var selected = ResolveSelectedMicrophone(devices, _profile.Audio.Microphone);
            _suppressMicrophoneSelection = true;
            Microphones.Clear();
            foreach (var device in devices)
            {
                Microphones.Add(device);
            }

            SelectedMicrophone = selected;
            _suppressMicrophoneSelection = false;
            OperationError = devices.Count == 0 ? "利用できるマイクが見つかりません。" : null;
        }
        catch (Exception exception)
        {
            _suppressMicrophoneSelection = false;
            OperationError = "マイクを確認できませんでした。Windowsの設定を確認してください。";
            _logger.Error("settings.microphoneEnumerationFailed", "Could not enumerate microphones.", exception);
        }
    }

    public async Task<bool> ChangeImageAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        OperationError = null;
        ManagedAsset? imported = null;
        var previousProfile = _profile;
        try
        {
            var profileDirectory = _paths.GetProfileDirectory(_profile.ProfileId);
            imported = await _imageImporter.ImportAsync(
                sourcePath,
                _paths.GetProfileAssetsDirectory(_profile.ProfileId),
                cancellationToken).ConfigureAwait(true);
            var imagePath = _paths.ResolveContainedRelativePath(profileDirectory, imported.RelativePath);
            var replacement = BitmapLoader.Load(imagePath);
            _profile = QuickSettingsEditor.ReplaceActiveNormalImage(_profile, imported);
            MarkProfileChanged();
            if (!await SaveProfileCoreAsync(cancellationToken).ConfigureAwait(true))
            {
                _profile = previousProfile;
                _profileRevision = _savedProfileRevision;
                _profileSaveFailed = false;
                TryDelete(imagePath);
                OperationError = "画像を保存できませんでした。もう一度お試しください。";
                return false;
            }

            CharacterImage = replacement;
            ImageFileName = imported.OriginalFileName;
            return true;
        }
        catch (ImageImportException exception)
        {
            OperationError = exception.Error switch
            {
                ImageImportError.FileTooLarge or ImageImportError.DimensionsTooLarge =>
                    "この画像は大きすぎます。別の画像を選んでください。",
                _ => "この画像を読み込めませんでした。PNG、JPG、GIFを選んでください。",
            };
            _logger.Warning("settings.imageRejected", exception.Error.ToString());
            return false;
        }
        catch (Exception exception)
        {
            OperationError = "画像を変更できませんでした。もう一度お試しください。";
            _logger.Error("settings.imageChangeFailed", "Could not replace character image.", exception);
            return false;
        }
    }

    public void SetBackgroundColor(byte red, byte green, byte blue)
    {
        var color = QuickSettingsEditor.CreateOpaqueColor(red, green, blue);
        if (_profile.Display.BackgroundColor == color)
        {
            return;
        }

        _profile = _profile with { Display = _profile.Display with { BackgroundColor = color } };
        MarkProfileChanged();
        OnPropertyChanged(nameof(BackgroundColor));
        _ = SaveProfileCoreAsync(CancellationToken.None);
    }

    public Task<bool> RetrySaveAsync(CancellationToken cancellationToken = default) =>
        SaveProfileCoreAsync(cancellationToken);

    public async Task SelectSettingsSectionAsync(
        SettingsSection section,
        CancellationToken cancellationToken = default)
    {
        if (_applicationSettings.SettingsWindow.LastSection == section)
        {
            return;
        }

        _applicationSettings = _applicationSettings with
        {
            SettingsWindow = _applicationSettings.SettingsWindow with { LastSection = section },
        };
        _settingsRevision++;
        NotifySaveStateChanged();
        await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
    }

    internal void LogRendererFailure(Exception exception) =>
        _logger.Error("output.rendererFailed", "Direct3D output is unavailable; using WPF fallback.", exception);

    internal CharacterRenderState CreateRenderState()
    {
        var renderProfile = _profileSaveFailed ? _lastSavedProfile : _profile;
        var renderAvatar = _profileSaveFailed ? _lastSavedProfile.Display.Avatar : _avatar;
        var background = ParseColor(renderProfile.Display.BackgroundColor);
        return new CharacterRenderState(
            (float)renderAvatar.Scale,
            (float)renderAvatar.OffsetX,
            (float)renderAvatar.OffsetY,
            (float)_reactionBrightness,
            (float)(_reactionOffsetY / 720d),
            renderProfile.Display.BackgroundMode,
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

            IsSaving = true;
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

            _lastSavedProfile = updated;
            _savedProfileRevision = revision;
            _profileSaveFailed = false;
            NotifySaveStateChanged();
            return true;
        }
        catch (Exception exception)
        {
            _profileSaveFailed = true;
            _logger.Error("output.profileSaveFailed", "Could not save avatar placement.", exception);
            NotifySaveStateChanged();
            return false;
        }
        finally
        {
            IsSaving = false;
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

            IsSaving = true;
            var revision = _settingsRevision;
            await _applicationSettingsRepository.SaveAsync(
                _applicationSettings,
                cancellationToken).ConfigureAwait(true);
            _savedSettingsRevision = revision;
            _settingsSaveFailed = false;
            NotifySaveStateChanged();
            return true;
        }
        catch (Exception exception)
        {
            _settingsSaveFailed = true;
            _logger.Error("output.windowSaveFailed", "Could not save output window placement.", exception);
            NotifySaveStateChanged();
            return false;
        }
        finally
        {
            IsSaving = false;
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

            AudioLevel = level >= AudioLevel ? level : Math.Max(level, AudioLevel * 0.72);
            var reaction = AvatarReactionCalculator.Calculate(AudioLevel, _reducedMotion);
            var motion = (_profileSaveFailed ? _lastSavedProfile : _profile).Motion;
            _reactionBrightness = motion.BrightnessEnabled ? reaction.Brightness : 1;
            _reactionOffsetY = motion.JumpEnabled ? reaction.OffsetY : 0;
            VoiceStatus = reaction.VoiceDetected ? "声を検出しました" : "待機中";
            OnPropertyChanged(nameof(PreviewOpacity));
            OnPropertyChanged(nameof(PreviewOffsetY));
        });
    }

    private void MarkProfileChanged()
    {
        _profileRevision++;
        NotifySaveStateChanged();
    }

    private async Task ChangeMicrophoneAsync(AudioInputDevice? microphone)
    {
        OperationError = null;
        try
        {
            _audioInputMonitor.Stop();
            _profile = QuickSettingsEditor.SelectMicrophone(_profile, microphone);
            MarkProfileChanged();
            if (!await SaveProfileCoreAsync(CancellationToken.None).ConfigureAwait(true))
            {
                return;
            }

            if (microphone is not null)
            {
                _audioInputMonitor.Start(microphone.EndpointId);
            }
        }
        catch (Exception exception)
        {
            OperationError = "このマイクを使用できません。別のマイクを選んでください。";
            _logger.Error("settings.microphoneChangeFailed", "Could not change microphone.", exception);
        }
    }

    private void NotifySaveStateChanged()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(HasSaveError));
        OnPropertyChanged(nameof(SaveStatusText));
    }

    private static AudioInputDevice? ResolveSelectedMicrophone(
        IReadOnlyList<AudioInputDevice> devices,
        AudioEndpointSettings settings) => settings.Selection switch
        {
            AudioEndpointSelection.Specific => devices.FirstOrDefault(device =>
                string.Equals(device.EndpointId, settings.EndpointId, StringComparison.Ordinal)),
            AudioEndpointSelection.SystemDefault => devices.FirstOrDefault(device => device.IsSystemDefault)
                ?? devices.FirstOrDefault(),
            _ => null,
        };

    private static ManagedAsset? FindNormalAsset(CharacterProfile profile)
    {
        var expression = profile.Expressions.FirstOrDefault(item => item.ExpressionId == profile.ActiveExpressionId)
            ?? profile.Expressions.FirstOrDefault();
        return expression?.Images.Normal is { } assetId
            ? profile.Assets.FirstOrDefault(asset => asset.AssetId == assetId)
            : null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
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
