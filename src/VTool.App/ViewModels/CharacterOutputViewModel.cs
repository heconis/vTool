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

    public event EventHandler<ApplicationUpdateCheckResult>? UpdateAvailable;

    public event EventHandler? UpdateApplyRequested;

    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly ApplicationSettingsRepository _applicationSettingsRepository;
    private readonly IProfileRepository _profileRepository;
    private readonly RollingFileLogger _logger;
    private readonly AppDataPaths _paths;
    private readonly ManagedImageImporter _imageImporter;
    private readonly IApplicationUpdateService _updateService;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly bool _reducedMotion;
    private readonly Stopwatch _animationClock = Stopwatch.StartNew();
    private const int AvailableImageCacheCapacity = 8;
    private readonly Dictionary<AssetId, BitmapSource> _availableImages = [];
    private readonly Dictionary<AssetId, LinkedListNode<AssetId>> _availableImageUsageNodes = [];
    private readonly LinkedList<AssetId> _availableImageUsage = [];
    private readonly Dictionary<AssetId, string> _availableImagePaths = [];
    private readonly HashSet<string> _hotkeyRegistrationFailures = new(StringComparer.Ordinal);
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
    private readonly object _calibrationSync = new();
    private readonly List<double> _calibrationSamples = [];
    private CancellationTokenSource? _calibrationCancellation;
    private int _calibrationPhase;
    private bool _isCalibratingThresholds;
    private string _thresholdCalibrationStatus = "必要なときだけ自動調整できます";
    private bool _disposed;
    private ApplicationUpdateCheckResult? _lastUpdateCheck;
    private CancellationTokenSource? _updateCancellation;
    private bool _isCheckingForUpdates;
    private bool _isDownloadingUpdate;
    private int _updateProgress;
    private string _updateStatusText = "アップデートを確認できます";
    private string? _updateErrorDetails;

    public CharacterOutputViewModel(
        CharacterProfile profile,
        ApplicationSettings applicationSettings,
        string normalImagePath,
        IAudioInputMonitor audioInputMonitor,
        ApplicationSettingsRepository applicationSettingsRepository,
        IProfileRepository profileRepository,
        AppDataPaths paths,
        ManagedImageImporter imageImporter,
        IApplicationUpdateService updateService,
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
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _avatar = profile.Display.Avatar;
        _reducedMotion = profile.Motion.ReducedMotion || !SystemParameters.ClientAreaAnimation;
        _reactionBrightness = profile.Motion.BrightnessEnabled
            ? AvatarReactionCalculator.Calculate(0, _reducedMotion).Brightness
            : 1;
        _characterImage = BitmapLoader.Load(normalImagePath);
        IndexAvailableImages(normalImagePath);
        _imageFileName = FindNormalAsset(profile)?.OriginalFileName ?? Path.GetFileName(normalImagePath);
        _audioModeIndex = ToAudioModeIndex(profile.Audio.Mode);
        RefreshExpressions();
        RefreshHotkeyBindings();
        UpdateResolvedImage();
        _audioInputMonitor.LevelChanged += OnAudioLevelChanged;
        _audioInputMonitor.ApplicationAvailabilityChanged += OnApplicationAvailabilityChanged;
        RestorePersistedUpdateState();
    }

    public string CurrentVersionText => $"v{_updateService.CurrentVersion}";

    public string AvailableVersionText => _lastUpdateCheck?.AvailableVersion is { } version
        ? $"v{version}"
        : string.Empty;

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public string UpdateReleaseNotes => string.IsNullOrWhiteSpace(_lastUpdateCheck?.ReleaseNotes)
        ? "主な変更はGitHub Releasesで確認できます。"
        : _lastUpdateCheck.ReleaseNotes;

    public string? UpdateErrorDetails
    {
        get => _updateErrorDetails;
        private set
        {
            if (SetProperty(ref _updateErrorDetails, value))
            {
                OnPropertyChanged(nameof(HasUpdateErrorDetails));
            }
        }
    }

    public bool HasUpdateErrorDetails => !string.IsNullOrWhiteSpace(UpdateErrorDetails);

    public bool HasAvailableUpdate => _lastUpdateCheck?.Availability == ApplicationUpdateAvailability.Available;

    public bool IsCheckingForUpdates
    {
        get => _isCheckingForUpdates;
        private set
        {
            if (SetProperty(ref _isCheckingForUpdates, value))
            {
                NotifyUpdateCommandState();
            }
        }
    }

    public bool IsDownloadingUpdate
    {
        get => _isDownloadingUpdate;
        private set
        {
            if (SetProperty(ref _isDownloadingUpdate, value))
            {
                NotifyUpdateCommandState();
            }
        }
    }

    public bool IsUpdateBusy => IsCheckingForUpdates || IsDownloadingUpdate;

    public bool CanCheckForUpdates => !IsUpdateBusy;

    public bool CanInstallUpdate => HasAvailableUpdate && !IsUpdateBusy;

    public int UpdateProgress
    {
        get => _updateProgress;
        private set => SetProperty(ref _updateProgress, value);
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

    internal IEnumerable<HotkeyRegistration> HotkeyRegistrations =>
        _profile.Expressions
            .Where(item => item.Hotkey is not null)
            .Select(item => new HotkeyRegistration(
                HotkeyTarget.ForExpression(item.ExpressionId),
                item.Hotkey!))
            .Concat(_profile.OpenSettingsHotkey is null
                ? []
                : [new HotkeyRegistration(HotkeyTarget.ForSettings(), _profile.OpenSettingsHotkey)]);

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
        get => _profile.Audio.Thresholds.Small * 100;
        set => SetManualThresholds(small: value / 100, standard: null, large: null);
    }

    public double StandardThresholdPercent
    {
        get => _profile.Audio.Thresholds.Standard * 100;
        set => SetManualThresholds(small: null, standard: value / 100, large: null);
    }

    public double LargeThresholdPercent
    {
        get => _profile.Audio.Thresholds.Large * 100;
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

    public string ThresholdModeText => _profile.Audio.AutomaticThreshold
        ? "自動調整した値を使用中"
        : "手動で設定した値を使用中";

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
            _reactionBrightness = value
                ? AvatarReactionCalculator.Calculate(AudioLevel, _reducedMotion).Brightness
                : 1;
            MarkProfileChanged();
            OnPropertyChanged();
            OnPropertyChanged(nameof(PreviewDimOpacity));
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
        try
        {
            StartConfiguredAudio(_profile);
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
            var microphones = _audioInputMonitor.GetActiveCaptureDevices();
            var playbackDevices = _audioInputMonitor.GetActiveRenderDevices();
            var applicationSources = _audioInputMonitor.GetActiveApplicationAudioSources().ToList();
            var selectedMicrophone = ResolveSelectedEndpoint(microphones, _profile.Audio.Microphone);
            var selectedPlayback = ResolveSelectedEndpoint(playbackDevices, _profile.Audio.Loopback);
            var selectedApplication = ResolveSelectedApplication(applicationSources, _profile.Audio.Application);
            if (selectedApplication is not null
                && applicationSources.All(source => !string.Equals(
                    source.Identity,
                    selectedApplication.Identity,
                    StringComparison.OrdinalIgnoreCase)))
            {
                applicationSources.Insert(0, selectedApplication);
            }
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
            AudioModeIndex = ToAudioModeIndex(_profile.Audio.Mode);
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
            lock (_calibrationSync)
            {
                _calibrationSamples.Clear();
                _calibrationPhase = 1;
            }

            ThresholdCalibrationStatus = IsMicrophoneMode
                ? "2秒間、話さずにお待ちください…"
                : "2秒間、対象の音を止めてお待ちください…";
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(true);
            double[] ambient;
            lock (_calibrationSync)
            {
                ambient = _calibrationSamples.ToArray();
                _calibrationSamples.Clear();
                _calibrationPhase = 2;
            }

            ThresholdCalibrationStatus = IsMicrophoneMode
                ? "4秒間、普段どおりに話してください…"
                : "4秒間、対象の音を普段どおり再生してください…";
            await Task.Delay(TimeSpan.FromSeconds(4), token).ConfigureAwait(true);
            double[] voice;
            lock (_calibrationSync)
            {
                voice = _calibrationSamples.ToArray();
                _calibrationPhase = 0;
            }

            if (!AudioThresholdCalibration.TryCalculate(ambient, voice, out var thresholds))
            {
                ThresholdCalibrationStatus = IsMicrophoneMode
                    ? "声を十分に検出できませんでした。もう一度お試しください"
                    : "対象の音を十分に検出できませんでした。もう一度お試しください";
                return;
            }

            _profile = AudioSettingsEditor.SetThresholds(
                _profile,
                thresholds,
                automatic: true);
            MarkProfileChanged();
            NotifyThresholdsChanged();
            await SaveProfileCoreAsync(token).ConfigureAwait(true);
            ThresholdCalibrationStatus = "自動調整が完了しました";
        }
        catch (OperationCanceledException)
        {
            ThresholdCalibrationStatus = "自動調整を中止しました";
        }
        finally
        {
            lock (_calibrationSync)
            {
                _calibrationPhase = 0;
                _calibrationSamples.Clear();
            }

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
                if (!_profile.Assets.Any(asset => asset.AssetId == imported.AssetId))
                {
                    TryDelete(imagePath);
                }
                else
                {
                    _availableImagePaths[imported.AssetId] = imagePath;
                    UpdateResolvedImage();
                }
                return false;
            }

            CacheAvailableImage(imported.AssetId, replacement);
            _availableImagePaths[imported.AssetId] = imagePath;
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

    public async Task<bool> RetrySaveAsync(CancellationToken cancellationToken = default)
    {
        var profileSaved = await SaveProfileCoreAsync(cancellationToken).ConfigureAwait(true);
        var settingsSaved = await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
        return profileSaved && settingsSaved;
    }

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

    public async Task InitializeUpdatesAsync(CancellationToken cancellationToken = default)
    {
        await ReconcilePendingUpdateAsync(cancellationToken).ConfigureAwait(true);
        await CheckForUpdatesAsync(notifyWhenAvailable: true, cancellationToken).ConfigureAwait(true);
    }

    public Task CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
        CheckForUpdatesAsync(notifyWhenAvailable: false, cancellationToken);

    public async Task DownloadAndApplyUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (!CanInstallUpdate || _lastUpdateCheck?.AvailableVersion is not { } targetVersion)
        {
            return;
        }

        IsDownloadingUpdate = true;
        UpdateProgress = 0;
        UpdateErrorDetails = null;
        UpdateStatusText = "アップデートをダウンロードしています… 0%";
        _updateCancellation?.Dispose();
        _updateCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            if (!await SaveProfileCoreAsync(_updateCancellation.Token).ConfigureAwait(true)
                || !await SaveSettingsCoreAsync(_updateCancellation.Token).ConfigureAwait(true))
            {
                UpdateStatusText = "設定を保存できなかったため、アップデートを開始しませんでした";
                return;
            }

            var progress = new Progress<int>(value =>
            {
                UpdateProgress = Math.Clamp(value, 0, 100);
                UpdateStatusText = $"アップデートをダウンロードしています… {UpdateProgress}%";
            });
            await _updateService.DownloadAsync(progress, _updateCancellation.Token).ConfigureAwait(true);
            UpdateProgress = 100;
            UpdateStatusText = "再起動してアップデートします";
            _applicationSettings = _applicationSettings with
            {
                Update = _applicationSettings.Update with
                {
                    PendingTargetVersion = targetVersion,
                    LastResult = "applying",
                },
            };
            _settingsRevision++;
            if (!await SaveSettingsCoreAsync(_updateCancellation.Token).ConfigureAwait(true))
            {
                UpdateStatusText = "設定を保存できなかったため、アップデートを開始しませんでした";
                return;
            }

            _updateService.BeginApplyAndRestart();
            UpdateApplyRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            UpdateStatusText = "アップデートをキャンセルしました";
            await SaveUpdateResultAsync("cancelled", CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            UpdateStatusText = "アップデートできませんでした。現在のバージョンで動作を継続します。";
            UpdateErrorDetails = exception.Message;
            _logger.Error("update.downloadFailed", "Could not download or apply the update.", exception);
            await SaveUpdateResultAsync("download-failed", CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            IsDownloadingUpdate = false;
            _updateCancellation?.Dispose();
            _updateCancellation = null;
        }
    }

    public void CancelUpdateDownload() => _updateCancellation?.Cancel();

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
                ? HotkeyEditor.AssignOpenSettings(_profile, hotkey)
                : HotkeyEditor.AssignExpression(_profile, ParseExpressionTarget(targetId), hotkey);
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
            ? HotkeyEditor.AssignOpenSettings(_profile, null)
            : HotkeyEditor.AssignExpression(_profile, ParseExpressionTarget(targetId), null);
        return ApplyProfileUpdateAsync(updated, cancellationToken);
    }

    public Task<bool> ClearAllHotkeysAsync(CancellationToken cancellationToken = default) =>
        ApplyProfileUpdateAsync(HotkeyEditor.ClearAll(_profile), cancellationToken);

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

    public Task<bool> SaveWindowPlacementAsync(
        WindowPlacement placement,
        CancellationToken cancellationToken = default)
    {
        UpdateWindowPlacement(placement);
        return SaveSettingsCoreAsync(cancellationToken);
    }

    private void UpdateWindowPlacement(WindowPlacement placement)
    {
        if (placement != _applicationSettings.OutputWindow)
        {
            _applicationSettings = _applicationSettings with { OutputWindow = placement };
            _settingsRevision++;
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
        _calibrationCancellation?.Cancel();
        _calibrationCancellation?.Dispose();
        _updateCancellation?.Cancel();
        _updateCancellation?.Dispose();
        _audioInputMonitor.LevelChanged -= OnAudioLevelChanged;
        _audioInputMonitor.ApplicationAvailabilityChanged -= OnApplicationAvailabilityChanged;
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
        RecordCalibrationSample(level);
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
            if (!IsSwitchingAudio)
            {
                VoiceStatus = _profile.Audio.Mode switch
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
            var pose = VoicePoseClassifier.Classify(AudioLevel, _profile.Audio.Thresholds, _mouthPose);
            if (_mouthPose != pose)
            {
                _mouthPose = pose;
                OnPropertyChanged(nameof(CurrentMouthText));
                UpdateResolvedImage();
            }
            OnPropertyChanged(nameof(PreviewDimOpacity));
            OnPropertyChanged(nameof(PreviewOffsetY));
        });
    }

    private void OnApplicationAvailabilityChanged(object? sender, bool isAvailable)
    {
        _ = Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed || _profile.Audio.Mode != AudioMode.Application || IsSwitchingAudio)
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
        _profile.Audio.Application.DisplayName
        ?? _profile.Audio.Application.Identity
        ?? "選んだアプリ";

    private void MarkProfileChanged()
    {
        _profileRevision++;
        NotifySaveStateChanged();
    }

    private async Task ChangeMicrophoneAsync(AudioInputDevice? microphone)
    {
        var updated = AudioSettingsEditor.SelectMicrophone(_profile, microphone);
        if (_profile.Audio.Mode == AudioMode.Microphone)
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
        var updated = AudioSettingsEditor.SelectLoopback(_profile, playbackDevice);
        if (_profile.Audio.Mode == AudioMode.Loopback)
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
        var updated = AudioSettingsEditor.SelectApplication(_profile, source);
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
        var updated = AudioSettingsEditor.SelectMode(_profile, mode);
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
        var previous = _profile;
        var previousRevision = _profileRevision;
        _profile = updated;
        MarkProfileChanged();
        if (!await SaveProfileCoreAsync(CancellationToken.None).ConfigureAwait(true))
        {
            RestoreProfileAfterFailedSave(previous, previousRevision);
            RefreshAudioSelectionState();
        }
    }

    private async Task SwitchAndSaveAudioAsync(CharacterProfile updated, string failureMessage)
    {
        var previous = _profile;
        var previousRevision = _profileRevision;
        OperationError = null;
        IsSwitchingAudio = true;
        VoiceStatus = "入力を切り替えています…";
        try
        {
            StartConfiguredAudio(updated);
            _profile = updated;
            MarkProfileChanged();
            if (!await SaveProfileCoreAsync(CancellationToken.None).ConfigureAwait(true))
            {
                if (RestoreProfileAfterFailedSave(previous, previousRevision))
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
            _profile = previous;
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
        var mode = profile.Audio.Mode;
        if (mode == AudioMode.Application)
        {
            if (string.IsNullOrWhiteSpace(profile.Audio.Application.Identity))
            {
                throw new InvalidOperationException("No application audio source is selected.");
            }

            _isApplicationSourceAvailable = false;
            _audioInputMonitor.StartApplication(profile.Audio.Application.Identity);
            return;
        }

        var settings = mode switch
        {
            AudioMode.Microphone => profile.Audio.Microphone,
            AudioMode.Loopback => profile.Audio.Loopback,
            _ => throw new InvalidOperationException("The selected audio mode is not available."),
        };
        if (settings.Selection == AudioEndpointSelection.NotConfigured)
        {
            throw new InvalidOperationException("No audio input is selected.");
        }

        var devices = mode == AudioMode.Microphone
            ? _audioInputMonitor.GetActiveCaptureDevices()
            : _audioInputMonitor.GetActiveRenderDevices();
        var selected = ResolveSelectedEndpoint(devices, settings)
            ?? throw new InvalidOperationException("The selected audio endpoint is unavailable.");
        if (mode == AudioMode.Microphone)
        {
            _audioInputMonitor.StartMicrophone(selected.EndpointId);
        }
        else
        {
            _audioInputMonitor.StartLoopback(selected.EndpointId);
        }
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

    private bool RestoreProfileAfterFailedSave(CharacterProfile previous, long previousRevision)
    {
        // A later edit may depend on this one. Keep both pending for retry.
        if (_profileRevision != previousRevision + 1) return false;

        _profile = previous;
        _profileRevision = previousRevision;
        _profileSaveFailed = previousRevision != _savedProfileRevision;
        NotifySaveStateChanged();
        return true;
    }

    private void RefreshAudioSelectionState()
    {
        _suppressMicrophoneSelection = true;
        _suppressAudioSelection = true;
        SelectedMicrophone = ResolveSelectedEndpoint(Microphones, _profile.Audio.Microphone);
        SelectedPlaybackDevice = ResolveSelectedEndpoint(PlaybackDevices, _profile.Audio.Loopback);
        SelectedApplicationAudioSource = ResolveSelectedApplication(
            ApplicationAudioSources,
            _profile.Audio.Application);
        AudioModeIndex = ToAudioModeIndex(_profile.Audio.Mode);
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
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(HasSaveError));
        OnPropertyChanged(nameof(SaveStatusText));
    }

    private void RestorePersistedUpdateState()
    {
        UpdateStatusText = _applicationSettings.Update.LastResult switch
        {
            "updated" => "アップデートが完了しました",
            "apply-failed" => "アップデートできませんでした。現在のバージョンで動作しています。",
            "check-failed" => "アップデートを確認できませんでした",
            "download-failed" => "アップデートできませんでした",
            "cancelled" => "前回のアップデートはキャンセルされました",
            _ => "アップデートを確認できます",
        };
    }

    private async Task ReconcilePendingUpdateAsync(CancellationToken cancellationToken)
    {
        var pending = _applicationSettings.Update.PendingTargetVersion;
        if (string.IsNullOrWhiteSpace(pending))
        {
            return;
        }

        var succeeded = string.Equals(
            NormalizeVersion(pending),
            NormalizeVersion(_updateService.CurrentVersion),
            StringComparison.OrdinalIgnoreCase);
        _applicationSettings = _applicationSettings with
        {
            Update = _applicationSettings.Update with
            {
                PendingTargetVersion = null,
                LastResult = succeeded ? "updated" : "apply-failed",
            },
        };
        _settingsRevision++;
        UpdateStatusText = succeeded
            ? $"v{_updateService.CurrentVersion}へのアップデートが完了しました"
            : "アップデートできませんでした。現在のバージョンで動作しています。";
        await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task CheckForUpdatesAsync(
        bool notifyWhenAvailable,
        CancellationToken cancellationToken)
    {
        if (IsUpdateBusy)
        {
            return;
        }

        IsCheckingForUpdates = true;
        UpdateErrorDetails = null;
        UpdateStatusText = "アップデートを確認しています…";
        try
        {
            _lastUpdateCheck = await _updateService.CheckAsync(cancellationToken).ConfigureAwait(true);
            var resultCode = _lastUpdateCheck.Availability switch
            {
                ApplicationUpdateAvailability.Available => "available",
                ApplicationUpdateAvailability.Latest => "latest",
                ApplicationUpdateAvailability.NotInstalled => "not-installed",
                _ => throw new ArgumentOutOfRangeException(),
            };
            UpdateStatusText = _lastUpdateCheck.Availability switch
            {
                ApplicationUpdateAvailability.Available => $"v{_lastUpdateCheck.AvailableVersion}を利用できます",
                ApplicationUpdateAvailability.Latest => "最新のバージョンです",
                ApplicationUpdateAvailability.NotInstalled => "インストール版でアップデートを確認できます",
                _ => throw new ArgumentOutOfRangeException(),
            };
            _applicationSettings = _applicationSettings with
            {
                Update = _applicationSettings.Update with
                {
                    LastCheckedAtUtc = DateTimeOffset.UtcNow,
                    PendingTargetVersion = null,
                    LastResult = resultCode,
                },
            };
            _settingsRevision++;
            await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
            NotifyUpdateDetailsChanged();
            if (notifyWhenAvailable
                && _lastUpdateCheck.Availability == ApplicationUpdateAvailability.Available)
            {
                UpdateAvailable?.Invoke(this, _lastUpdateCheck);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            UpdateStatusText = "アップデートを確認できませんでした";
            UpdateErrorDetails = exception.Message;
            _logger.Error("update.checkFailed", "Could not check for updates.", exception);
            await SaveUpdateResultAsync("check-failed", CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            IsCheckingForUpdates = false;
        }
    }

    private async Task SaveUpdateResultAsync(string result, CancellationToken cancellationToken)
    {
        _applicationSettings = _applicationSettings with
        {
            Update = _applicationSettings.Update with
            {
                LastCheckedAtUtc = DateTimeOffset.UtcNow,
                LastResult = result,
            },
        };
        _settingsRevision++;
        await SaveSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
    }

    private void NotifyUpdateDetailsChanged()
    {
        OnPropertyChanged(nameof(CurrentVersionText));
        OnPropertyChanged(nameof(AvailableVersionText));
        OnPropertyChanged(nameof(UpdateReleaseNotes));
        OnPropertyChanged(nameof(HasAvailableUpdate));
        NotifyUpdateCommandState();
    }

    private void NotifyUpdateCommandState()
    {
        OnPropertyChanged(nameof(IsUpdateBusy));
        OnPropertyChanged(nameof(CanCheckForUpdates));
        OnPropertyChanged(nameof(CanInstallUpdate));
    }

    private static string NormalizeVersion(string version) => version.Trim().TrimStart('v', 'V');

    private async Task<bool> ApplyProfileUpdateAsync(
        CharacterProfile updated,
        CancellationToken cancellationToken)
    {
        var previous = _profile;
        var previousRevision = _profileRevision;
        _profile = updated;
        MarkProfileChanged();
        if (!await SaveProfileCoreAsync(cancellationToken).ConfigureAwait(true))
        {
            RestoreProfileAfterFailedSave(previous, previousRevision);
            OperationError = "設定を保存できませんでした。もう一度お試しください。";
            RefreshExpressions();
            UpdateResolvedImage();
            return false;
        }

        RefreshExpressions();
        UpdateResolvedImage();
        return true;
    }

    private void IndexAvailableImages(string normalImagePath)
    {
        var profileDirectory = _paths.GetProfileDirectory(_profile.ProfileId);
        var knownNormal = FindNormalAsset(_profile);
        if (knownNormal is not null)
        {
            CacheAvailableImage(knownNormal.AssetId, _characterImage);
            _availableImagePaths[knownNormal.AssetId] = normalImagePath;
        }

        foreach (var asset in _profile.Assets)
        {
            if (_availableImagePaths.ContainsKey(asset.AssetId))
            {
                continue;
            }

            try
            {
                var path = _paths.ResolveContainedRelativePath(profileDirectory, asset.RelativePath);
                if (File.Exists(path))
                {
                    _availableImagePaths[asset.AssetId] = path;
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
        RefreshHotkeyBindings();
        ExpressionHotkeysChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshHotkeyBindings()
    {
        var listeningTarget = HotkeyBindings.FirstOrDefault(item => item.IsListening)?.TargetId;
        var listeningError = HotkeyBindings.FirstOrDefault(item => item.IsListening)?.ErrorText;
        HotkeyBindings.Clear();
        foreach (var expression in _profile.Expressions.OrderBy(item => item.SortOrder))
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
            _profile.OpenSettingsHotkey,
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
            ? _profile.Assets.FirstOrDefault(item => item.AssetId == id)?.OriginalFileName ?? "読み込めません"
            : role == ExpressionImageRole.Normal ? "未設定（基準表情で表示）" : "未設定（自動で補います）";
    }

    private void RecordCalibrationSample(double level)
    {
        lock (_calibrationSync)
        {
            if (_calibrationPhase == 0)
            {
                return;
            }

            _calibrationSamples.Add(Math.Clamp(double.IsFinite(level) ? level / 0.20 : 0, 0, 1));
        }
    }

    private void SetManualThresholds(double? small, double? standard, double? large)
    {
        var current = _profile.Audio.Thresholds;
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
        if (next == current && !_profile.Audio.AutomaticThreshold)
        {
            return;
        }

        _profile = AudioSettingsEditor.SetThresholds(_profile, next, automatic: false);
        MarkProfileChanged();
        NotifyThresholdsChanged();
        _ = SaveProfileCoreAsync(CancellationToken.None);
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

        return TryGetAvailableImage(assetId, out var image) ? image : null;
    }

    private void UpdateResolvedImage()
    {
        var resolved = AvatarStateResolver.Resolve(
            _profileSaveFailed ? _lastSavedProfile : _profile,
            _mouthPose,
            _isBlinking,
            assetId => _availableImagePaths.ContainsKey(assetId));
        if (resolved.AssetId is { } assetId
            && TryGetAvailableImage(assetId, out var image)
            && !ReferenceEquals(CharacterImage, image))
        {
            CharacterImage = image;
        }
    }

    private bool TryGetAvailableImage(AssetId assetId, out BitmapSource image)
    {
        if (_availableImages.TryGetValue(assetId, out image!))
        {
            MarkAvailableImageUsed(assetId);
            return true;
        }

        if (!_availableImagePaths.TryGetValue(assetId, out var path))
        {
            image = null!;
            return false;
        }

        try
        {
            image = BitmapLoader.Load(path);
            CacheAvailableImage(assetId, image);
            return true;
        }
        catch (Exception exception)
        {
            _availableImagePaths.Remove(assetId);
            image = null!;
            _logger.Warning("output.assetUnavailable", $"Could not load asset {assetId}: {exception.Message}");
            return false;
        }
    }

    private void CacheAvailableImage(AssetId assetId, BitmapSource image)
    {
        _availableImages[assetId] = image;
        MarkAvailableImageUsed(assetId);
        while (_availableImages.Count > AvailableImageCacheCapacity)
        {
            var leastRecentlyUsed = _availableImageUsage.First!;
            _availableImageUsage.RemoveFirst();
            _availableImageUsageNodes.Remove(leastRecentlyUsed.Value);
            _availableImages.Remove(leastRecentlyUsed.Value);
        }
    }

    private void MarkAvailableImageUsed(AssetId assetId)
    {
        if (_availableImageUsageNodes.TryGetValue(assetId, out var existingNode))
        {
            _availableImageUsage.Remove(existingNode);
            _availableImageUsage.AddLast(existingNode);
            return;
        }

        var node = _availableImageUsage.AddLast(assetId);
        _availableImageUsageNodes.Add(assetId, node);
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

    private static AudioInputDevice? ResolveSelectedEndpoint(
        IReadOnlyList<AudioInputDevice> devices,
        AudioEndpointSettings settings) => settings.Selection switch
        {
            AudioEndpointSelection.Specific => devices.FirstOrDefault(device =>
                string.Equals(device.EndpointId, settings.EndpointId, StringComparison.Ordinal)),
            AudioEndpointSelection.SystemDefault => devices.FirstOrDefault(device => device.IsSystemDefault)
                ?? devices.FirstOrDefault(),
            _ => null,
        };

    private static ApplicationAudioSource? ResolveSelectedApplication(
        IReadOnlyList<ApplicationAudioSource> sources,
        ApplicationAudioSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Identity))
        {
            return null;
        }

        return sources.FirstOrDefault(source => string.Equals(
                   source.Identity,
                   settings.Identity,
                   StringComparison.OrdinalIgnoreCase))
            ?? new ApplicationAudioSource(
                settings.Identity,
                string.IsNullOrWhiteSpace(settings.DisplayName) ? settings.Identity : settings.DisplayName);
    }

    private static int ToAudioModeIndex(AudioMode mode) => mode switch
    {
        AudioMode.Loopback => 1,
        AudioMode.Application => 2,
        _ => 0,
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

public sealed class HotkeyBindingItem : ObservableObject
{
    public const string SettingsTargetId = "settings";
    private bool _isListening;
    private string? _errorText;

    public HotkeyBindingItem(
        string targetId,
        string name,
        Hotkey? hotkey,
        Func<Hotkey?, string> formatter,
        bool registrationFailed)
    {
        TargetId = targetId;
        Name = name;
        Hotkey = hotkey;
        DisplayText = formatter(hotkey);
        RegistrationFailed = registrationFailed;
    }

    public string TargetId { get; }

    public string Name { get; }

    public Hotkey? Hotkey { get; }

    public string DisplayText { get; }

    public bool IsAssigned => Hotkey is not null;

    public bool RegistrationFailed { get; }

    public bool IsListening
    {
        get => _isListening;
        set
        {
            if (SetProperty(ref _isListening, value))
            {
                OnPropertyChanged(nameof(ShownText));
                OnPropertyChanged(nameof(ActionText));
            }
        }
    }

    public string ShownText => IsListening ? "キーを押してください" : DisplayText;

    public string ActionText => IsListening ? "キャンセル" : IsAssigned ? "変更" : "設定";

    public string? ErrorText
    {
        get => _errorText ?? (RegistrationFailed ? "ほかのアプリで使われている可能性があります" : null);
        set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => ErrorText is not null;
}
