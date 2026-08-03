using System.Collections.ObjectModel;
using System.Diagnostics;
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
using CharacterExpression = VTool.Core.Models.Expression;

namespace VTool.App.ViewModels;

public sealed class CharacterOutputViewModel : ObservableObject, IDisposable
{
    public event EventHandler? ExpressionHotkeysChanged;

    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly ApplicationSettingsRepository _applicationSettingsRepository;
    private readonly ProfileRepository _profileRepository;
    private readonly RollingFileLogger _logger;
    private readonly AppDataPaths _paths;
    private readonly ManagedImageImporter _imageImporter;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly bool _reducedMotion;
    private readonly Stopwatch _animationClock = Stopwatch.StartNew();
    private readonly Dictionary<AssetId, BitmapSource> _availableImages = [];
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
    private bool _suppressExpressionSelection;
    private CharacterExpression? _selectedExpression;
    private MouthPose _mouthPose;
    private bool _isBlinking;
    private double _breathingOffsetY;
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
        LoadAvailableImages();
        _imageFileName = FindNormalAsset(profile)?.OriginalFileName ?? Path.GetFileName(normalImagePath);
        RefreshExpressions();
        UpdateResolvedImage();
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

    public ObservableCollection<CharacterExpression> Expressions { get; } = [];

