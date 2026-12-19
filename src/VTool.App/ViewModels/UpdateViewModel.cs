using VTool.App.Services;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;

namespace VTool.App.ViewModels;

public sealed class UpdateViewModel : ObservableObject, IDisposable
{
    public event EventHandler<ApplicationUpdateCheckResult>? UpdateAvailable;

    public event EventHandler? UpdateApplyRequested;

    private readonly SettingsSaveCoordinator _saves;
    private readonly RollingFileLogger _logger;
    private readonly IApplicationUpdateService _updateService;
    private ApplicationUpdateCheckResult? _lastUpdateCheck;
    private CancellationTokenSource? _updateCancellation;
    private bool _isCheckingForUpdates;
    private bool _isDownloadingUpdate;
    private int _updateProgress;
    private string _updateStatusText = "アップデートを確認できます";
    private string? _updateErrorDetails;

    internal UpdateViewModel(SettingsSaveCoordinator saves, IApplicationUpdateService updateService, RollingFileLogger logger)
    {
        _saves = saves;
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _logger = logger;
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
            if (!await _saves.SaveProfileAsync(_updateCancellation.Token).ConfigureAwait(true)
                || !await _saves.SaveSettingsAsync(_updateCancellation.Token).ConfigureAwait(true))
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
            _saves.Settings = _saves.Settings with
            {
                Update = _saves.Settings.Update with
                {
                    PendingTargetVersion = targetVersion,
                    LastResult = "applying",
                },
            };
            if (!await _saves.SaveSettingsAsync(_updateCancellation.Token).ConfigureAwait(true))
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

    public void Dispose()
    {
        _updateCancellation?.Cancel();
        _updateCancellation?.Dispose();
    }

    private void RestorePersistedUpdateState()
    {
        UpdateStatusText = _saves.Settings.Update.LastResult switch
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
        var pending = _saves.Settings.Update.PendingTargetVersion;
        if (string.IsNullOrWhiteSpace(pending))
        {
            return;
        }

        var succeeded = string.Equals(
            NormalizeVersion(pending),
            NormalizeVersion(_updateService.CurrentVersion),
            StringComparison.OrdinalIgnoreCase);
        _saves.Settings = _saves.Settings with
        {
            Update = _saves.Settings.Update with
            {
                PendingTargetVersion = null,
                LastResult = succeeded ? "updated" : "apply-failed",
            },
        };
        UpdateStatusText = succeeded
            ? $"v{_updateService.CurrentVersion}へのアップデートが完了しました"
            : "アップデートできませんでした。現在のバージョンで動作しています。";
        await _saves.SaveSettingsAsync(cancellationToken).ConfigureAwait(true);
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
            _saves.Settings = _saves.Settings with
            {
                Update = _saves.Settings.Update with
                {
                    LastCheckedAtUtc = DateTimeOffset.UtcNow,
                    PendingTargetVersion = null,
                    LastResult = resultCode,
                },
            };
            await _saves.SaveSettingsAsync(cancellationToken).ConfigureAwait(true);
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
        _saves.Settings = _saves.Settings with
        {
            Update = _saves.Settings.Update with
            {
                LastCheckedAtUtc = DateTimeOffset.UtcNow,
                LastResult = result,
            },
        };
        await _saves.SaveSettingsAsync(cancellationToken).ConfigureAwait(true);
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
}
