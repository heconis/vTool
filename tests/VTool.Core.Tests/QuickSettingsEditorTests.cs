using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class QuickSettingsEditorTests
{
    [Fact]
    public void ReplaceActiveNormalImage_PreservesSourceAndAssignsNewAsset()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        var asset = CreateAsset();

        var updated = QuickSettingsEditor.ReplaceActiveNormalImage(profile, asset);

        Assert.Empty(profile.Assets);
        Assert.Contains(asset, updated.Assets);
        Assert.Equal(asset.AssetId, updated.Expressions[0].Images.Normal);
    }

    [Fact]
    public void SelectDefaultMicrophone_DoesNotPersistMachineSpecificId()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);

        var updated = QuickSettingsEditor.SelectMicrophone(
            profile,
            new AudioInputDevice("endpoint-1", "既定のマイク", true));

        Assert.Equal(AudioEndpointSelection.SystemDefault, updated.Audio.Microphone.Selection);
        Assert.Null(updated.Audio.Microphone.EndpointId);
        Assert.Equal("既定のマイク", updated.Audio.Microphone.DisplayName);
    }

    [Fact]
    public void ClearMicrophone_MarksItNotConfigured()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);

        var updated = QuickSettingsEditor.SelectMicrophone(profile, null);

        Assert.Equal(AudioEndpointSelection.NotConfigured, updated.Audio.Microphone.Selection);
    }

    [Fact]
    public void CreateOpaqueColor_UsesProfileFormat()
    {
        Assert.Equal("#0C80FFFF", QuickSettingsEditor.CreateOpaqueColor(12, 128, 255));
    }

    private static ManagedAsset CreateAsset() => new()
    {
        AssetId = AssetId.New(),
        RelativePath = "assets/image.png",
        OriginalFileName = "image.png",
        MediaType = "image/png",
        Sha256 = new string('a', 64),
        PixelWidth = 128,
        PixelHeight = 128,
    };
}