    public CharacterExpression? SelectedExpression
    {
        get => _selectedExpression;
        set
        {
            if (!SetProperty(ref _selectedExpression, value)
                || value is null
                || _suppressExpressionSelection
                || value.ExpressionId == _profile.ActiveExpressionId)
            {
                return;
            }

            _profile = ExpressionEditor.Select(_profile, value.ExpressionId);
            MarkProfileChanged();
            NotifyExpressionDetailsChanged();
            UpdateResolvedImage();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public bool CanDeleteExpression => Expressions.Count > 1;

    public IEnumerable<(ExpressionId ExpressionId, string Key)> DefaultExpressionHotkeys =>
        _profile.Expressions
            .Where(item => item.Hotkey is { Modifiers.Count: 1 } hotkey
                && hotkey.Modifiers[0] == HotkeyModifier.Alt)
            .Select(item => (item.ExpressionId, item.Hotkey!.Key));

    public string CurrentExpressionName => _selectedExpression?.Name ?? "通常";

    public string SelectedExpressionHotkeyText => _selectedExpression?.Hotkey is { } hotkey
        ? $"ショートカット：{string.Join(" + ", hotkey.Modifiers.Select(FormatModifier))} + {FormatKey(hotkey.Key)}"
        : "ショートカット：未設定";

    public string CurrentMouthText => _mouthPose switch
    {
        MouthPose.Silent => "現在の口：通常",
        MouthPose.Small => "現在の口：小",
        MouthPose.Standard => "現在の口：標準",
        MouthPose.Large => "現在の口：大",
        _ => "現在の口：通常",
    };

    public string NormalImageName => GetAssignedImageName(ExpressionImageRole.Normal);

    public string MouthStandardImageName => GetAssignedImageName(ExpressionImageRole.MouthStandard);

    public string EyesClosedIdleImageName => GetAssignedImageName(ExpressionImageRole.EyesClosedIdle);

    public string MouthSmallImageName => GetAssignedImageName(ExpressionImageRole.MouthSmall);

    public string MouthLargeImageName => GetAssignedImageName(ExpressionImageRole.MouthLarge);

    public string EyesClosedSpeakingImageName => GetAssignedImageName(ExpressionImageRole.EyesClosedSpeaking);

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

    public double PreviewOffsetY => _reactionOffsetY + _breathingOffsetY;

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

    public bool IsBlinkEnabled
    {
        get => _profile.Motion.BlinkEnabled;
        set
        {
            if (_profile.Motion.BlinkEnabled == value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { BlinkEnabled = value } };
            MarkProfileChanged();
            OnPropertyChanged();
            UpdateResolvedImage();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public bool IsBreathingEnabled
    {
        get => _profile.Motion.BreathingEnabled;
        set
        {
            if (_profile.Motion.BreathingEnabled == value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { BreathingEnabled = value } };
            MarkProfileChanged();
            OnPropertyChanged();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public int BlinkFrequencyIndex
    {
        get => (int)_profile.Motion.BlinkFrequency;
        set
        {
            if (!Enum.IsDefined(typeof(Frequency), value)
                || _profile.Motion.BlinkFrequency == (Frequency)value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { BlinkFrequency = (Frequency)value } };
            MarkProfileChanged();
            OnPropertyChanged();
            _ = SaveProfileCoreAsync(CancellationToken.None);
        }
    }

    public int BreathingStrengthIndex
    {
        get => (int)_profile.Motion.BreathingStrength;
        set
        {
            if (!Enum.IsDefined(typeof(Strength), value)
                || _profile.Motion.BreathingStrength == (Strength)value)
            {
                return;
            }

            _profile = _profile with { Motion = _profile.Motion with { BreathingStrength = (Strength)value } };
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

    public Task<bool> ChangeImageAsync(string sourcePath, CancellationToken cancellationToken = default) =>
        AssignExpressionImageAsync(ExpressionImageRole.Normal, sourcePath, cancellationToken);

    public async Task<bool> AddExpressionAsync(string name, CancellationToken cancellationToken = default)
    {
        try
        {
            OperationError = null;
            return await ApplyProfileUpdateAsync(
                ExpressionEditor.Add(_profile, name),
                cancellationToken).ConfigureAwait(true);
        }
        catch (ArgumentException)
        {
            OperationError = "表情名は重複しない1～30文字で入力してください。";
            return false;
        }
    }

    public async Task<bool> RenameSelectedExpressionAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        if (_selectedExpression is null)
        {
            return false;
        }

        try
        {
            OperationError = null;
            return await ApplyProfileUpdateAsync(
                ExpressionEditor.Rename(_profile, _selectedExpression.ExpressionId, name),
                cancellationToken).ConfigureAwait(true);
        }
        catch (ArgumentException)
        {
            OperationError = "表情名は重複しない1～30文字で入力してください。";
            return false;
        }
    }

    public Task<bool> DeleteSelectedExpressionAsync(CancellationToken cancellationToken = default) =>
        _selectedExpression is null || !CanDeleteExpression
            ? Task.FromResult(false)
            : ApplyProfileUpdateAsync(
                ExpressionEditor.Delete(_profile, _selectedExpression.ExpressionId),
                cancellationToken);

    public Task<bool> MoveSelectedExpressionAsync(
        int direction,
        CancellationToken cancellationToken = default) => _selectedExpression is null
            ? Task.FromResult(false)
            : ApplyProfileUpdateAsync(
                ExpressionEditor.Move(_profile, _selectedExpression.ExpressionId, direction),
                cancellationToken);

    public async Task<bool> AssignExpressionImageAsync(
        ExpressionImageRole role,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        if (_selectedExpression is null)
        {
            return false;
        }

        OperationError = null;
        try
        {
            var profileDirectory = _paths.GetProfileDirectory(_profile.ProfileId);
            var imported = await _imageImporter.ImportAsync(
                sourcePath,
                _paths.GetProfileAssetsDirectory(_profile.ProfileId),
                cancellationToken).ConfigureAwait(true);
            var imagePath = _paths.ResolveContainedRelativePath(profileDirectory, imported.RelativePath);
            var replacement = BitmapLoader.Load(imagePath);
            var updated = ExpressionEditor.AssignImage(
                _profile,
                _selectedExpression.ExpressionId,
                role,
                imported);
            if (!await ApplyProfileUpdateAsync(updated, cancellationToken).ConfigureAwait(true))
            {
                TryDelete(imagePath);
                return false;
            }

            _availableImages[imported.AssetId] = replacement;
            if (role == ExpressionImageRole.Normal)
            {
                ImageFileName = imported.OriginalFileName;
            }

            NotifyExpressionDetailsChanged();
            UpdateResolvedImage();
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
            _logger.Error("settings.imageChangeFailed", "Could not change an expression image.", exception);
            return false;
        }
    }

    public Task<bool> ClearExpressionImageAsync(
        ExpressionImageRole role,
        CancellationToken cancellationToken = default) => _selectedExpression is null
            ? Task.FromResult(false)
            : ApplyProfileUpdateAsync(
                ExpressionEditor.ClearImage(_profile, _selectedExpression.ExpressionId, role),
                cancellationToken);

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

    internal void LogHotkeyRegistrationFailures(IReadOnlyList<string> keys)
    {
        if (keys.Count > 0)
        {
            _logger.Warning("hotkey.registrationFailed", $"Could not register Alt hotkeys: {string.Join(", ", keys)}");
        }
    }

    public void SelectExpressionFromHotkey(ExpressionId expressionId)
    {
        var expression = Expressions.FirstOrDefault(item => item.ExpressionId == expressionId);
        if (expression is not null)
        {
            SelectedExpression = expression;
        }
    }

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
            (float)((_reactionOffsetY + _breathingOffsetY) / 720d),
            renderProfile.Display.BackgroundMode,
            background);
    }

    public void AdvanceAnimation()
    {
        var motion = (_profileSaveFailed ? _lastSavedProfile : _profile).Motion;
        var elapsed = _animationClock.Elapsed;
        var blinking = AvatarAnimationCalculator.IsBlinking(
            elapsed,
            motion.BlinkEnabled,
            motion.BlinkFrequency);
        _breathingOffsetY = AvatarAnimationCalculator.BreathingOffset(
            elapsed,
            motion.BreathingEnabled,
            motion.BreathingStrength,
            _reducedMotion);
        if (_isBlinking != blinking)
        {
            _isBlinking = blinking;
            UpdateResolvedImage();
        }

        OnPropertyChanged(nameof(PreviewOffsetY));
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
            var pose = VoicePoseClassifier.Classify(AudioLevel, _profile.Audio.Thresholds, _mouthPose);
            if (_mouthPose != pose)
            {
                _mouthPose = pose;
                OnPropertyChanged(nameof(CurrentMouthText));
                UpdateResolvedImage();
            }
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

    private async Task<bool> ApplyProfileUpdateAsync(
        CharacterProfile updated,
        CancellationToken cancellationToken)
    {
        var previous = _profile;
        _profile = updated;
        MarkProfileChanged();
        if (!await SaveProfileCoreAsync(cancellationToken).ConfigureAwait(true))
        {
            _profile = previous;
            _profileRevision = _savedProfileRevision;
            _profileSaveFailed = false;
            OperationError = "設定を保存できませんでした。もう一度お試しください。";
            NotifySaveStateChanged();
            RefreshExpressions();
            UpdateResolvedImage();
            return false;
        }

        RefreshExpressions();
        UpdateResolvedImage();
        return true;
    }

    private void LoadAvailableImages()
    {
        var profileDirectory = _paths.GetProfileDirectory(_profile.ProfileId);
        var knownNormal = FindNormalAsset(_profile);
        if (knownNormal is not null)
        {
            _availableImages[knownNormal.AssetId] = _characterImage;
        }

        foreach (var asset in _profile.Assets)
        {
            if (_availableImages.ContainsKey(asset.AssetId))
            {
                continue;
            }

            try
            {
                var path = _paths.ResolveContainedRelativePath(profileDirectory, asset.RelativePath);
                if (File.Exists(path))
                {
                    _availableImages[asset.AssetId] = BitmapLoader.Load(path);
                }
            }
            catch (Exception exception)
            {
                _logger.Warning("output.assetUnavailable", $"Could not load asset {asset.AssetId}: {exception.Message}");
            }
        }
    }

    private void RefreshExpressions()
    {
        _suppressExpressionSelection = true;
        Expressions.Clear();
        foreach (var expression in _profile.Expressions.OrderBy(item => item.SortOrder))
        {
            Expressions.Add(expression);
        }

        SelectedExpression = Expressions.FirstOrDefault(item => item.ExpressionId == _profile.ActiveExpressionId)
            ?? Expressions.FirstOrDefault();
        _suppressExpressionSelection = false;
        NotifyExpressionDetailsChanged();
        ExpressionHotkeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyExpressionDetailsChanged()
    {
        OnPropertyChanged(nameof(CanDeleteExpression));
        OnPropertyChanged(nameof(CurrentExpressionName));
        OnPropertyChanged(nameof(SelectedExpressionHotkeyText));
        OnPropertyChanged(nameof(NormalImageName));
        OnPropertyChanged(nameof(MouthStandardImageName));
        OnPropertyChanged(nameof(EyesClosedIdleImageName));
        OnPropertyChanged(nameof(MouthSmallImageName));
        OnPropertyChanged(nameof(MouthLargeImageName));
        OnPropertyChanged(nameof(EyesClosedSpeakingImageName));
        OnPropertyChanged(nameof(IsBlinkEnabled));
        OnPropertyChanged(nameof(IsBreathingEnabled));
        OnPropertyChanged(nameof(BlinkFrequencyIndex));
        OnPropertyChanged(nameof(BreathingStrengthIndex));
        ImageFileName = GetAssignedImageName(ExpressionImageRole.Normal);
    }

    private string GetAssignedImageName(ExpressionImageRole role)
    {
        if (_selectedExpression is null)
        {
            return "未設定";
        }

        var assetId = GetAssignedAssetId(_selectedExpression.Images, role);
        return assetId is { } id
            ? _profile.Assets.FirstOrDefault(item => item.AssetId == id)?.OriginalFileName ?? "読み込めません"
            : role == ExpressionImageRole.Normal ? "未設定（基準表情で表示）" : "未設定（自動で補います）";
    }

    private void UpdateResolvedImage()
    {
        var resolved = AvatarStateResolver.Resolve(
            _profileSaveFailed ? _lastSavedProfile : _profile,
            _mouthPose,
            _isBlinking,
            assetId => _availableImages.ContainsKey(assetId));
        if (resolved.AssetId is { } assetId
            && _availableImages.TryGetValue(assetId, out var image)
            && !ReferenceEquals(CharacterImage, image))
        {
            CharacterImage = image;
        }
    }

    private static AssetId? GetAssignedAssetId(ExpressionImages images, ExpressionImageRole role) => role switch
    {
        ExpressionImageRole.Normal => images.Normal,
        ExpressionImageRole.MouthSmall => images.MouthSmall,
        ExpressionImageRole.MouthStandard => images.MouthStandard,
        ExpressionImageRole.MouthLarge => images.MouthLarge,
        ExpressionImageRole.EyesClosedIdle => images.EyesClosedIdle,
        ExpressionImageRole.EyesClosedSpeaking => images.EyesClosedSpeaking,
        _ => null,
    };

    private static string FormatModifier(HotkeyModifier modifier) => modifier switch
    {
        HotkeyModifier.Control => "Ctrl",
        HotkeyModifier.Alt => "Alt",
        HotkeyModifier.Shift => "Shift",
        HotkeyModifier.Windows => "Windows",
        _ => modifier.ToString(),
    };

    private static string FormatKey(string key) => key.Length == 2 && key[0] is 'd' or 'D'
        ? key[1].ToString()
        : key;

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
