namespace VTool.Core.Models;

public sealed record ApplicationSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public ProfileId? CurrentProfileId { get; init; }

    public SetupState Setup { get; init; } = new();

    public WindowPlacement OutputWindow { get; init; } = WindowPlacement.CreateDefault();

    public SettingsWindowState SettingsWindow { get; init; } = new();

    public UpdateState Update { get; init; } = new();

    public LegacyImportState LegacyImport { get; init; } = new();

    public static ApplicationSettings CreateDefault() => new();
}

public sealed record SetupState
{
    public bool Completed { get; init; }

    public SetupStep LastStep { get; init; } = SetupStep.Image;

    public bool SettingsEntryHintShown { get; init; }
}

public enum SetupStep
{
    LegacyImport,
    Image,
    Microphone,
}

public sealed record WindowPlacement
{
    public double Left { get; init; } = 120;

    public double Top { get; init; } = 80;

    public double Width { get; init; } = 960;

    public double Height { get; init; } = 720;

    public bool Maximized { get; init; }

    public string? MonitorDeviceName { get; init; }

    public static WindowPlacement CreateDefault() => new();
}

public sealed record SettingsWindowState
{
    public SettingsSection LastSection { get; init; } = SettingsSection.Easy;

    public AdvancedSettingsSection LastAdvancedSection { get; init; } = AdvancedSettingsSection.Audio;
}

public enum SettingsSection
{
    Easy,
    Expressions,
    BackgroundDisplay,
    Advanced,
    About,
}

public enum AdvancedSettingsSection
{
    Audio,
    Motion,
    Hotkeys,
    Application,
}

public sealed record UpdateState
{
    public DateTimeOffset? LastCheckedAtUtc { get; init; }

    public string? PendingTargetVersion { get; init; }

    public string? LastResult { get; init; }
}

public sealed record LegacyImportState
{
    public LegacyImportDecision Decision { get; init; } = LegacyImportDecision.NotAsked;

    public string? SourceFingerprint { get; init; }

    public string? LastResult { get; init; }
}

public enum LegacyImportDecision
{
    NotAsked,
    Accepted,
    Declined,
}
