using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Persistence;

namespace VTool.Infrastructure.Tests;

public sealed class ProfileRepositoryTests
{
    [Fact]
    public async Task SaveAndLoad_RoundTripsManagedAssetReferences()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        var repository = new ProfileRepository(paths);
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        var assetId = AssetId.New();
        var asset = new ManagedAsset
        {
            AssetId = assetId,
            RelativePath = $"assets/{assetId}.png",
            OriginalFileName = "character.png",
            MediaType = "image/png",
            Sha256 = new string('a', 64),
            PixelWidth = 1200,
            PixelHeight = 1600,
        };
        var expression = profile.Expressions[0] with
        {
            Images = new ExpressionImages { Normal = assetId },
        };
        profile = profile with
        {
            Assets = [asset],
            Expressions = [expression],
        };

        await repository.SaveAsync(profile);
        var loaded = await repository.LoadAsync(
            profile.ProfileId,
            () => CharacterProfile.CreateDefault("予備", DateTimeOffset.UtcNow));

        Assert.Equal(RepositoryLoadSource.Primary, loaded.Source);
        Assert.Equal(profile.ProfileId, loaded.Value.ProfileId);
        Assert.Equal(asset, Assert.Single(loaded.Value.Assets));
        Assert.Equal(assetId, Assert.Single(loaded.Value.Expressions).Images.Normal);
    }

    [Fact]
    public async Task ProfileInWrongDirectory_IsNotAccepted()
    {
        using var temporary = new TemporaryDirectory();
        var paths = new AppDataPaths(temporary.Path);
        var repository = new ProfileRepository(paths);
        var stored = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        await repository.SaveAsync(stored);
        var otherId = ProfileId.New();
        Directory.CreateDirectory(paths.GetProfileDirectory(otherId));
        File.Copy(
            paths.GetProfileJsonPath(stored.ProfileId),
            paths.GetProfileJsonPath(otherId));

        var fallback = CharacterProfile.CreateDefault("予備", DateTimeOffset.UtcNow) with
        {
            ProfileId = otherId,
        };
        var loaded = await repository.LoadAsync(otherId, () => fallback);

        Assert.Equal(RepositoryLoadSource.Defaults, loaded.Source);
        Assert.False(loaded.WasMissing);
        Assert.Equal(otherId, loaded.Value.ProfileId);
    }
}
