using System.Windows;
using System.Windows.Threading;
using VTool.App.Services;
using VTool.App.ViewModels;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Audio;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;
using VTool.Infrastructure.Setup;
using VTool.Infrastructure.Update;

namespace VTool.App;

public partial class App : Application
{
    private SingleInstanceGuard? _singleInstance;
    private RollingFileLogger? _logger;
    private AppDataPaths? _paths;
    private ApplicationSettingsRepository? _applicationSettingsRepository;
    private ProfileRepository? _profileRepository;
    private FirstRunSetupService? _firstRunSetupService;
    private WasapiMicrophoneMonitor? _audioInputMonitor;
    private TaskTrayService? _taskTrayService;
    private string? _alphaDiagnosticsPath;
    private IApplicationUpdateService? _updateService;
    private bool _openSettingsOnStartup;
    private MainWindow? _restartSetupWindow;

    private async void OnStartup(object sender, StartupEventArgs e)
    {
        _alphaDiagnosticsPath = GetOptionValue(e.Args, "--alpha-diagnostics");
        _openSettingsOnStartup = e.Args.Contains("--open-settings", StringComparer.Ordinal);
        _singleInstance = SingleInstanceGuard.TryAcquire("Local\\heconis.vTool.v3");
        if (_singleInstance is null)
        {
            MessageBox.Show(
                "vToolはすでに起動しています。",
                "vTool",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            _paths = new AppDataPaths(GetOptionValue(e.Args, "--data-root"));
            _paths.EnsureCreated();
            _logger = new RollingFileLogger(_paths.LogsPath);
            RegisterExceptionLogging();
            _logger.Information("application.starting", "vTool is starting.");

            _applicationSettingsRepository = new ApplicationSettingsRepository(_paths);
            _profileRepository = new ProfileRepository(_paths);
            _audioInputMonitor = new WasapiMicrophoneMonitor();
            _updateService = new VelopackApplicationUpdateService();
            var loadResult = await _applicationSettingsRepository.LoadAsync().ConfigureAwait(true);
            if (loadResult.WasMissing)
            {
                await _applicationSettingsRepository.SaveAsync(loadResult.Value).ConfigureAwait(true);
                _logger.Information("settings.created", "Created initial application settings.");
            }
            else if (loadResult.Source == RepositoryLoadSource.Backup)
            {
                _logger.Warning("settings.recovered", $"Loaded application settings from backup ({loadResult.DiagnosticCode}).");
            }
            else if (loadResult.Source == RepositoryLoadSource.Defaults)
            {
                _logger.Error("settings.unreadable", $"Application settings could not be read ({loadResult.DiagnosticCode}).");
            }

            if (loadResult.Value.Setup.Completed && loadResult.Value.CurrentProfileId is not null)
            {
                var outputShown = await TryShowSavedProfileAsync(loadResult.Value).ConfigureAwait(true);
                if (!outputShown)
                {
                    await ShowFirstRunSetupAsync(loadResult.Value with
                    {
                        CurrentProfileId = null,
                        Setup = loadResult.Value.Setup with { Completed = false },
                    }).ConfigureAwait(true);
                }
            }
            else
            {
                await ShowFirstRunSetupAsync(loadResult.Value).ConfigureAwait(true);
            }

            _logger.Information("application.started", "vTool started.");
        }
        catch (Exception exception)
        {
            _logger?.Error("application.startFailed", "vTool could not start.", exception);
            MessageBox.Show(
                "vToolの起動準備に失敗しました。ログを確認してください。",
                "vTool",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _logger?.Information("application.stopping", "vTool is stopping.");
        _firstRunSetupService?.Dispose();
        _taskTrayService?.Dispose();
        _audioInputMonitor?.Dispose();
        _applicationSettingsRepository?.Dispose();
        _logger?.Dispose();
        _singleInstance?.Dispose();
    }

    private void RegisterExceptionLogging()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            _logger?.Error(
                "application.unhandledException",
                "An unhandled application exception occurred.",
                args.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger?.Error(
                "application.unobservedTaskException",
                "An unobserved task exception occurred.",
                args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error(
            "application.dispatcherException",
            "An unexpected UI error occurred.",
            e.Exception);
        MessageBox.Show(
            "予期しない問題が発生しました。詳しくはログを確認してください。",
            "vTool",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private async Task ShowFirstRunSetupAsync(ApplicationSettings applicationSettings)
    {
        if (_paths is null
            || _applicationSettingsRepository is null
            || _profileRepository is null
            || _audioInputMonitor is null
            || _logger is null)
        {
            throw new InvalidOperationException("Application services are not initialized.");
        }

        _firstRunSetupService?.Dispose();
        _firstRunSetupService = new FirstRunSetupService(
            _paths,
            _applicationSettingsRepository,
            _profileRepository,
            new ManagedImageImporter());
        var draft = await _firstRunSetupService.LoadDraftAsync().ConfigureAwait(true);
        var viewModel = new FirstRunSetupViewModel(
            _firstRunSetupService,
            _audioInputMonitor,
            new ImageFilePicker(),
            _logger,
            applicationSettings,
            draft,
            completion =>
            {
                ShowCharacterOutput(
                    completion.Profile,
                    completion.ApplicationSettings,
                    completion.NormalImagePath);
                return Task.CompletedTask;
            });
        MainWindow = new MainWindow(viewModel);
        MainWindow.Show();
    }

    private async Task<bool> TryShowSavedProfileAsync(ApplicationSettings applicationSettings)
    {
        if (_paths is null || _profileRepository is null || _logger is null)
        {
            return false;
        }

        var profileId = applicationSettings.CurrentProfileId
            ?? throw new InvalidOperationException("Completed setup requires a current profile.");

        var loaded = await _profileRepository.LoadAsync(
            profileId,
            () => CharacterProfile.CreateDefault("復旧", DateTimeOffset.UtcNow) with
            {
                ProfileId = profileId,
            }).ConfigureAwait(true);
        if (loaded.Source == RepositoryLoadSource.Defaults)
        {
            _logger.Error("profile.unreadable", $"Saved profile could not be read ({loaded.DiagnosticCode}).");
            return false;
        }

        var profile = loaded.Value;
        var profileDirectory = _paths.GetProfileDirectory(profile.ProfileId);
        bool IsAvailable(AssetId assetId)
        {
            try
            {
                var candidate = profile.Assets.FirstOrDefault(item => item.AssetId == assetId);
                return candidate is not null
                    && File.Exists(_paths.ResolveContainedRelativePath(profileDirectory, candidate.RelativePath));
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        var resolved = AvatarStateResolver.Resolve(
            profile,
            MouthPose.Silent,
            blinking: false,
            IsAvailable);
        var asset = resolved.AssetId is { } assetId
            ? profile.Assets.FirstOrDefault(item => item.AssetId == assetId)
            : null;
        if (asset is null)
        {
            _logger.Error("profile.imageMissing", "Saved profile does not contain a normal image reference.");
            return false;
        }

        var imagePath = _paths.ResolveContainedRelativePath(profileDirectory, asset.RelativePath);
        if (!File.Exists(imagePath))
        {
            _logger.Error("profile.imageMissing", "Saved profile image file is missing.");
            return false;
        }

        ShowCharacterOutput(profile, applicationSettings, imagePath);
        return true;
    }

    private void ShowCharacterOutput(
        CharacterProfile profile,
        ApplicationSettings applicationSettings,
        string normalImagePath)
    {
        if (_audioInputMonitor is null
            || _applicationSettingsRepository is null
            || _profileRepository is null
            || _paths is null
            || _updateService is null
            || _logger is null)
        {
            throw new InvalidOperationException("Output services are not initialized.");
        }

        var previousWindow = MainWindow;
        var viewModel = new CharacterOutputViewModel(
            profile,
            applicationSettings,
            normalImagePath,
            _audioInputMonitor,
            _applicationSettingsRepository,
            _profileRepository,
            _paths,
            new ManagedImageImporter(),
            _updateService,
            _logger);
        var outputWindow = new CharacterOutputWindow(viewModel, _alphaDiagnosticsPath);
        outputWindow.RestartFirstRunRequested += async (_, _) =>
            await ShowFirstRunSetupForExistingOutputAsync(outputWindow).ConfigureAwait(true);
        MainWindow = outputWindow;
        outputWindow.Show();
        if (previousWindow is CharacterOutputWindow previousOutput)
        {
            previousOutput.CloseForReplacement();
        }
        else if (previousWindow is not null && previousWindow != outputWindow)
        {
            previousWindow.Close();
        }

        outputWindow.StartAudio();
        if (_openSettingsOnStartup)
        {
            outputWindow.ShowSettings();
        }

        _taskTrayService?.Dispose();
        _taskTrayService = new TaskTrayService(
            () => Dispatcher.Invoke(outputWindow.ShowSettings),
            () => Dispatcher.Invoke(outputWindow.Close));
        viewModel.Updates.UpdateAvailable += (_, _) => Dispatcher.Invoke(() =>
            _taskTrayService?.ShowUpdateAvailable(
                () => Dispatcher.Invoke(() => outputWindow.ShowSettings(SettingsSection.About))));
        viewModel.Updates.UpdateApplyRequested += (_, _) => Dispatcher.BeginInvoke(outputWindow.Close);
        _ = InitializeUpdatesSafelyAsync(viewModel);

        _firstRunSetupService?.Dispose();
        _firstRunSetupService = null;
    }

    private async Task ShowFirstRunSetupForExistingOutputAsync(CharacterOutputWindow outputWindow)
    {
        if (_restartSetupWindow is { IsVisible: true })
        {
            _restartSetupWindow.Activate();
            return;
        }

        if (_paths is null
            || _applicationSettingsRepository is null
            || _profileRepository is null
            || _audioInputMonitor is null
            || _logger is null)
        {
            throw new InvalidOperationException("Application services are not initialized.");
        }

        var settings = (await _applicationSettingsRepository.LoadAsync().ConfigureAwait(true)).Value;
        _firstRunSetupService?.Dispose();
        _firstRunSetupService = new FirstRunSetupService(
            _paths,
            _applicationSettingsRepository,
            _profileRepository,
            new ManagedImageImporter());
        var draft = await _firstRunSetupService.LoadDraftAsync().ConfigureAwait(true);

        MainWindow? setupWindow = null;
        var setupViewModel = new FirstRunSetupViewModel(
            _firstRunSetupService,
            _audioInputMonitor,
            new ImageFilePicker(),
            _logger,
            settings,
            draft,
            completion =>
            {
                setupWindow?.Close();
                ShowCharacterOutput(
                    completion.Profile,
                    completion.ApplicationSettings,
                    completion.NormalImagePath);
                return Task.CompletedTask;
            },
            reconsiderLegacyImport: true);
        setupWindow = new MainWindow(setupViewModel)
        {
            Owner = outputWindow,
            ShowInTaskbar = true,
        };
        _restartSetupWindow = setupWindow;
        setupWindow.Closed += (_, _) =>
        {
            if (ReferenceEquals(_restartSetupWindow, setupWindow))
            {
                _restartSetupWindow = null;
            }
        };
        setupWindow.Show();
    }

    private async Task InitializeUpdatesSafelyAsync(CharacterOutputViewModel viewModel)
    {
        try
        {
            await viewModel.Updates.InitializeUpdatesAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger?.Error("update.initializeFailed", "Could not initialize application updates.", exception);
        }
    }

    private static string? GetOptionValue(IReadOnlyList<string> arguments, string option)
    {
        for (var index = 0; index + 1 < arguments.Count; index++)
        {
            if (string.Equals(arguments[index], option, StringComparison.Ordinal))
            {
                return Path.GetFullPath(arguments[index + 1]);
            }
        }

        return null;
    }
}
