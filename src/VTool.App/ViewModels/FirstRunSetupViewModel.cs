using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media.Imaging;
using VTool.App.Services;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Migration;
using VTool.Infrastructure.Setup;

namespace VTool.App.ViewModels;

public sealed class FirstRunSetupViewModel : ObservableObject, IDisposable
{
    private readonly FirstRunSetupService _setupService;
    private readonly IAudioInputMonitor _audioInputMonitor;
    private readonly IImageFilePicker _imageFilePicker;
    private readonly RollingFileLogger _logger;
    private readonly Func<FirstRunCompletion, Task> _onCompleted;
    private readonly bool _reconsiderLegacyImport;
    private readonly bool _reducedMotion;
    private readonly SemaphoreSlim _microphoneSelectionGate = new(1, 1);
    private ApplicationSettings _applicationSettings;
    private FirstRunDraft _draft;
    private SetupStep _currentStep;
    private BitmapSource? _previewImage;
    private string? _imageFileName;
    private string? _imageDetails;
    private AudioInputDevice? _selectedMicrophone;
    private double _audioLevel;
    private double _previewDimOpacity = 0.28;
    private double _previewOffsetY;
    private string _voiceStatus = "待機中";
    private string? _errorMessage;
    private bool _isBusy;
    private bool _suppressMicrophoneSelection;
    private LegacyMigrationPreview? _legacyPreview;
    private string? _legacyImportNotice;
    private bool _disposed;

    public FirstRunSetupViewModel(
        FirstRunSetupService setupService,
        IAudioInputMonitor audioInputMonitor,
        IImageFilePicker imageFilePicker,
        RollingFileLogger logger,
        ApplicationSettings applicationSettings,
        FirstRunDraft draft,
        Func<FirstRunCompletion, Task> onCompleted,
        bool reconsiderLegacyImport = false)
    {
        _setupService = setupService ?? throw new ArgumentNullException(nameof(setupService));
        _audioInputMonitor = audioInputMonitor ?? throw new ArgumentNullException(nameof(audioInputMonitor));
        _imageFilePicker = imageFilePicker ?? throw new ArgumentNullException(nameof(imageFilePicker));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _applicationSettings = applicationSettings ?? throw new ArgumentNullException(nameof(applicationSettings));
        _draft = draft ?? throw new ArgumentNullException(nameof(draft));
        _onCompleted = onCompleted ?? throw new ArgumentNullException(nameof(onCompleted));
        _reconsiderLegacyImport = reconsiderLegacyImport;
        _reducedMotion = !SystemParameters.ClientAreaAnimation;
        _currentStep = draft.LastStep == SetupStep.Microphone && draft.NormalImage is not null
            ? SetupStep.Microphone
            : SetupStep.Image;

        ChooseImageCommand = new AsyncRelayCommand(ChooseImageAsync, () => !IsBusy);
        NextCommand = new AsyncRelayCommand(GoToMicrophoneAsync, () => HasImage && !IsBusy);
        BackCommand = new AsyncRelayCommand(GoBackAsync, () => !IsBusy);
        RescanMicrophonesCommand = new AsyncRelayCommand(RescanMicrophonesAsync, () => !IsBusy);
        FinishCommand = new AsyncRelayCommand(FinishAsync, () => HasImage && HasMicrophones && !IsBusy);
        SkipMicrophoneCommand = new AsyncRelayCommand(SkipMicrophoneAsync, () => HasImage && !IsBusy);
        ImportLegacyCommand = new AsyncRelayCommand(ImportLegacyAsync, () => LegacyPreview is not null && !IsBusy);
        StartNewCommand = new AsyncRelayCommand(StartNewAsync, () => !IsBusy);

        _audioInputMonitor.LevelChanged += OnAudioLevelChanged;
        if (draft.NormalImage is not null)
        {
            LoadDraftImage();
        }
    }

    public ObservableCollection<AudioInputDevice> Microphones { get; } = [];

