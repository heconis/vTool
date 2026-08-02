using Velopack;
using Velopack.Sources;

namespace VTool.TechnicalSpike;

internal sealed record UpdateCheckResult(
    bool IsInstalled,
    string? CurrentVersion,
    string? AvailableVersion,
    string Message);

internal sealed class GitHubUpdateService
{
    private const string RepositoryUrl = "https://github.com/heconis/vTool";
    private const string TestTokenEnvironmentVariable = "VTOOL_UPDATE_TEST_TOKEN";
    private UpdateInfo? _pendingUpdate;
    private UpdateManager? _manager;

    public async Task<UpdateCheckResult> CheckAsync()
    {
        var token = Environment.GetEnvironmentVariable(TestTokenEnvironmentVariable);
        var source = new GithubSource(RepositoryUrl, token, true);
        _manager = new UpdateManager(source);

        if (!_manager.IsInstalled)
        {
            return new UpdateCheckResult(false, null, null, "インストール版でのみ更新を確認できます。");
        }

        _pendingUpdate = await _manager.CheckForUpdatesAsync();
        var currentVersion = _manager.CurrentVersion?.ToString();
        if (_pendingUpdate is null)
        {
            return new UpdateCheckResult(true, currentVersion, null, $"v{currentVersion} は最新です。");
        }

        var availableVersion = _pendingUpdate.TargetFullRelease.Version.ToString();
        return new UpdateCheckResult(
            true,
            currentVersion,
            availableVersion,
            $"v{availableVersion} を利用できます。適用はボタンを押すまで開始しません。");
    }

    public async Task DownloadAndApplyAsync(Action<int> progress, Action<string> beforeApply)
    {
        if (_manager is null || _pendingUpdate is null)
        {
            throw new InvalidOperationException("先に更新を確認してください。");
        }

        await _manager.DownloadUpdatesAsync(_pendingUpdate, progress);
        var targetRelease = _pendingUpdate.TargetFullRelease;
        beforeApply(targetRelease.Version.ToString());
        _manager.WaitExitThenApplyUpdates(targetRelease, silent: true, restart: true);
        Environment.Exit(0);
    }
}
