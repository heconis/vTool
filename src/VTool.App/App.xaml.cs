using System.Windows;
using System.Windows.Threading;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;

namespace VTool.App;

public partial class App : Application
{
    private SingleInstanceGuard? _singleInstance;
    private RollingFileLogger? _logger;
    private ApplicationSettingsRepository? _applicationSettingsRepository;

    private async void OnStartup(object sender, StartupEventArgs e)
    {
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
            var paths = new AppDataPaths();
            paths.EnsureCreated();
            _logger = new RollingFileLogger(paths.LogsPath);
            RegisterExceptionLogging();
            _logger.Information("application.starting", "vTool product foundation is starting.");

            _applicationSettingsRepository = new ApplicationSettingsRepository(paths);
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

            var viewModel = new MainWindowViewModel(loadResult);
            MainWindow = new MainWindow(viewModel);
            MainWindow.Show();
            _logger.Information("application.started", "vTool product foundation started.");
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
}