    public AsyncRelayCommand ChooseImageCommand { get; }

    public AsyncRelayCommand NextCommand { get; }

    public AsyncRelayCommand BackCommand { get; }

    public AsyncRelayCommand RescanMicrophonesCommand { get; }

    public AsyncRelayCommand FinishCommand { get; }

    public AsyncRelayCommand SkipMicrophoneCommand { get; }

    public AsyncRelayCommand ImportLegacyCommand { get; }

    public AsyncRelayCommand StartNewCommand { get; }

    public SetupStep CurrentStep
    {
        get => _currentStep;
        private set
        {
            if (SetProperty(ref _currentStep, value))
            {
                OnPropertyChanged(nameof(IsImageStep));
                OnPropertyChanged(nameof(IsMicrophoneStep));
                OnPropertyChanged(nameof(IsLegacyImportStep));
                OnPropertyChanged(nameof(IsSetupStepsVisible));
                OnPropertyChanged(nameof(IsEmptyPreviewVisible));
            }
        }
    }

    public bool IsImageStep => CurrentStep == SetupStep.Image;

    public bool IsMicrophoneStep => CurrentStep == SetupStep.Microphone;

    public bool IsLegacyImportStep => CurrentStep == SetupStep.LegacyImport;

    public bool IsSetupStepsVisible => !IsLegacyImportStep;

    public bool IsEmptyPreviewVisible => !HasImage && !IsLegacyImportStep;

