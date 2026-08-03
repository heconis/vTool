using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class AvatarStateResolverTests
{
    [Fact]
    public void StandardMouth_PrefersSmallBeforeLargeWhenStandardIsMissing()
    {
        var normal = AssetId.New();
        var small = AssetId.New();
        var large = AssetId.New();
        var profile = CreateProfile(new ExpressionImages
        {
            Normal = normal,
            MouthSmall = small,
            MouthLarge = large,
        });

        var result = AvatarStateResolver.Resolve(profile, MouthPose.Standard, false, _ => true);

        Assert.Equal(small, result.AssetId);
    }

    [Fact]
    public void SpeakingBlink_FallsBackToIdleBlinkThenCurrentMouth()
    {
        var normal = AssetId.New();
        var mouth = AssetId.New();
        var idleBlink = AssetId.New();
        var profile = CreateProfile(new ExpressionImages
        {
            Normal = normal,
            MouthStandard = mouth,
            EyesClosedIdle = idleBlink,
        });

        var result = AvatarStateResolver.Resolve(profile, MouthPose.Standard, true, _ => true);

        Assert.Equal(idleBlink, result.AssetId);
    }

    [Fact]
    public void ValidSelectedExpressionNeverBorrowsOptionalImagesFromAnotherExpression()
    {
        var baseNormal = AssetId.New();
        var baseMouth = AssetId.New();
        var selectedNormal = AssetId.New();
        var profile = CreateProfile(new ExpressionImages { Normal = baseNormal, MouthLarge = baseMouth });
        profile = ExpressionEditor.Add(profile, "笑顔");
        var selected = profile.Expressions[^1] with { Images = new ExpressionImages { Normal = selectedNormal } };
        profile = profile with { Expressions = [profile.Expressions[0], selected] };

        var result = AvatarStateResolver.Resolve(profile, MouthPose.Large, false, _ => true);

        Assert.Equal(selectedNormal, result.AssetId);
        Assert.False(result.UsedExpressionFallback);
    }

    [Fact]
    public void MissingSelectedNormal_FallsBackToBaseExpression()
    {
        var baseNormal = AssetId.New();
        var profile = CreateProfile(new ExpressionImages { Normal = baseNormal });
        profile = ExpressionEditor.Add(profile, "未設定");

        var result = AvatarStateResolver.Resolve(profile, MouthPose.Silent, false, _ => true);

        Assert.Equal(baseNormal, result.AssetId);
        Assert.True(result.UsedExpressionFallback);
    }

    private static CharacterProfile CreateProfile(ExpressionImages images)
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        return profile with { Expressions = [profile.Expressions[0] with { Images = images }] };
    }
}
