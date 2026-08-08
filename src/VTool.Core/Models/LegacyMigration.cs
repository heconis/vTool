namespace VTool.Core.Models;

public sealed record LegacyMigrationPreview
{
    public required string SourceFingerprint { get; init; }

    public required long SourceSize { get; init; }

    public required DateTimeOffset SourceLastWriteTimeUtc { get; init; }

    public required int ExpressionCount { get; init; }

    public required int AvailableImageCount { get; init; }

    public required int MissingImageCount { get; init; }

    public IReadOnlyList<string> DetectedSettings { get; init; } = [];
}

public enum LegacyMigrationStatus
{
    Success,
    PartialSuccess,
    Failed,
}

public sealed record LegacyMigrationIssue
{
    public required string Code { get; init; }

    public required string ItemName { get; init; }

    public required string Reason { get; init; }
}

public sealed record LegacyMigrationResult
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public required string SourceFingerprint { get; init; }

    public required long SourceSize { get; init; }

    public required DateTimeOffset SourceLastWriteTimeUtc { get; init; }

    public required DateTimeOffset ImportedAtUtc { get; init; }

    public required string ImporterVersion { get; init; }

    public required LegacyMigrationStatus Status { get; init; }

    public required int RestoredExpressionCount { get; init; }

    public required int RestoredImageCount { get; init; }

    public IReadOnlyList<string> ReplacedSettings { get; init; } = [];

    public IReadOnlyList<LegacyMigrationIssue> Issues { get; init; } = [];

    public bool RequiresAudioReselection { get; init; } = true;
}

public sealed record LegacyProfileImport(
    CharacterProfile Profile,
    ManagedAsset NormalImage,
    string NormalImagePath,
    LegacyMigrationResult Result);
