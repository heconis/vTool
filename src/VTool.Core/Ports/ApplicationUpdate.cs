namespace VTool.Core.Ports;

public enum ApplicationUpdateAvailability
{
    NotInstalled,
    Latest,
    Available,
}

public sealed record ApplicationUpdateCheckResult(
    ApplicationUpdateAvailability Availability,
    string CurrentVersion,
    string? AvailableVersion = null,
    string? ReleaseNotes = null,
    long DownloadSize = 0);

public interface IApplicationUpdateService
{
    string CurrentVersion { get; }

    bool IsInstalled { get; }

    Task<ApplicationUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default);

    Task DownloadAsync(
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default);

    void BeginApplyAndRestart();
}
