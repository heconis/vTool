using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class ExpressionEditorTests
{
    [Fact]
    public void Add_AssignsFirstAvailableAltNumberAndSelectsExpression()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);

        var updated = ExpressionEditor.Add(profile, "笑顔");

        var added = Assert.Single(updated.Expressions, item => item.Name == "笑顔");
        Assert.Equal(added.ExpressionId, updated.ActiveExpressionId);
        Assert.Equal("d2", added.Hotkey?.Key);
        Assert.Equal([HotkeyModifier.Alt], added.Hotkey?.Modifiers);
    }

    [Fact]
    public void Add_ReusesAnAvailableNumberWithoutChangingExistingAssignments()
    {
        var profile = ExpressionEditor.Add(
            CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow),
            "笑顔");
        profile = profile with { Expressions = [profile.Expressions[0], profile.Expressions[1] with { Hotkey = null }] };

        var updated = ExpressionEditor.Add(profile, "驚き");

        Assert.Equal("d2", updated.Expressions[^1].Hotkey?.Key);
        Assert.Equal("d1", updated.Expressions[0].Hotkey?.Key);
    }

    [Fact]
    public void Delete_LastExpressionIsRejected()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() =>
            ExpressionEditor.Delete(profile, profile.Expressions[0].ExpressionId));
    }

    [Fact]
    public void Delete_BaseExpressionPromotesFirstRemainingExpression()
    {
        var profile = ExpressionEditor.Add(
            CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow),
            "笑顔");

        var updated = ExpressionEditor.Delete(profile, profile.BaseExpressionId);

        Assert.Equal(updated.Expressions[0].ExpressionId, updated.BaseExpressionId);
        Assert.Equal(updated.Expressions[0].ExpressionId, updated.ActiveExpressionId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("通常")]
    public void Add_InvalidNameIsRejected(string name)
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);

        Assert.Throws<ArgumentException>(() => ExpressionEditor.Add(profile, name));
    }

    [Fact]
    public void AssignBlinkImage_EnablesBlinkAndPreservesOtherSlots()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        var normal = CreateAsset("normal.png");
        profile = ExpressionEditor.AssignImage(
            profile,
            profile.ActiveExpressionId,
            ExpressionImageRole.Normal,
            normal);
        var blink = CreateAsset("blink.png");

        var updated = ExpressionEditor.AssignImage(
            profile,
            profile.ActiveExpressionId,
            ExpressionImageRole.EyesClosedIdle,
            blink);

        Assert.True(updated.Motion.BlinkEnabled);
        Assert.Equal(normal.AssetId, updated.Expressions[0].Images.Normal);
        Assert.Equal(blink.AssetId, updated.Expressions[0].Images.EyesClosedIdle);
    }

    [Fact]
    public void ReplacingNormalInOneImageMode_PreservesPreviousImageForSpeaking()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        var initial = CreateAsset("initial.png");
        profile = ExpressionEditor.AssignImage(
            profile,
            profile.ActiveExpressionId,
            ExpressionImageRole.Normal,
            initial);

        var replacement = CreateAsset("closed.png");
        var updated = ExpressionEditor.AssignImage(
            profile,
            profile.ActiveExpressionId,
            ExpressionImageRole.Normal,
            replacement);

        Assert.Equal(replacement.AssetId, updated.Expressions[0].Images.Normal);
        Assert.Equal(initial.AssetId, updated.Expressions[0].Images.MouthStandard);
    }

    private static ManagedAsset CreateAsset(string name) => new()
    {
        AssetId = AssetId.New(),
        RelativePath = $"assets/{name}",
        OriginalFileName = name,
        MediaType = "image/png",
        Sha256 = new string('a', 64),
        PixelWidth = 128,
        PixelHeight = 128,
    };
}
