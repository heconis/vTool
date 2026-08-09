using System.Reflection;
using Velopack;
using Velopack.Sources;
using VTool.Core.Ports;

namespace VTool.Infrastructure.Update;

public sealed class VelopackApplicationUpdateService : IApplicationUpdateService
{
    public const string RepositoryUrl = "https://github.com/heconis/vTool";
    private UpdateManager? _manager;
    private UpdateInfo? _pendingUpdate;

    public string CurrentVersion => _manager?.CurrentVersion?.ToString()
        ?? GetAssemblyVersion();

    public bool IsInstalled
    {
        get
        {
            EnsureManager();
            return _manager!.IsInstalled;
        }
    }

    public async Task<ApplicationUpdateCheckResult> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureManager();
        if (!_manager!.IsInstalled)
        {
            _pendingUpdate = null;
            return new ApplicationUpdateCheckResult(
                ApplicationUpdateAvailability.NotInstalled,
                CurrentVersion);
        }

        _pendingUpdate = await _manager.CheckForUpdatesAsync().WaitAsync(cancellationToken)
            .ConfigureAwait(false);
        if (_pendingUpdate is null)
        {
            return new ApplicationUpdateCheckResult(
                ApplicationUpdateAvailability.Latest,
                CurrentVersion);
        }

        var release = _pendingUpdate.TargetFullRelease;
        return new ApplicationUpdateCheckResult(
            ApplicationUpdateAvailability.Available,
            CurrentVersion,
            release.Version.ToString(),
            string.IsNullOrWhiteSpace(release.NotesMarkdown) ? null : release.NotesMarkdown.Trim(),
            release.Size);
    }

    public async Task DownloadAsync(
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (_manager is null || _pendingUpdate is null)
        {
            throw new InvalidOperationException("An update must be checked before it can be downloaded.");
        }

        await _manager.DownloadUpdatesAsync(
            _pendingUpdate,
            value => progress?.Report(value),
            cancellationToken).ConfigureAwait(false);
    }

    public void BeginApplyAndRestart()
    {
        if (_manager is null || _pendingUpdate is null)
        {
            throw new InvalidOperationException("An update must be downloaded before it can be applied.");
        }

        _manager.WaitExitThenApplyUpdates(
            _pendingUpdate.TargetFullRelease,
            silent: true,
            restart: true);
    }

    private void EnsureManager() => _manager ??= new UpdateManager(
        new GithubSource(
            RepositoryUrl,
            null,
            IncludePrereleaseUpdates(GetAssemblyVersion())));

    internal static bool IncludePrereleaseUpdates(string currentVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);
        return currentVersion.Contains('-', StringComparison.Ordinal);
    }

    private static string GetAssemblyVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(VelopackApplicationUpdateService).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational.Split('+')[0];
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
