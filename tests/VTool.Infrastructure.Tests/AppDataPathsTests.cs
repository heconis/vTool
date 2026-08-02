using VTool.Core.Models;
using VTool.Infrastructure.Persistence;

namespace VTool.Infrastructure.Tests;

public sealed class AppDataPathsTests
{
    [Fact]
    public void EnsureCreated_CreatesRequiredFoundationDirectories()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);

        paths.EnsureCreated();

        Assert.True(Directory.Exists(paths.ProfilesPath));
        Assert.True(Directory.Exists(paths.DraftsPath));
        Assert.True(Directory.Exists(paths.MigrationBackupsPath));
        Assert.True(Directory.Exists(paths.LogsPath));
    }

    [Fact]
    public void ProfilePath_UsesLowercaseUuidDirectory()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        var id = new ProfileId(Guid.Parse("20B1796E-3AF0-4C0E-9043-7D216DE4D111"));

        var path = paths.GetProfileJsonPath(id);

        Assert.EndsWith(
            Path.Combine("20b1796e-3af0-4c0e-9043-7d216de4d111", "profile.json"),
            path,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("assets/../../outside.png")]
    public void ResolveContainedRelativePath_RejectsTraversal(string relativePath)
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);

        Assert.Throws<ArgumentException>(
            () => paths.ResolveContainedRelativePath(temporary.Path, relativePath));
    }

    [Fact]
    public void ResolveContainedRelativePath_AllowsManagedAsset()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);

        var resolved = paths.ResolveContainedRelativePath(temporary.Path, "assets/character.png");

        Assert.Equal(
            Path.Combine(temporary.Path, "assets", "character.png"),
            resolved);
    }
}
