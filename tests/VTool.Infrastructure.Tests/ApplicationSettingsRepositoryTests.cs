using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Persistence;

namespace VTool.Infrastructure.Tests;

public sealed class ApplicationSettingsRepositoryTests
{
    [Fact]
    public async Task MissingFile_ReturnsDefaultsWithoutWriting()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        using var repository = new ApplicationSettingsRepository(paths);

        var result = await repository.LoadAsync();

        Assert.Equal(RepositoryLoadSource.Defaults, result.Source);
        Assert.True(result.WasMissing);
        Assert.False(File.Exists(paths.ApplicationSettingsPath));
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsSettingsAndUsesStringIds()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        using var repository = new ApplicationSettingsRepository(paths);
        var profileId = new ProfileId(Guid.Parse("20B1796E-3AF0-4C0E-9043-7D216DE4D111"));
        var settings = ApplicationSettings.CreateDefault() with
        {
            CurrentProfileId = profileId,
            Setup = new SetupState
            {
                Completed = true,
                LastStep = SetupStep.Microphone,
                SettingsEntryHintShown = true,
            },
        };

        await repository.SaveAsync(settings);
        var loaded = await repository.LoadAsync();
        var json = await File.ReadAllTextAsync(paths.ApplicationSettingsPath);

        Assert.Equal(RepositoryLoadSource.Primary, loaded.Source);
        Assert.Equal(settings, loaded.Value);
        Assert.Contains($"\"currentProfileId\": \"{profileId}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"lastStep\": \"microphone\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CorruptPrimary_LoadsPreviousBackup()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        using var repository = new ApplicationSettingsRepository(paths);
        var first = ApplicationSettings.CreateDefault();
        var second = first with
        {
            OutputWindow = first.OutputWindow with { Width = 1280 },
        };
        await repository.SaveAsync(first);
        await repository.SaveAsync(second);
        await File.WriteAllTextAsync(paths.ApplicationSettingsPath, "{not-json");

        var loaded = await repository.LoadAsync();

        Assert.Equal(RepositoryLoadSource.Backup, loaded.Source);
        Assert.Equal(first, loaded.Value);
        Assert.Equal("jsonInvalid", loaded.DiagnosticCode);
    }

    [Fact]
    public async Task CorruptPrimaryAndBackup_ReturnsDefaultsWithoutOverwritingFiles()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        await File.WriteAllTextAsync(paths.ApplicationSettingsPath, "broken-primary");
        await File.WriteAllTextAsync($"{paths.ApplicationSettingsPath}.bak", "broken-backup");
        using var repository = new ApplicationSettingsRepository(paths);

        var loaded = await repository.LoadAsync();

        Assert.Equal(RepositoryLoadSource.Defaults, loaded.Source);
        Assert.False(loaded.WasMissing);
        Assert.Equal("broken-primary", await File.ReadAllTextAsync(paths.ApplicationSettingsPath));
        Assert.Equal("broken-backup", await File.ReadAllTextAsync($"{paths.ApplicationSettingsPath}.bak"));
    }

    [Fact]
    public async Task FailedCommit_LeavesLastGoodSettingsUntouched()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        var original = ApplicationSettings.CreateDefault();
        using (var repository = new ApplicationSettingsRepository(paths))
        {
            await repository.SaveAsync(original);
        }

        var before = await File.ReadAllTextAsync(paths.ApplicationSettingsPath);
        using var failingRepository = new ApplicationSettingsRepository(paths, new FailingCommitter());
        var changed = original with
        {
            OutputWindow = original.OutputWindow with { Width = 1440 },
        };

        await Assert.ThrowsAsync<IOException>(() => failingRepository.SaveAsync(changed));

        Assert.Equal(before, await File.ReadAllTextAsync(paths.ApplicationSettingsPath));
        Assert.Empty(Directory.EnumerateFiles(temporary.Path, "*.tmp-*"));
    }

    [Fact]
    public async Task NewerSchema_ReturnsDefaultsWithoutDowngradingFile()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        using var repository = new ApplicationSettingsRepository(paths);
        await repository.SaveAsync(ApplicationSettings.CreateDefault());
        var newerJson = (await File.ReadAllTextAsync(paths.ApplicationSettingsPath))
            .Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal);
        await File.WriteAllTextAsync(paths.ApplicationSettingsPath, newerJson);

        var loaded = await repository.LoadAsync();

        Assert.Equal(RepositoryLoadSource.Defaults, loaded.Source);
        Assert.False(loaded.WasMissing);
        Assert.Equal(newerJson, await File.ReadAllTextAsync(paths.ApplicationSettingsPath));
    }

    [Fact]
    public async Task ConcurrentSaves_AreSerializedAndLeaveValidJson()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        using var repository = new ApplicationSettingsRepository(paths);
        var settings = ApplicationSettings.CreateDefault();

        var saves = Enumerable.Range(1, 10).Select(width =>
            repository.SaveAsync(settings with
            {
                OutputWindow = settings.OutputWindow with { Width = 900 + width },
            }));
        await Task.WhenAll(saves);
        var loaded = await repository.LoadAsync();

        Assert.Equal(RepositoryLoadSource.Primary, loaded.Source);
        Assert.InRange(loaded.Value.OutputWindow.Width, 901, 910);
        Assert.Empty(Directory.EnumerateFiles(temporary.Path, "*.tmp-*"));
    }

    private sealed class FailingCommitter : IAtomicFileCommitter
    {
        public void Commit(string temporaryPath, string targetPath, string backupPath) =>
            throw new IOException("Simulated commit failure.");
    }
}