    public LegacyMigrationPreview? LegacyPreview
    {
        get => _legacyPreview;
        private set
        {
            if (SetProperty(ref _legacyPreview, value))
            {
                OnPropertyChanged(nameof(LegacyExpressionSummary));
                OnPropertyChanged(nameof(LegacyImageSummary));
                OnPropertyChanged(nameof(LegacySettingsSummary));
                ImportLegacyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string LegacyExpressionSummary => $"表情：{LegacyPreview?.ExpressionCount ?? 0}個";

    public string LegacyImageSummary => $"画像：{LegacyPreview?.AvailableImageCount ?? 0}枚";

    public string LegacySettingsSummary => LegacyPreview is null
        ? string.Empty
        : $"設定：{string.Join("・", LegacyPreview.DetectedSettings)}";

    public string? LegacyImportNotice
    {
        get => _legacyImportNotice;
        private set
        {
            if (SetProperty(ref _legacyImportNotice, value))
            {
                OnPropertyChanged(nameof(HasLegacyImportNotice));
            }
        }
    }

    public bool HasLegacyImportNotice => !string.IsNullOrWhiteSpace(LegacyImportNotice);

    public BitmapSource? PreviewImage
    {
        get => _previewImage;
        private set => SetProperty(ref _previewImage, value);
    }

    public string? ImageFileName
    {
        get => _imageFileName;
        private set => SetProperty(ref _imageFileName, value);
    }

    public string? ImageDetails
    {
        get => _imageDetails;
        private set => SetProperty(ref _imageDetails, value);
    }

    public bool HasImage => PreviewImage is not null;

    public bool HasMicrophones => Microphones.Count > 0;

    public AudioInputDevice? SelectedMicrophone
    {
        get => _selectedMicrophone;
        set
        {
            if (!SetProperty(ref _selectedMicrophone, value) || _suppressMicrophoneSelection)
            {
                return;
            }

            _ = ActivateSelectedMicrophoneSafelyAsync(value);
        }
    }

    public bool IsBrightnessEnabled
    {
        get => _draft.BrightnessEnabled;
        set
        {
            if (_draft.BrightnessEnabled == value)
            {
                return;
            }

            _draft = _draft with { BrightnessEnabled = value };
            OnPropertyChanged();
            ApplyReactionToPreview(AudioLevel);
            _ = SaveVoiceMotionAsync();
        }
    }

    public bool IsJumpEnabled
    {
        get => _draft.JumpEnabled;
        set
        {
            if (_draft.JumpEnabled == value)
            {
                return;
            }

            _draft = _draft with { JumpEnabled = value };
            OnPropertyChanged();
            ApplyReactionToPreview(AudioLevel);
            _ = SaveVoiceMotionAsync();
        }
    }

    public double AudioLevel
    {
        get => _audioLevel;
        private set => SetProperty(ref _audioLevel, value);
    }

    public double PreviewDimOpacity
    {
        get => _previewDimOpacity;
        private set => SetProperty(ref _previewDimOpacity, value);
    }

    public double PreviewOffsetY
    {
        get => _previewOffsetY;
        private set => SetProperty(ref _previewOffsetY, value);
    }

    public string VoiceStatus
    {
        get => _voiceStatus;
        private set => SetProperty(ref _voiceStatus, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseCommandStates();
            }
        }
    }

    public async Task InitializeAsync()
    {
        try
        {
            LegacyPreview = await _setupService.DetectLegacySettingsAsync(
                    _draft,
                    _applicationSettings,
                    _reconsiderLegacyImport)
                .ConfigureAwait(true);
            if (LegacyPreview is not null)
            {
                CurrentStep = SetupStep.LegacyImport;
                return;
            }
        }
        catch (Exception exception)
        {
            _logger.Warning("setup.legacyDetectionFailed", exception.Message);
        }

        if (IsMicrophoneStep)
        {
            await RescanMicrophonesAsync().ConfigureAwait(true);
        }
    }

    public async Task SelectDroppedImageAsync(string path)
    {
        if (!IsImageStep || IsBusy)
        {
            return;
        }

        await SelectImageAsync(path).ConfigureAwait(true);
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

    private async Task ChooseImageAsync()
    {
        var path = _imageFilePicker.PickImage();
        if (path is not null)
        {
            await SelectImageAsync(path).ConfigureAwait(true);
        }
    }

    private async Task SelectImageAsync(string path)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            _draft = await _setupService.SelectImageAsync(_draft, path).ConfigureAwait(true);
            LoadDraftImage();
            _logger.Information("setup.imageSelected", $"Selected image type {_draft.NormalImage?.MediaType}.");
        }
        catch (ImageImportException exception)
        {
            ErrorMessage = exception.Error switch
            {
                ImageImportError.FileTooLarge or ImageImportError.DimensionsTooLarge =>
                    "この画像は大きすぎます。別の画像を選んでください。",
                ImageImportError.CopyFailed =>
                    "画像を保存できませんでした。保存先を確認して、もう一度お試しください。",
                _ => "この画像を読み込めませんでした。PNG、JPG、GIFの画像を選んでください。",
            };
            _logger.Warning("setup.imageRejected", exception.Error.ToString());
        }
        catch (Exception exception)
        {
            ErrorMessage = "画像を保存できませんでした。もう一度お試しください。";
            _logger.Error("setup.imageFailed", "Image selection failed.", exception);
        }
        finally
        {
            IsBusy = false;
            RaiseCommandStates();
        }
    }

    private async Task GoToMicrophoneAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            _draft = await _setupService.MoveToMicrophoneStepAsync(_draft).ConfigureAwait(true);
            CurrentStep = SetupStep.Microphone;
            await RescanMicrophonesCoreAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ErrorMessage = "設定を保存できませんでした。もう一度お試しください。";
            _logger.Error("setup.nextFailed", "Could not move to microphone step.", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ImportLegacyAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var completion = await _setupService.ImportLegacySettingsAsync(
                _draft,
                _applicationSettings).ConfigureAwait(true);
            _draft = completion.Draft;
            _applicationSettings = completion.ApplicationSettings;
            OnPropertyChanged(nameof(IsBrightnessEnabled));
            OnPropertyChanged(nameof(IsJumpEnabled));
            LegacyImportNotice = completion.Result.Status == LegacyMigrationStatus.PartialSuccess
                ? $"以前の設定を一部引き継ぎました（表情{completion.Result.RestoredExpressionCount}個・画像{completion.Result.RestoredImageCount}枚）。読み込めなかった画像は後から設定できます。マイクを選び直してください。"
                : $"以前の設定を引き継ぎました（表情{completion.Result.RestoredExpressionCount}個・画像{completion.Result.RestoredImageCount}枚）。マイクを選び直してください。";
            LoadDraftImage();
            CurrentStep = SetupStep.Microphone;
            await RescanMicrophonesCoreAsync().ConfigureAwait(true);
            _logger.Information(
                "setup.legacyImported",
                $"Imported legacy settings with status {completion.Result.Status}.");
        }
        catch (LegacyMigrationException exception)
        {
            ErrorMessage = "設定を引き継げませんでした。もう一度試すか、新しく始めてください。";
            _logger.Error("setup.legacyImportFailed", "Legacy migration failed.", exception);
        }
        catch (Exception exception)
        {
            ErrorMessage = "設定を引き継げませんでした。もう一度試すか、新しく始めてください。";
            _logger.Error("setup.legacyImportFailed", "Legacy migration failed.", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task StartNewAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            _applicationSettings = await _setupService.DeclineLegacySettingsAsync(_applicationSettings)
                .ConfigureAwait(true);
            LegacyPreview = null;
            CurrentStep = SetupStep.Image;
        }
        catch (Exception exception)
        {
            ErrorMessage = "選択を保存できませんでした。もう一度お試しください。";
            _logger.Error("setup.legacyDeclineFailed", "Could not decline legacy import.", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task GoBackAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        _audioInputMonitor.Stop();
        try
        {
            _draft = await _setupService.MoveToImageStepAsync(_draft).ConfigureAwait(true);
            CurrentStep = SetupStep.Image;
            AudioLevel = 0;
            PreviewDimOpacity = 0;
            PreviewOffsetY = 0;
            VoiceStatus = "待機中";
        }
        catch (Exception exception)
        {
            ErrorMessage = "設定を保存できませんでした。もう一度お試しください。";
            _logger.Error("setup.backFailed", "Could not return to image step.", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RescanMicrophonesAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await RescanMicrophonesCoreAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RescanMicrophonesCoreAsync()
    {
        _audioInputMonitor.Stop();
        ResetReaction();
        IReadOnlyList<AudioInputDevice> devices;
        try
        {
            devices = _audioInputMonitor.GetActiveCaptureDevices();
        }
        catch (Exception exception)
        {
            devices = [];
            ErrorMessage = "マイクを使用できません。Windowsの設定を確認してください。";
            _logger.Error("setup.microphoneEnumerationFailed", "Could not enumerate microphones.", exception);
        }

        _suppressMicrophoneSelection = true;
        Microphones.Clear();
        foreach (var device in devices)
        {
            Microphones.Add(device);
        }

        var selected = devices.FirstOrDefault(device =>
            string.Equals(device.EndpointId, _draft.Microphone?.EndpointId, StringComparison.Ordinal));
        selected ??= devices.FirstOrDefault(device => device.IsSystemDefault) ?? devices.FirstOrDefault();
        SelectedMicrophone = selected;
        _suppressMicrophoneSelection = false;
        OnPropertyChanged(nameof(HasMicrophones));
        RaiseCommandStates();

        if (selected is not null)
        {
            await ActivateSelectedMicrophoneSafelyAsync(selected).ConfigureAwait(true);
        }
    }

    private async Task ActivateSelectedMicrophoneSafelyAsync(AudioInputDevice? microphone)
    {
        await _microphoneSelectionGate.WaitAsync().ConfigureAwait(true);
        try
        {
            if (_disposed || microphone != SelectedMicrophone)
            {
                return;
            }

            _audioInputMonitor.Stop();
            ResetReaction();
            if (microphone is null)
            {
                return;
            }

            try
            {
                _audioInputMonitor.StartMicrophone(microphone.EndpointId);
                _draft = await _setupService.SelectMicrophoneAsync(_draft, microphone).ConfigureAwait(true);
                ErrorMessage = null;
            }
            catch (Exception exception)
            {
                ErrorMessage = "マイクを使用できません。別のマイクを選ぶか、あとで設定してください。";
                _logger.Error("setup.microphoneStartFailed", "Could not start selected microphone.", exception);
            }
        }
        finally
        {
            _microphoneSelectionGate.Release();
        }
    }

    private Task FinishAsync() => CompleteAsync(skipMicrophone: false);

    private Task SkipMicrophoneAsync() => CompleteAsync(skipMicrophone: true);

    private async Task CompleteAsync(bool skipMicrophone)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            _audioInputMonitor.Stop();
            if (skipMicrophone)
            {
                _draft = await _setupService.SelectMicrophoneAsync(_draft, null).ConfigureAwait(true);
            }

            var completion = await _setupService.CompleteAsync(
                _draft,
                _applicationSettings,
                skipMicrophone).ConfigureAwait(true);
            _applicationSettings = completion.ApplicationSettings;
            _logger.Information("setup.completed", skipMicrophone
                ? "Completed first-run setup without a microphone."
                : "Completed first-run setup with a microphone.");
            await _onCompleted(completion).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ErrorMessage = "設定を保存できませんでした。もう一度お試しください。";
            _logger.Error("setup.completionFailed", "Could not complete first-run setup.", exception);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void LoadDraftImage()
    {
        if (_draft.NormalImage is null)
        {
            return;
        }

        var path = _setupService.GetDraftImagePath(_draft);
        PreviewImage = BitmapLoader.Load(path);
        if (IsImageStep)
        {
            PreviewDimOpacity = 0;
            PreviewOffsetY = 0;
        }

        ImageFileName = _draft.NormalImage.OriginalFileName;
        ImageDetails = $"{FormatMediaType(_draft.NormalImage.MediaType)} ・ {_draft.NormalImage.PixelWidth} × {_draft.NormalImage.PixelHeight}";
        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(IsEmptyPreviewVisible));
        RaiseCommandStates();
    }

    private void OnAudioLevelChanged(object? sender, double level)
    {
        _ = Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed)
            {
                return;
            }

            var smoothed = level >= AudioLevel ? level : Math.Max(level, AudioLevel * 0.72);
            AudioLevel = smoothed;
            ApplyReactionToPreview(smoothed);
        });
    }

    private void ResetReaction()
    {
        AudioLevel = 0;
        ApplyReactionToPreview(0);
    }

    private void ApplyReactionToPreview(double level)
    {
        var reaction = AvatarReactionCalculator.Calculate(level, _reducedMotion);
        PreviewDimOpacity = _draft.BrightnessEnabled ? 1d - reaction.Brightness : 0;
        PreviewOffsetY = _draft.JumpEnabled ? reaction.OffsetY : 0;
        VoiceStatus = reaction.VoiceDetected ? "声を検出しました" : "待機中";
    }

    private async Task SaveVoiceMotionAsync()
    {
        try
        {
            await _setupService.UpdateVoiceMotionAsync(
                _draft,
                _draft.BrightnessEnabled,
                _draft.JumpEnabled).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ErrorMessage = "動きの設定を保存できませんでした。もう一度お試しください。";
            _logger.Warning("setup.voiceMotionSaveFailed", exception.Message);
        }
    }

    private void RaiseCommandStates()
    {
        ChooseImageCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
        BackCommand.RaiseCanExecuteChanged();
        RescanMicrophonesCommand.RaiseCanExecuteChanged();
        FinishCommand.RaiseCanExecuteChanged();
        SkipMicrophoneCommand.RaiseCanExecuteChanged();
        ImportLegacyCommand.RaiseCanExecuteChanged();
        StartNewCommand.RaiseCanExecuteChanged();
    }

    private static string FormatMediaType(string mediaType) => mediaType switch
    {
        "image/png" => "PNG",
        "image/jpeg" => "JPG",
        "image/gif" => "GIF",
        _ => "IMAGE",
    };
}
