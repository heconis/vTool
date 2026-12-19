using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Numerics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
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

    public UpdateViewModel Updates { get; }

    private readonly AudioInputSession _audio;
    private readonly SettingsSaveCoordinator _saves;
    private readonly RollingFileLogger _logger;
    private readonly AppDataPaths _paths;
    private readonly ManagedImageImporter _imageImporter;

    private readonly bool _reducedMotion;
    private readonly Stopwatch _animationClock = Stopwatch.StartNew();
    private readonly ExpressionImageCache _images;
    private readonly HashSet<string> _hotkeyRegistrationFailures = new(StringComparer.Ordinal);

    private double _audioLevel;
    private double _reactionBrightness = 0.72;
    private double _reactionOffsetY;

    private string? _operationError;
    private BitmapSource _characterImage;
    private string _imageFileName;
    private AudioInputDevice? _selectedMicrophone;
    private AudioInputDevice? _selectedPlaybackDevice;
    private ApplicationAudioSource? _selectedApplicationAudioSource;
    private int _audioModeIndex;
    private bool _isSwitchingAudio;
    private bool _isApplicationSourceAvailable;
    private string _voiceStatus = "待機中";
    private bool _suppressMicrophoneSelection;
    private bool _suppressAudioSelection;
    private bool _suppressExpressionSelection;
    private CharacterExpression? _selectedExpression;
    private MouthPose _mouthPose;
    private bool _isBlinking;
    private double _breathingOffsetY;
    private readonly CalibrationSamples _samples = new();
    private CancellationTokenSource? _calibrationCancellation;

    private bool _isCalibratingThresholds;
    private string _thresholdCalibrationStatus = "必要なときだけ自動調整できます";
    private bool _disposed;

    public CharacterOutputViewModel(
        CharacterProfile profile,
        ApplicationSettings applicationSettings,
        string normalImagePath,
        IAudioInputMonitor audioInputMonitor,
        IApplicationSettingsRepository applicationSettingsRepository,
        IProfileRepository profileRepository,
        AppDataPaths paths,
        ManagedImageImporter imageImporter,
        IApplicationUpdateService updateService,
        RollingFileLogger logger)
    {
        _saves = new SettingsSaveCoordinator(profile, applicationSettings, profileRepository, applicationSettingsRepository, logger);
        _saves.StateChanged += NotifySaveStateChanged;
        ArgumentNullException.ThrowIfNull(audioInputMonitor);

        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _imageImporter = imageImporter ?? throw new ArgumentNullException(nameof(imageImporter));

        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _reducedMotion = profile.Motion.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        _reactionBrightness = profile.Motion.BrightnessEnabled
            ? AvatarReactionCalculator.Calculate(0, _reducedMotion).Brightness
            : 1;
        _characterImage = BitmapLoader.Load(normalImagePath);
        _images = new ExpressionImageCache(profile, paths, logger, normalImagePath, _characterImage);
        _imageFileName = ExpressionImageCache.FindNormalAsset(profile)?.OriginalFileName ?? Path.GetFileName(normalImagePath);
        _audioModeIndex = ToAudioModeIndex(profile.Audio.Mode);
        RefreshExpressions();
        RefreshHotkeyBindings();
        UpdateResolvedImage();
        Updates = new UpdateViewModel(_saves, updateService, logger);
        _audio = new AudioInputSession(audioInputMonitor, OnAudioLevelChanged, OnApplicationAvailabilityChanged);
    }

    public BitmapSource CharacterImage
    {
        get => _characterImage;
        private set => SetProperty(ref _characterImage, value);
    }

    public BitmapSource? NormalExpressionImage => GetAssignedImage(ExpressionImageRole.Normal);

    public BitmapSource? SpeakingExpressionImage =>
        GetAssignedImage(ExpressionImageRole.MouthStandard) ?? NormalExpressionImage;

    public bool HasSpeakingExpressionImage => SpeakingExpressionImage is not null;

    public bool AreBasicExpressionImagesShared =>
        _selectedExpression?.Images.Normal is { } normal
        && (_selectedExpression.Images.MouthStandard is null
            || _selectedExpression.Images.MouthStandard == normal);

    public string SpeakingExpressionHelpText => AreBasicExpressionImagesShared
        ? "口とじと同じ画像を使用中"
        : "話しているときの基本画像";

    public string SpeakingExpressionButtonText => HasSpeakingExpressionImage ? "変更" : "画像を追加";

    public BitmapSource? EyesClosedIdleExpressionImage => GetAssignedImage(ExpressionImageRole.EyesClosedIdle);

    public BitmapSource? EyesClosedSpeakingExpressionImage => GetAssignedImage(ExpressionImageRole.EyesClosedSpeaking);

    public BitmapSource? MouthSmallExpressionImage => GetAssignedImage(ExpressionImageRole.MouthSmall);

    public BitmapSource? MouthLargeExpressionImage => GetAssignedImage(ExpressionImageRole.MouthLarge);

    public string ImageFileName
    {
        get => _imageFileName;
        private set => SetProperty(ref _imageFileName, value);
    }

    public ObservableCollection<AudioInputDevice> Microphones { get; } = [];

    public ObservableCollection<AudioInputDevice> PlaybackDevices { get; } = [];

    public ObservableCollection<ApplicationAudioSource> ApplicationAudioSources { get; } = [];

    public ObservableCollection<CharacterExpression> Expressions { get; } = [];

    public ObservableCollection<HotkeyBindingItem> HotkeyBindings { get; } = [];

    public CharacterExpression? SelectedExpression
    {
        get => _selectedExpression;
        set
        {
            if (!SetProperty(ref _selectedExpression, value)
                || value is null
                || _suppressExpressionSelection
                || value.ExpressionId == _saves.Profile.ActiveExpressionId)
            {
                return;
            }

            _saves.Profile = ExpressionEditor.Select(_saves.Profile, value.ExpressionId);
            NotifyExpressionDetailsChanged();
            UpdateResolvedImage();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public bool CanDeleteExpression => Expressions.Count > 1;

    internal IEnumerable<HotkeyRegistration> HotkeyRegistrations =>
        _saves.Profile.Expressions
            .Where(item => item.Hotkey is not null)
            .Select(item => new HotkeyRegistration(
                HotkeyTarget.ForExpression(item.ExpressionId),
                item.Hotkey!))
            .Concat(_saves.Profile.OpenSettingsHotkey is null
                ? []
                : [new HotkeyRegistration(HotkeyTarget.ForSettings(), _saves.Profile.OpenSettingsHotkey)]);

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

    public AudioInputDevice? SelectedPlaybackDevice
    {
        get => _selectedPlaybackDevice;
        set
        {
            if (!SetProperty(ref _selectedPlaybackDevice, value) || _suppressAudioSelection)
            {
                return;
            }

            _ = ChangePlaybackDeviceAsync(value);
        }
    }

    public ApplicationAudioSource? SelectedApplicationAudioSource
    {
        get => _selectedApplicationAudioSource;
        set
        {
            if (!SetProperty(ref _selectedApplicationAudioSource, value) || _suppressAudioSelection)
            {
                return;
            }

            _ = ChangeApplicationAudioSourceAsync(value);
        }
    }

    public int AudioModeIndex
    {
        get => _audioModeIndex;
        set
        {
            if (!SetProperty(ref _audioModeIndex, value) || _suppressAudioSelection)
            {
                return;
            }

            OnPropertyChanged(nameof(IsMicrophoneMode));
            OnPropertyChanged(nameof(IsLoopbackMode));
            OnPropertyChanged(nameof(IsApplicationMode));
            OnPropertyChanged(nameof(AudioInputHeading));
            OnPropertyChanged(nameof(AudioInputDescription));
            var mode = value switch
            {
                1 => AudioMode.Loopback,
                2 => AudioMode.Application,
                _ => AudioMode.Microphone,
            };
            if (mode == AudioMode.Application && SelectedApplicationAudioSource is null)
            {
                VoiceStatus = "音に反応させるアプリを選んでください";
                return;
            }

            _ = ChangeAudioModeAsync(mode);
        }
    }

    public bool IsMicrophoneMode => AudioModeIndex == 0;

    public bool IsLoopbackMode => AudioModeIndex == 1;

    public bool IsApplicationMode => AudioModeIndex == 2;

    public string AudioInputHeading => IsMicrophoneMode
        ? "マイク"
        : IsLoopbackMode ? "PC全体の音" : "アプリの音";

    public string AudioInputDescription => IsMicrophoneMode
        ? "マイクの声に反応します（推奨）"
        : IsLoopbackMode
            ? "PCで再生される音に反応します"
            : "選んだアプリで再生される音に反応します";

    public bool IsSwitchingAudio
    {
        get => _isSwitchingAudio;
        private set => SetProperty(ref _isSwitchingAudio, value);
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

    public double PreviewDimOpacity => 1d - _reactionBrightness;

    public double PreviewOffsetY => _reactionOffsetY + _breathingOffsetY;

    public double SpeechThresholdPercent
    {
        get => _saves.Profile.Audio.Thresholds.Small * 100;
        set => SetManualThresholds(small: value / 100, standard: null, large: null);
    }

    public double StandardThresholdPercent
    {
        get => _saves.Profile.Audio.Thresholds.Standard * 100;
        set => SetManualThresholds(small: null, standard: value / 100, large: null);
    }

    public double LargeThresholdPercent
    {
        get => _saves.Profile.Audio.Thresholds.Large * 100;
        set => SetManualThresholds(small: null, standard: null, large: value / 100);
    }

    public bool HasDetailedMouthThresholds => _selectedExpression is not null
        && (_selectedExpression.Images.MouthSmall is not null
            || _selectedExpression.Images.MouthLarge is not null);

    public bool IsCalibratingThresholds
    {
        get => _isCalibratingThresholds;
        private set => SetProperty(ref _isCalibratingThresholds, value);
    }

    public string ThresholdCalibrationStatus
    {
        get => _thresholdCalibrationStatus;
        private set => SetProperty(ref _thresholdCalibrationStatus, value);
    }

    public string ThresholdModeText => _saves.Profile.Audio.AutomaticThreshold
        ? "自動調整した値を使用中"
        : "手動で設定した値を使用中";

    public bool IsSaving => _saves.IsSaving;

    public bool HasSaveError => _saves.HasSaveError;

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

    public WindowPlacement InitialWindowPlacement => _saves.Settings.OutputWindow;

    public SettingsSection InitialSettingsSection => _saves.Settings.SettingsWindow.LastSection;

    public AvatarPlacement Avatar => _saves.Profile.Display.Avatar;

    public bool HasUnsavedChanges => _saves.HasUnsavedChanges;

    public bool IsTransparentBackground
    {
        get => _saves.Profile.Display.BackgroundMode == BackgroundMode.Transparent;
        set
        {
            var mode = value ? BackgroundMode.Transparent : BackgroundMode.Solid;
            if (_saves.Profile.Display.BackgroundMode == mode)
            {
                return;
            }

            _saves.Profile = _saves.Profile with
            {
                Display = _saves.Profile.Display with { BackgroundMode = mode },
            };
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public string BackgroundColor => _saves.Profile.Display.BackgroundColor;

    public bool IsBrightnessEnabled
    {
        get => _saves.Profile.Motion.BrightnessEnabled;
        set
        {
            if (_saves.Profile.Motion.BrightnessEnabled == value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { BrightnessEnabled = value } };
            _reactionBrightness = value
                ? AvatarReactionCalculator.Calculate(AudioLevel, _reducedMotion).Brightness
                : 1;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PreviewDimOpacity));
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public bool IsJumpEnabled
    {
        get => _saves.Profile.Motion.JumpEnabled;
        set
        {
            if (_saves.Profile.Motion.JumpEnabled == value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { JumpEnabled = value } };
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public bool IsBlinkEnabled
    {
        get => _saves.Profile.Motion.BlinkEnabled;
        set
        {
            if (_saves.Profile.Motion.BlinkEnabled == value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { BlinkEnabled = value } };
            OnPropertyChanged();
            UpdateResolvedImage();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public bool IsBreathingEnabled
    {
        get => _saves.Profile.Motion.BreathingEnabled;
        set
        {
            if (_saves.Profile.Motion.BreathingEnabled == value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { BreathingEnabled = value } };
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public int BlinkFrequencyIndex
    {
        get => (int)_saves.Profile.Motion.BlinkFrequency;
        set
        {
            if (!Enum.IsDefined(typeof(Frequency), value)
                || _saves.Profile.Motion.BlinkFrequency == (Frequency)value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { BlinkFrequency = (Frequency)value } };
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public int BreathingStrengthIndex
    {
        get => (int)_saves.Profile.Motion.BreathingStrength;
        set
        {
            if (!Enum.IsDefined(typeof(Strength), value)
                || _saves.Profile.Motion.BreathingStrength == (Strength)value)
            {
                return;
            }

            _saves.Profile = _saves.Profile with { Motion = _saves.Profile.Motion with { BreathingStrength = (Strength)value } };
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public bool IsAvatarLocked
    {
        get => Avatar.Locked;
        set
        {
            if (Avatar.Locked == value)
            {
                return;
            }

            UpdateAvatar(Avatar with { Locked = value });
            OnPropertyChanged();
            _ = _saves.SaveProfileAsync(CancellationToken.None);
        }
    }

    public void StartAudio()
    {
        try
        {
            StartConfiguredAudio(_saves.Profile);
        }
        catch (Exception exception)
        {
            _logger.Error("output.audioStartFailed", "Output started without audio reaction.", exception);
        }
    }

    public void RefreshMicrophones() => RefreshAudioInputs();

    public void RefreshAudioInputs()
    {
        try
        {
            var (microphones, playbackDevices, applicationSources) = _audio.Enumerate(_saves.Profile.Audio);
            var selectedMicrophone = AudioInputSession.ResolveSelectedEndpoint(microphones, _saves.Profile.Audio.Microphone);
            var selectedPlayback = AudioInputSession.ResolveSelectedEndpoint(playbackDevices, _saves.Profile.Audio.Loopback);
            var selectedApplication = AudioInputSession.ResolveSelectedApplication(applicationSources, _saves.Profile.Audio.Application);
            _suppressMicrophoneSelection = true;
            _suppressAudioSelection = true;
            Microphones.Clear();
            foreach (var device in microphones)
            {
                Microphones.Add(device);
            }

            PlaybackDevices.Clear();
            foreach (var device in playbackDevices)
            {
                PlaybackDevices.Add(device);
            }

            ApplicationAudioSources.Clear();
            foreach (var source in applicationSources)
            {
                ApplicationAudioSources.Add(source);
            }

            SelectedMicrophone = selectedMicrophone;
            SelectedPlaybackDevice = selectedPlayback;
            SelectedApplicationAudioSource = selectedApplication;
            AudioModeIndex = ToAudioModeIndex(_saves.Profile.Audio.Mode);
            _suppressMicrophoneSelection = false;
            _suppressAudioSelection = false;
            OperationError = IsMicrophoneMode && microphones.Count == 0
                ? "利用できるマイクが見つかりません。"
                : IsLoopbackMode && playbackDevices.Count == 0
                    ? "利用できる再生デバイスが見つかりません。"
                    : IsApplicationMode && applicationSources.Count == 0
                        ? "音声を再生しているアプリが見つかりません。"
                    : null;
        }
        catch (Exception exception)
        {
            _suppressMicrophoneSelection = false;
            _suppressAudioSelection = false;
            OperationError = "音声デバイスを確認できませんでした。Windowsの設定を確認してください。";
            _logger.Error("settings.audioEnumerationFailed", "Could not enumerate audio devices.", exception);
        }
    }

    public async Task CalibrateThresholdsAsync(CancellationToken cancellationToken = default)
    {
        if (IsCalibratingThresholds)
        {
            return;
        }

        _calibrationCancellation?.Cancel();
        _calibrationCancellation?.Dispose();
        _calibrationCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _calibrationCancellation.Token;
        IsCalibratingThresholds = true;
        try
        {
            _samples.Start();

            ThresholdCalibrationStatus = IsMicrophoneMode
                ? "2秒間、話さずにお待ちください…"
                : "2秒間、対象の音を止めてお待ちください…";
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(true);
            var ambient = _samples.Take(continueRecording: true);

            ThresholdCalibrationStatus = IsMicrophoneMode
                ? "4秒間、普段どおりに話してください…"
                : "4秒間、対象の音を普段どおり再生してください…";
            await Task.Delay(TimeSpan.FromSeconds(4), token).ConfigureAwait(true);
            var voice = _samples.Take(continueRecording: false);

            if (!AudioThresholdCalibration.TryCalculate(ambient, voice, out var thresholds))
            {
                ThresholdCalibrationStatus = IsMicrophoneMode
                    ? "声を十分に検出できませんでした。もう一度お試しください"
                    : "対象の音を十分に検出できませんでした。もう一度お試しください";
                return;
            }

            _saves.Profile = AudioSettingsEditor.SetThresholds(
                _saves.Profile,
                thresholds,
                automatic: true);
            NotifyThresholdsChanged();
            await _saves.SaveProfileAsync(token).ConfigureAwait(true);
            ThresholdCalibrationStatus = "自動調整が完了しました";
        }
        catch (OperationCanceledException)
        {
            ThresholdCalibrationStatus = "自動調整を中止しました";
        }
        finally
        {
            _samples.Stop();

            IsCalibratingThresholds = false;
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
                ExpressionEditor.Add(_saves.Profile, name),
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
                ExpressionEditor.Rename(_saves.Profile, _selectedExpression.ExpressionId, name),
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
                ExpressionEditor.Delete(_saves.Profile, _selectedExpression.ExpressionId),
                cancellationToken);

    public Task<bool> MoveSelectedExpressionAsync(
        int direction,
        CancellationToken cancellationToken = default) => _selectedExpression is null
            ? Task.FromResult(false)
            : ApplyProfileUpdateAsync(
                ExpressionEditor.Move(_saves.Profile, _selectedExpression.ExpressionId, direction),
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
            var profileDirectory = _paths.GetProfileDirectory(_saves.Profile.ProfileId);
            var imported = await _imageImporter.ImportAsync(
                sourcePath,
                _paths.GetProfileAssetsDirectory(_saves.Profile.ProfileId),
                cancellationToken).ConfigureAwait(true);
            var imagePath = _paths.ResolveContainedRelativePath(profileDirectory, imported.RelativePath);
            var replacement = BitmapLoader.Load(imagePath);
            var updated = ExpressionEditor.AssignImage(
                _saves.Profile,
                _selectedExpression.ExpressionId,
                role,
                imported);
            if (!await ApplyProfileUpdateAsync(updated, cancellationToken).ConfigureAwait(true))
            {
                if (!_saves.Profile.Assets.Any(asset => asset.AssetId == imported.AssetId))
                {
                    TryDelete(imagePath);
                }
                else
                {
                    _images.Register(imported.AssetId, imagePath, replacement);
                    UpdateResolvedImage();
                }
                return false;
            }

            _images.Register(imported.AssetId, imagePath, replacement);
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
                ExpressionEditor.ClearImage(_saves.Profile, _selectedExpression.ExpressionId, role),
                cancellationToken);

    public void SetBackgroundColor(byte red, byte green, byte blue)
    {
        var color = QuickSettingsEditor.CreateOpaqueColor(red, green, blue);
        if (_saves.Profile.Display.BackgroundColor == color)
        {
            return;
        }

        _saves.Profile = _saves.Profile with { Display = _saves.Profile.Display with { BackgroundColor = color } };
        OnPropertyChanged(nameof(BackgroundColor));
        _ = _saves.SaveProfileAsync(CancellationToken.None);
    }

    public Task<bool> RetrySaveAsync(CancellationToken cancellationToken = default) =>
        _saves.SaveAllAsync(cancellationToken);

    public async Task SelectSettingsSectionAsync(
        SettingsSection section,
        CancellationToken cancellationToken = default)
    {
        if (_saves.Settings.SettingsWindow.LastSection == section)
        {
            return;
        }

        _saves.Settings = _saves.Settings with
        {
            SettingsWindow = _saves.Settings.SettingsWindow with { LastSection = section },
        };
        await _saves.SaveSettingsAsync(cancellationToken).ConfigureAwait(true);
    }

    internal void LogRendererFailure(Exception exception) =>
        _logger.Error("output.rendererFailed", "Direct3D output is unavailable; using WPF fallback.", exception);

    internal void SetHotkeyRegistrationFailures(IReadOnlyList<HotkeyRegistrationFailure> failures)
    {
        _hotkeyRegistrationFailures.Clear();
        foreach (var failure in failures)
        {
            _hotkeyRegistrationFailures.Add(GetHotkeyTargetId(failure.Target));
        }

        RefreshHotkeyBindings();
        if (failures.Count > 0)
        {
            _logger.Warning(
                "hotkey.registrationFailed",
                $"Could not register {failures.Count} requested hotkey(s).");
        }
    }

    public void SetHotkeyListening(string targetId, bool listening, string? error = null)
    {
        foreach (var item in HotkeyBindings)
        {
            var isTarget = string.Equals(item.TargetId, targetId, StringComparison.Ordinal);
            item.IsListening = listening && isTarget;
            if (isTarget)
            {
                item.ErrorText = listening ? error : null;
            }
        }
    }

    public async Task<bool> AssignHotkeyAsync(
        string targetId,
        Hotkey hotkey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = targetId == HotkeyBindingItem.SettingsTargetId
                ? HotkeyEditor.AssignOpenSettings(_saves.Profile, hotkey)
                : HotkeyEditor.AssignExpression(_saves.Profile, ParseExpressionTarget(targetId), hotkey);
            return await ApplyProfileUpdateAsync(updated, cancellationToken).ConfigureAwait(true);
        }
        catch (HotkeyConflictException exception)
        {
            SetHotkeyListening(targetId, true, $"「{exception.OwnerName}」で使用されています");
            return false;
        }
        catch (ArgumentException)
        {
            SetHotkeyListening(targetId, true, "文字や数字にはCtrl、Alt、Shift、Windowsのいずれかを組み合わせてください");
            return false;
        }
    }

    public Task<bool> ClearHotkeyAsync(
        string targetId,
        CancellationToken cancellationToken = default)
    {
        var updated = targetId == HotkeyBindingItem.SettingsTargetId
            ? HotkeyEditor.AssignOpenSettings(_saves.Profile, null)
            : HotkeyEditor.AssignExpression(_saves.Profile, ParseExpressionTarget(targetId), null);
        return ApplyProfileUpdateAsync(updated, cancellationToken);
    }

    public Task<bool> ClearAllHotkeysAsync(CancellationToken cancellationToken = default) =>
        ApplyProfileUpdateAsync(HotkeyEditor.ClearAll(_saves.Profile), cancellationToken);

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
        var renderProfile = _saves.RenderProfile;
        var renderAvatar = renderProfile.Display.Avatar;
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
        var motion = _saves.RenderProfile.Motion;
        var elapsed = _animationClock.Elapsed;
        var blinking = AvatarAnimationCalculator.IsBlinking(
            elapsed,
            motion.BlinkEnabled,
            motion.BlinkFrequency);
        var breathing = AvatarAnimationCalculator.BreathingOffset(
            elapsed,
            motion.BreathingEnabled,
            motion.BreathingStrength,
            _reducedMotion);
        if (_isBlinking != blinking)
        {
            _isBlinking = blinking;
            UpdateResolvedImage();
        }

        if (_breathingOffsetY != breathing)
        {
            _breathingOffsetY = breathing;
            OnPropertyChanged(nameof(PreviewOffsetY));
        }
    }

    public void MoveAvatar(double normalizedX, double normalizedY)
    {
        if (Avatar.Locked)
        {
            return;
        }

        var next = OutputInteractionCalculator.Move(Avatar, normalizedX, normalizedY);
        UpdateAvatar(next);
    }

    public void ScaleAvatar(double wheelNotches)
    {
        if (Avatar.Locked)
        {
            return;
        }

        UpdateAvatar(OutputInteractionCalculator.Scale(Avatar, wheelNotches));
    }

    public void ResetAvatarPlacement()
    {
        UpdateAvatar(new AvatarPlacement { Locked = Avatar.Locked });
        _ = _saves.SaveProfileAsync(CancellationToken.None);
    }

    public Task<bool> SaveAvatarAsync(CancellationToken cancellationToken = default) =>
        _saves.SaveProfileAsync(cancellationToken);

    public Task<bool> SaveWindowPlacementAsync(
        WindowPlacement placement,
        CancellationToken cancellationToken = default)
    {
        UpdateWindowPlacement(placement);
        return _saves.SaveSettingsAsync(cancellationToken);
    }

    private void UpdateWindowPlacement(WindowPlacement placement)
    {
        if (placement != _saves.Settings.OutputWindow)
        {
            _saves.Settings = _saves.Settings with { OutputWindow = placement };
        }
    }

    public Task<bool> SaveAllAsync(
        WindowPlacement placement,
        CancellationToken cancellationToken = default)
    {
        UpdateWindowPlacement(placement);
        return RetrySaveAsync(cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _saves.StateChanged -= NotifySaveStateChanged;
        _calibrationCancellation?.Cancel();
        _calibrationCancellation?.Dispose();
        Updates.Dispose();
        _audio.Dispose();
    }

    private void UpdateAvatar(AvatarPlacement next)
    {
        if (next == Avatar)
        {
            return;
        }

        _saves.Profile = _saves.Profile with { Display = _saves.Profile.Display with { Avatar = next } };
        OnPropertyChanged(nameof(Avatar));
    }

    private void OnAudioLevelChanged(object? sender, double level)
    {
        _samples.Record(level);
        _ = Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed)
            {
                return;
            }

            AudioLevel = AvatarReactionCalculator.SmoothLevel(AudioLevel, level);
            var reaction = AvatarReactionCalculator.Calculate(AudioLevel, _reducedMotion);
            var motion = _saves.RenderProfile.Motion;
            var previousBrightness = _reactionBrightness;
            var previousOffset = _reactionOffsetY;
            _reactionBrightness = motion.BrightnessEnabled ? reaction.Brightness : 1;
            _reactionOffsetY = motion.JumpEnabled ? reaction.OffsetY : 0;
            if (!IsSwitchingAudio)
            {
                VoiceStatus = _saves.Profile.Audio.Mode switch
                {
                    AudioMode.Loopback => reaction.VoiceDetected
                        ? "音を検出しました"
                        : "PCで音を再生して確認してください",
                    AudioMode.Application when !_isApplicationSourceAvailable =>
                        $"{SelectedApplicationDisplayName}が終了しています",
                    AudioMode.Application => reaction.VoiceDetected
                            ? $"{SelectedApplicationDisplayName}の音を検出しました"
                            : $"{SelectedApplicationDisplayName}で音を再生して確認してください",
                    _ => reaction.VoiceDetected ? "声を検出しました" : "待機中",
                };
            }
            var pose = VoicePoseClassifier.Classify(AudioLevel, _saves.Profile.Audio.Thresholds, _mouthPose);
            if (_mouthPose != pose)
            {
                _mouthPose = pose;
                OnPropertyChanged(nameof(CurrentMouthText));
                UpdateResolvedImage();
            }
            if (_reactionBrightness != previousBrightness) OnPropertyChanged(nameof(PreviewDimOpacity));
            if (_reactionOffsetY != previousOffset) OnPropertyChanged(nameof(PreviewOffsetY));
        });
    }

    private void OnApplicationAvailabilityChanged(object? sender, bool isAvailable)
    {
        _ = Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed || _saves.Profile.Audio.Mode != AudioMode.Application || IsSwitchingAudio)
            {
                return;
            }

            _isApplicationSourceAvailable = isAvailable;
            VoiceStatus = isAvailable
                ? $"{SelectedApplicationDisplayName}で音を再生して確認してください"
                : $"{SelectedApplicationDisplayName}が終了しています";
        });
    }

    private string SelectedApplicationDisplayName =>
        _saves.Profile.Audio.Application.DisplayName
        ?? _saves.Profile.Audio.Application.Identity
        ?? "選んだアプリ";

    private async Task ChangeMicrophoneAsync(AudioInputDevice? microphone)
    {
        var updated = AudioSettingsEditor.SelectMicrophone(_saves.Profile, microphone);
        if (_saves.Profile.Audio.Mode == AudioMode.Microphone)
        {
            await SwitchAndSaveAudioAsync(
                updated,
                "このマイクを使用できません。別のマイクを選んでください。").ConfigureAwait(true);
            return;
        }

        await SaveInactiveAudioSelectionAsync(updated).ConfigureAwait(true);
    }

    private async Task ChangePlaybackDeviceAsync(AudioInputDevice? playbackDevice)
    {
        var updated = AudioSettingsEditor.SelectLoopback(_saves.Profile, playbackDevice);
        if (_saves.Profile.Audio.Mode == AudioMode.Loopback)
        {
            await SwitchAndSaveAudioAsync(
                updated,
                "この再生デバイスの音を取得できません。別の入力元を選んでください。").ConfigureAwait(true);
            return;
        }

        await SaveInactiveAudioSelectionAsync(updated).ConfigureAwait(true);
    }

    private async Task ChangeApplicationAudioSourceAsync(ApplicationAudioSource? source)
    {
        var updated = AudioSettingsEditor.SelectApplication(_saves.Profile, source);
        if (AudioModeIndex == 2 && source is not null)
        {
            updated = AudioSettingsEditor.SelectMode(updated, AudioMode.Application);
            await SwitchAndSaveAudioAsync(
                updated,
                "このアプリの音を取得できません。アプリで音声を再生してから再検出してください。").ConfigureAwait(true);
            return;
        }

        await SaveInactiveAudioSelectionAsync(updated).ConfigureAwait(true);
    }

    private async Task ChangeAudioModeAsync(AudioMode mode)
    {
        var updated = AudioSettingsEditor.SelectMode(_saves.Profile, mode);
        await SwitchAndSaveAudioAsync(
            updated,
            mode switch
            {
                AudioMode.Microphone => "マイク入力へ切り替えられませんでした。入力元を確認してください。",
                AudioMode.Loopback => "PC全体の音へ切り替えられませんでした。入力元を確認してください。",
                _ => "アプリの音へ切り替えられませんでした。対象アプリを確認してください。",
            }).ConfigureAwait(true);
    }

    private async Task SaveInactiveAudioSelectionAsync(CharacterProfile updated)
    {
        var previous = _saves.Profile;
        var previousRevision = _saves.ProfileRevision;
        _saves.Profile = updated;
        if (!await _saves.SaveProfileAsync(CancellationToken.None).ConfigureAwait(true))
        {
            _saves.RestoreProfileAfterFailedSave(previous, previousRevision);
            RefreshAudioSelectionState();
        }
    }

    private async Task SwitchAndSaveAudioAsync(CharacterProfile updated, string failureMessage)
    {
        var previous = _saves.Profile;
        var previousRevision = _saves.ProfileRevision;
        OperationError = null;
        IsSwitchingAudio = true;
        VoiceStatus = "入力を切り替えています…";
        try
        {
            StartConfiguredAudio(updated);
            _saves.Profile = updated;
            if (!await _saves.SaveProfileAsync(CancellationToken.None).ConfigureAwait(true))
            {
                if (_saves.RestoreProfileAfterFailedSave(previous, previousRevision))
                {
                    TryRestoreAudio(previous);
                    OperationError = "設定を保存できなかったため、直前の音声入力へ戻しました。";
                }
                return;
            }

            VoiceStatus = updated.Audio.Mode switch
            {
                AudioMode.Loopback => "PCで音を再生して確認してください",
                AudioMode.Application => "選んだアプリで音を再生して確認してください",
                _ => "待機中",
            };
        }
        catch (Exception exception)
        {
            OperationError = failureMessage;
            _logger.Error("settings.audioChangeFailed", "Could not change audio input.", exception);
        }
        finally
        {
            IsSwitchingAudio = false;
            RefreshAudioSelectionState();
        }
    }

    private void StartConfiguredAudio(CharacterProfile profile)
    {
        if (profile.Audio.Mode == AudioMode.Application) _isApplicationSourceAvailable = false;
        _audio.Start(profile.Audio);
    }

    private void TryRestoreAudio(CharacterProfile profile)
    {
        try
        {
            StartConfiguredAudio(profile);
        }
        catch (Exception exception)
        {
            _logger.Error("settings.audioRestoreFailed", "Could not restore previous audio input.", exception);
        }
    }

    private void RefreshAudioSelectionState()
    {
        _suppressMicrophoneSelection = true;
        _suppressAudioSelection = true;
        SelectedMicrophone = AudioInputSession.ResolveSelectedEndpoint(Microphones, _saves.Profile.Audio.Microphone);
        SelectedPlaybackDevice = AudioInputSession.ResolveSelectedEndpoint(PlaybackDevices, _saves.Profile.Audio.Loopback);
        SelectedApplicationAudioSource = AudioInputSession.ResolveSelectedApplication(
            ApplicationAudioSources,
            _saves.Profile.Audio.Application);
        AudioModeIndex = ToAudioModeIndex(_saves.Profile.Audio.Mode);
        _suppressMicrophoneSelection = false;
        _suppressAudioSelection = false;
        OnPropertyChanged(nameof(IsMicrophoneMode));
        OnPropertyChanged(nameof(IsLoopbackMode));
        OnPropertyChanged(nameof(IsApplicationMode));
        OnPropertyChanged(nameof(AudioInputHeading));
        OnPropertyChanged(nameof(AudioInputDescription));
    }

    private void NotifySaveStateChanged()
    {
        OnPropertyChanged(nameof(IsSaving));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(HasSaveError));
        OnPropertyChanged(nameof(SaveStatusText));
    }

    private async Task<bool> ApplyProfileUpdateAsync(
        CharacterProfile updated,
        CancellationToken cancellationToken)
    {
        var previous = _saves.Profile;
        var previousRevision = _saves.ProfileRevision;
        _saves.Profile = updated;
        if (!await _saves.SaveProfileAsync(cancellationToken).ConfigureAwait(true))
        {
            _saves.RestoreProfileAfterFailedSave(previous, previousRevision);
            OperationError = "設定を保存できませんでした。もう一度お試しください。";
            RefreshExpressions();
            UpdateResolvedImage();
            return false;
        }

        RefreshExpressions();
        UpdateResolvedImage();
        return true;
    }

    private void RefreshExpressions()
    {
        _suppressExpressionSelection = true;
        Expressions.Clear();
        foreach (var expression in _saves.Profile.Expressions.OrderBy(item => item.SortOrder))
        {
            Expressions.Add(expression);
        }

        SelectedExpression = Expressions.FirstOrDefault(item => item.ExpressionId == _saves.Profile.ActiveExpressionId)
            ?? Expressions.FirstOrDefault();
        _suppressExpressionSelection = false;
        NotifyExpressionDetailsChanged();
        RefreshHotkeyBindings();
        ExpressionHotkeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshHotkeyBindings()
    {
        var listeningTarget = HotkeyBindings.FirstOrDefault(item => item.IsListening)?.TargetId;
        var listeningError = HotkeyBindings.FirstOrDefault(item => item.IsListening)?.ErrorText;
        HotkeyBindings.Clear();
        foreach (var expression in _saves.Profile.Expressions.OrderBy(item => item.SortOrder))
        {
            var targetId = GetExpressionTargetId(expression.ExpressionId);
            HotkeyBindings.Add(new HotkeyBindingItem(
                targetId,
                expression.Name,
                expression.Hotkey,
                FormatHotkey,
                _hotkeyRegistrationFailures.Contains(targetId))
            {
                IsListening = string.Equals(targetId, listeningTarget, StringComparison.Ordinal),
                ErrorText = string.Equals(targetId, listeningTarget, StringComparison.Ordinal)
                    ? listeningError
                    : null,
            });
        }

        HotkeyBindings.Add(new HotkeyBindingItem(
            HotkeyBindingItem.SettingsTargetId,
            "設定を開く",
            _saves.Profile.OpenSettingsHotkey,
            FormatHotkey,
            _hotkeyRegistrationFailures.Contains(HotkeyBindingItem.SettingsTargetId))
        {
            IsListening = string.Equals(
                HotkeyBindingItem.SettingsTargetId,
                listeningTarget,
                StringComparison.Ordinal),
            ErrorText = string.Equals(
                HotkeyBindingItem.SettingsTargetId,
                listeningTarget,
                StringComparison.Ordinal)
                ? listeningError
                : null,
        });
    }

    private void NotifyExpressionDetailsChanged()
    {
        OnPropertyChanged(nameof(CanDeleteExpression));
        OnPropertyChanged(nameof(CurrentExpressionName));
        OnPropertyChanged(nameof(SelectedExpressionHotkeyText));
        OnPropertyChanged(nameof(NormalImageName));
        OnPropertyChanged(nameof(MouthStandardImageName));
        OnPropertyChanged(nameof(NormalExpressionImage));
        OnPropertyChanged(nameof(SpeakingExpressionImage));
        OnPropertyChanged(nameof(HasSpeakingExpressionImage));
        OnPropertyChanged(nameof(AreBasicExpressionImagesShared));
        OnPropertyChanged(nameof(SpeakingExpressionHelpText));
        OnPropertyChanged(nameof(SpeakingExpressionButtonText));
        OnPropertyChanged(nameof(EyesClosedIdleExpressionImage));
        OnPropertyChanged(nameof(EyesClosedSpeakingExpressionImage));
        OnPropertyChanged(nameof(MouthSmallExpressionImage));
        OnPropertyChanged(nameof(MouthLargeExpressionImage));
        OnPropertyChanged(nameof(HasDetailedMouthThresholds));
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
            ? _saves.Profile.Assets.FirstOrDefault(item => item.AssetId == id)?.OriginalFileName ?? "読み込めません"
            : role == ExpressionImageRole.Normal ? "未設定（基準表情で表示）" : "未設定（自動で補います）";
    }

    private void SetManualThresholds(double? small, double? standard, double? large)
    {
        var current = _saves.Profile.Audio.Thresholds;
        var nextSmall = Math.Clamp(small ?? current.Small, 0.01, Math.Max(0.01, current.Standard - 0.01));
        var nextStandard = Math.Clamp(
            standard ?? current.Standard,
            nextSmall + 0.01,
            Math.Max(nextSmall + 0.01, current.Large - 0.01));
        var nextLarge = Math.Clamp(large ?? current.Large, nextStandard + 0.01, 1);
        var next = new AudioThresholds
        {
            Small = nextSmall,
            Standard = nextStandard,
            Large = nextLarge,
        };
        if (next == current && !_saves.Profile.Audio.AutomaticThreshold)
        {
            return;
        }

        _saves.Profile = AudioSettingsEditor.SetThresholds(_saves.Profile, next, automatic: false);
        NotifyThresholdsChanged();
        _ = _saves.SaveProfileAsync(CancellationToken.None);
    }

    private void NotifyThresholdsChanged()
    {
        OnPropertyChanged(nameof(SpeechThresholdPercent));
        OnPropertyChanged(nameof(StandardThresholdPercent));
        OnPropertyChanged(nameof(LargeThresholdPercent));
        OnPropertyChanged(nameof(ThresholdModeText));
    }

    private BitmapSource? GetAssignedImage(ExpressionImageRole role)
    {
        if (_selectedExpression is null
            || GetAssignedAssetId(_selectedExpression.Images, role) is not { } assetId)
        {
            return null;
        }

        return _images.TryGet(assetId, out var image) ? image : null;
    }

    private void UpdateResolvedImage()
    {
        var resolved = AvatarStateResolver.Resolve(
            _saves.RenderProfile,
            _mouthPose,
            _isBlinking,
            _images.Contains);
        if (resolved.AssetId is { } assetId
            && _images.TryGet(assetId, out var image)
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

    private static string FormatKey(string key)
    {
        if (key.Length == 2 && key[0] is 'd' or 'D')
        {
            return key[1].ToString();
        }

        if (HotkeyKey.TryGetVirtualKey(key, out var virtualKey))
        {
            return KeyInterop.KeyFromVirtualKey((int)virtualKey).ToString();
        }

        return key;
    }

    private static string FormatHotkey(Hotkey? hotkey) => hotkey is null
        ? "未設定"
        : string.Join(
            " + ",
            hotkey.Modifiers.Select(FormatModifier).Append(FormatKey(hotkey.Key)));

    private static string GetExpressionTargetId(ExpressionId expressionId) =>
        $"expression:{expressionId}";

    private static string GetHotkeyTargetId(HotkeyTarget target) => target.OpensSettings
        ? HotkeyBindingItem.SettingsTargetId
        : GetExpressionTargetId(target.ExpressionId!.Value);

    private static ExpressionId ParseExpressionTarget(string targetId)
    {
        const string prefix = "expression:";
        if (!targetId.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("The hotkey target is invalid.", nameof(targetId));
        }

        return ExpressionId.Parse(targetId[prefix.Length..]);
    }

    private static int ToAudioModeIndex(AudioMode mode) => mode switch
    {
        AudioMode.Loopback => 1,
        AudioMode.Application => 2,
        _ => 0,
    };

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
