using Microsoft.Data.Sqlite;
using VTool.Core.Models;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Migration;
using VTool.Infrastructure.Persistence;
using VTool.Infrastructure.Setup;

namespace VTool.Infrastructure.Tests;

public sealed class LegacyMigrationTests
{
    [Fact]
    public async Task Detect_ReadsSupportedDatabaseWithoutChangingSource()
    {
        using var temporary = new TemporaryDirectory();
        var databasePath = await CreateLegacyDatabaseAsync(temporary.Path);
        var before = Capture(databasePath);

        var preview = await new LegacySettingsReader().DetectAsync(databasePath);

        Assert.NotNull(preview);
        Assert.Equal(5, preview.ExpressionCount);
        Assert.Equal(30, preview.AvailableImageCount);
        Assert.Equal(0, preview.MissingImageCount);
        Assert.Equal(before, Capture(databasePath));
    }

    [Fact]
    public async Task Import_StagesFiveExpressionsAndPreservesLegacyDatabase()
    {
        using var temporary = new TemporaryDirectory();
        var databasePath = await CreateLegacyDatabaseAsync(temporary.Path);
        var before = Capture(databasePath);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "v3"));
        paths.EnsureCreated();
        var service = new LegacyMigrationService(
            paths,
            new LegacySettingsReader(),
            new ManagedImageImporter(),
            () => new DateTimeOffset(2026, 8, 8, 12, 0, 0, TimeSpan.Zero));

        var imported = await service.ImportAsync(databasePath);

        Assert.Equal(LegacyMigrationStatus.Success, imported.Result.Status);
        Assert.Equal(5, imported.Profile.Expressions.Count);
        Assert.Equal(6, imported.Profile.Assets.Count);
        Assert.Equal(imported.Profile.Expressions[1].ExpressionId, imported.Profile.ActiveExpressionId);
        Assert.Equal("#0A141EFF", imported.Profile.Display.BackgroundColor);
        Assert.Equal(BackgroundMode.Transparent, imported.Profile.Display.BackgroundMode);
        Assert.Equal(0.20, imported.Profile.Audio.Thresholds.Small);
        Assert.Equal(0.45, imported.Profile.Audio.Thresholds.Standard);
        Assert.Equal(0.80, imported.Profile.Audio.Thresholds.Large);
        Assert.Equal(AudioEndpointSelection.NotConfigured, imported.Profile.Audio.Microphone.Selection);
        Assert.True(File.Exists(imported.NormalImagePath));
        Assert.True(File.Exists(paths.GetProfileJsonPath(imported.Profile.ProfileId)));
        Assert.True(File.Exists(paths.LegacyMigrationResultPath));
        Assert.Empty(Directory.GetDirectories(paths.MigrationPath, "staging-*"));
        Assert.Equal(before, Capture(databasePath));
    }

    [Fact]
    public async Task Import_WithoutAnyNormalImageFailsWithoutCommittingProfile()
    {
        using var temporary = new TemporaryDirectory();
        var databasePath = await CreateLegacyDatabaseAsync(temporary.Path, includeNormalImages: false);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "v3"));
        paths.EnsureCreated();
        var service = new LegacyMigrationService(
            paths,
            new LegacySettingsReader(),
            new ManagedImageImporter());

        var exception = await Assert.ThrowsAsync<LegacyMigrationException>(
            () => service.ImportAsync(databasePath));

        Assert.Equal(LegacyMigrationStatus.Failed, exception.Result.Status);
        Assert.Empty(Directory.GetDirectories(paths.ProfilesPath));
        Assert.Empty(Directory.GetDirectories(paths.MigrationPath, "staging-*"));
    }

    [Fact]
    public async Task FirstRunSetup_ImportsLegacyProfileThenOnlyReplacesMicrophoneSelection()
    {
        using var temporary = new TemporaryDirectory();
        var root = Path.Combine(temporary.Path, "app-data");
        Directory.CreateDirectory(root);
        var databasePath = await CreateLegacyDatabaseAsync(root);
        var before = Capture(databasePath);
        var paths = new AppDataPaths(root);
        paths.EnsureCreated();
        using var applicationRepository = new ApplicationSettingsRepository(paths);
        var profileRepository = new ProfileRepository(paths);
        using var setup = new FirstRunSetupService(
            paths,
            applicationRepository,
            profileRepository,
            new ManagedImageImporter());
        var application = ApplicationSettings.CreateDefault();
        var draft = await setup.LoadDraftAsync();

        var preview = await setup.DetectLegacySettingsAsync(draft, application);
        var migration = await setup.ImportLegacySettingsAsync(draft, application);
        var completion = await setup.CompleteAsync(
            migration.Draft,
            migration.ApplicationSettings,
            skipMicrophone: true);

        Assert.NotNull(preview);
        Assert.Equal(5, completion.Profile.Expressions.Count);
        Assert.Equal(6, completion.Profile.Assets.Count);
        Assert.Equal(AudioEndpointSelection.NotConfigured, completion.Profile.Audio.Microphone.Selection);
        Assert.True(completion.ApplicationSettings.Setup.Completed);
        Assert.Equal(LegacyImportDecision.Accepted, completion.ApplicationSettings.LegacyImport.Decision);
        Assert.Equal(before, Capture(databasePath));
    }

    [Theory]
    [InlineData(LegacyImportDecision.Accepted)]
    [InlineData(LegacyImportDecision.Declined)]
    public async Task DetectLegacySettings_ReconsidersPreviousDecisionOnlyForExplicitRestart(
        LegacyImportDecision previousDecision)
    {
        using var temporary = new TemporaryDirectory();
        var root = Path.Combine(temporary.Path, "app-data");
        Directory.CreateDirectory(root);
        await CreateLegacyDatabaseAsync(root);
        var paths = new AppDataPaths(root);
        paths.EnsureCreated();
        using var applicationRepository = new ApplicationSettingsRepository(paths);
        using var setup = new FirstRunSetupService(
            paths,
            applicationRepository,
            new ProfileRepository(paths),
            new ManagedImageImporter());
        var application = ApplicationSettings.CreateDefault() with
        {
            LegacyImport = new LegacyImportState { Decision = previousDecision },
        };
        var draft = await setup.LoadDraftAsync();

        var normalStartup = await setup.DetectLegacySettingsAsync(draft, application);
        var explicitRestart = await setup.DetectLegacySettingsAsync(
            draft,
            application,
            reconsiderPreviousDecision: true);

        Assert.Null(normalStartup);
        Assert.NotNull(explicitRestart);
    }

    [Fact]
    public async Task Import_RealLegacyDatabaseCopyWhenPathIsProvided()
    {
        var sourcePath = Environment.GetEnvironmentVariable("VTOOL_LEGACY_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return;
        }

        using var temporary = new TemporaryDirectory();
        var sourceBefore = Capture(sourcePath);
        var copyPath = Path.Combine(temporary.Path, "settings-copy.db");
        File.Copy(sourcePath, copyPath);
        var copyBefore = Capture(copyPath);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "v3"));
        paths.EnsureCreated();
        var service = new LegacyMigrationService(
            paths,
            new LegacySettingsReader(),
            new ManagedImageImporter());

        var imported = await service.ImportAsync(copyPath);

        Assert.True(imported.Profile.Expressions.Count > 0);
        Assert.NotNull(imported.Profile.Expressions.FirstOrDefault(expression => expression.Images.Normal is not null));
        Assert.True(File.Exists(imported.NormalImagePath));
        Assert.Equal(copyBefore, Capture(copyPath));
        Assert.Equal(sourceBefore, Capture(sourcePath));
    }

    private static async Task<string> CreateLegacyDatabaseAsync(
        string directory,
        bool includeNormalImages = true)
    {
        var path = Path.Combine(directory, "settings.db");
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Pooling = false,
            }.ToString());
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE settings (id INTEGER PRIMARY KEY, key TEXT, val TEXT);
                CREATE TABLE tabs (id INTEGER PRIMARY KEY, small_mouse TEXT, large_mouse TEXT);
                CREATE TABLE image_datas (id INTEGER PRIMARY KEY, key TEXT, tab_num TEXT, file_path TEXT);
                CREATE TABLE base64 (id INTEGER PRIMARY KEY, name TEXT, type TEXT, base64 TEXT);
                INSERT INTO settings (key, val) VALUES
                    ('tab_num', '2'),
                    ('small_volume_threshold', '20'),
                    ('volume_threshold', '45'),
                    ('large_volume_threshold', '80'),
                    ('is_decay', 'True'),
                    ('blink_num', '4'),
                    ('breathing', 'True'),
                    ('breath_num', '2'),
                    ('background_color', '10.0, 20.0, 30.0, 255.0'),
                    ('transparent', 'True');
                """;
            await command.ExecuteNonQueryAsync();
        }

        var roles = includeNormalImages
            ? new[] { "oc", "ms", "oo", "ml", "cc", "co" }
            : new[] { "ms", "oo", "ml", "cc", "co" };
        foreach (var role in roles)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO base64 (name, type, base64) VALUES ($name, 'image', $data)";
            command.Parameters.AddWithValue("$name", role);
            command.Parameters.AddWithValue("$data", Convert.ToBase64String(TestImage.PngBytes));
            await command.ExecuteNonQueryAsync();
        }

        for (var tab = 1; tab <= 5; tab++)
        {
            await using (var command = connection.CreateCommand())
            {
                command.CommandText =
                    "INSERT INTO tabs (id, small_mouse, large_mouse) VALUES ($id, 'True', 'True')";
                command.Parameters.AddWithValue("$id", tab);
                await command.ExecuteNonQueryAsync();
            }

            foreach (var role in roles)
            {
                await using var command = connection.CreateCommand();
                command.CommandText =
                    "INSERT INTO image_datas (key, tab_num, file_path) VALUES ($role, $tab, $role)";
                command.Parameters.AddWithValue("$role", role);
                command.Parameters.AddWithValue("$tab", tab.ToString());
                await command.ExecuteNonQueryAsync();
            }
        }

        await connection.CloseAsync();
        return path;
    }

    private static FileSnapshot Capture(string path)
    {
        var info = new FileInfo(path);
        return new FileSnapshot(
            info.Length,
            info.LastWriteTimeUtc,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))));
    }

    private sealed record FileSnapshot(long Size, DateTime LastWriteTimeUtc, string Sha256);
}
