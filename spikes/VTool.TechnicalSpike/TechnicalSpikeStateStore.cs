using System.IO;
using System.Reflection;
using System.Text.Json;

namespace VTool.TechnicalSpike;

internal sealed record TechnicalSpikeState(
    string PersistenceMarker,
    string UserValue,
    int LaunchCount,
    string FirstSeenVersion,
    string LastSeenVersion);

internal sealed class TechnicalSpikeStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public TechnicalSpikeStateStore(string? statePath = null)
    {
        StatePath = statePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "vTool",
            "technical-spike-update-state.json");
        Current = LoadAndRecordLaunch();
    }

    public string StatePath { get; }

    public TechnicalSpikeState Current { get; private set; }

    public void SaveUserValue(string value)
    {
        Current = Current with { UserValue = value };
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
        Save(next);
        return next;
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
