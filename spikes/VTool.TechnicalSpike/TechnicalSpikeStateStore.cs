using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace VTool.TechnicalSpike;

internal sealed record TechnicalSpikeState(
    string PersistenceMarker,
    string UserValue,
    int LaunchCount,
    string FirstSeenVersion,
    string LastSeenVersion,
    string? PendingUpdateVersion = null,
    string? UpdateResultMessage = null);

internal sealed class TechnicalSpikeStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public TechnicalSpikeStateStore(string? statePath = null, string? currentPackageVersion = null)
    {
        StatePath = statePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "vTool",
            "technical-spike-update-state.json");
        CurrentPackageVersion = currentPackageVersion ?? GetCurrentPackageVersion();
        Current = LoadAndRecordLaunch();
    }

    public string StatePath { get; }

    public string CurrentPackageVersion { get; }

    public TechnicalSpikeState Current { get; private set; }

    public void SaveUserValue(string value)
    {
        Current = Current with { UserValue = value };
        Save(Current);
    }

    public void RecordUpdateAttempt(string targetVersion)
    {
        Current = Current with
        {
            PendingUpdateVersion = targetVersion,
            UpdateResultMessage = null,
        };
        Save(Current);
    }

    private TechnicalSpikeState LoadAndRecordLaunch()
    {
        var version = typeof(TechnicalSpikeStateStore).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            ?? "unknown";
        TechnicalSpikeState? existing = null;

        try
        {
            if (File.Exists(StatePath))
            {
                existing = JsonSerializer.Deserialize<TechnicalSpikeState>(File.ReadAllText(StatePath));
            }
        }
        catch
        {
            // A corrupt diagnostic state must not prevent the application from starting.
        }

        var next = existing is null
            ? new TechnicalSpikeState(
                Guid.NewGuid().ToString("N"),
                "更新前にこの文字を変更してください",
                1,
                version,
                version)
            : existing with
            {
                LaunchCount = existing.LaunchCount + 1,
                LastSeenVersion = version,
            };
        if (next.PendingUpdateVersion is { } pendingVersion)
        {
            var updateSucceeded = IsVersionAtLeast(CurrentPackageVersion, pendingVersion);
            next = next with
            {
                PendingUpdateVersion = null,
                UpdateResultMessage = updateSucceeded
                    ? $"v{CurrentPackageVersion}へのアップデートが完了しました。"
                    : $"v{pendingVersion}へアップデートできませんでした。現在のv{CurrentPackageVersion}で動作しています。",
            };
        }

        Save(next);
        return next;
    }

    private static string GetCurrentPackageVersion()
    {
        var processPath = Environment.ProcessPath;
        if (processPath is not null)
        {
            var fileVersion = FileVersionInfo.GetVersionInfo(processPath).FileVersion;
            if (!string.IsNullOrWhiteSpace(fileVersion))
            {
                return fileVersion;
            }
        }

        return "unknown";
    }

    private static bool IsVersionAtLeast(string currentVersion, string targetVersion)
    {
        static string RemoveSuffix(string value) => value.Split(['-', '+'], 2)[0];

        return Version.TryParse(RemoveSuffix(currentVersion), out var current)
            && Version.TryParse(RemoveSuffix(targetVersion), out var target)
            && current >= target;
    }

    private void Save(TechnicalSpikeState state)
    {
        var directory = Path.GetDirectoryName(StatePath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = StatePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(temporaryPath, StatePath, true);
    }
}
