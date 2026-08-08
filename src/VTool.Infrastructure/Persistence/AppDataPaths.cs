using VTool.Core.Models;

namespace VTool.Infrastructure.Persistence;

public sealed class AppDataPaths
{
    public AppDataPaths(string? rootPath = null)
    {
        var requestedRoot = rootPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "vTool");
        RootPath = Path.GetFullPath(requestedRoot);
    }

    public string RootPath { get; }

    public string ApplicationSettingsPath => Path.Combine(RootPath, "application.json");

    public string ProfilesPath => Path.Combine(RootPath, "profiles");

    public string DraftsPath => Path.Combine(RootPath, "drafts");

    public string FirstRunDraftDirectory => Path.Combine(DraftsPath, "first-run");

    public string FirstRunDraftJsonPath => Path.Combine(FirstRunDraftDirectory, "draft.json");

    public string FirstRunDraftAssetsPath => Path.Combine(FirstRunDraftDirectory, "assets");

    public string MigrationPath => Path.Combine(RootPath, "migration");

    public string MigrationBackupsPath => Path.Combine(MigrationPath, "backups");

    public string LegacyMigrationResultPath => Path.Combine(MigrationPath, "legacy-v2-result.json");

    public string LegacySettingsDatabasePath => Path.Combine(RootPath, "settings.db");

    public string LogsPath => Path.Combine(RootPath, "logs");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootPath);
        Directory.CreateDirectory(ProfilesPath);
        Directory.CreateDirectory(DraftsPath);
        Directory.CreateDirectory(MigrationBackupsPath);
        Directory.CreateDirectory(LogsPath);
    }

    public string GetProfileDirectory(ProfileId profileId) =>
        Path.Combine(ProfilesPath, profileId.ToString());

    public string GetProfileJsonPath(ProfileId profileId) =>
        Path.Combine(GetProfileDirectory(profileId), "profile.json");

    public string GetProfileAssetsDirectory(ProfileId profileId) =>
        Path.Combine(GetProfileDirectory(profileId), "assets");

    public string ResolveContainedRelativePath(string containingDirectory, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containingDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        if (Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException("Path must be relative.", nameof(relativePath));
        }

        var root = Path.GetFullPath(containingDirectory);
        var resolved = Path.GetFullPath(relativePath, root);
        var relativeToRoot = Path.GetRelativePath(root, resolved);
        if (relativeToRoot.Equals("..", StringComparison.Ordinal)
            || relativeToRoot.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || Path.IsPathRooted(relativeToRoot))
        {
            throw new ArgumentException("Path must stay inside its managed directory.", nameof(relativePath));
        }

        return resolved;
    }
}
