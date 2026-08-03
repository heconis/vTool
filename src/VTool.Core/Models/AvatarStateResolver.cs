namespace VTool.Core.Models;

public enum MouthPose
{
    Silent,
    Small,
    Standard,
    Large,
}

public sealed record ResolvedAvatarImage(
    ExpressionId ExpressionId,
    AssetId? AssetId,
    MouthPose MouthPose,
    bool Blinking,
    bool UsedExpressionFallback);

public static class AvatarStateResolver
{
    public static ResolvedAvatarImage Resolve(
        CharacterProfile profile,
        MouthPose mouthPose,
        bool blinking,
        Func<AssetId, bool> isAssetAvailable)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(isAssetAvailable);
        var selected = profile.Expressions.FirstOrDefault(item => item.ExpressionId == profile.ActiveExpressionId);
        var display = FindDisplayExpression(profile, selected, isAssetAvailable);
        if (display is null)
        {
            return new ResolvedAvatarImage(
                profile.ActiveExpressionId,
                null,
                mouthPose,
                blinking,
                UsedExpressionFallback: true);
        }

        var mouthAsset = ResolveMouth(display.Images, mouthPose, isAssetAvailable);
        var resolved = blinking
            ? ResolveBlink(display.Images, mouthPose, mouthAsset, isAssetAvailable)
            : mouthAsset;
        return new ResolvedAvatarImage(
            display.ExpressionId,
            resolved,
            mouthPose,
            blinking,
            selected?.ExpressionId != display.ExpressionId);
    }

    private static Expression? FindDisplayExpression(
        CharacterProfile profile,
        Expression? selected,
        Func<AssetId, bool> available)
    {
        if (HasAvailableNormal(selected, available))
        {
            return selected;
        }

        var baseline = profile.Expressions.FirstOrDefault(item => item.ExpressionId == profile.BaseExpressionId);
        if (HasAvailableNormal(baseline, available))
        {
            return baseline;
        }

        return profile.Expressions.FirstOrDefault(item => HasAvailableNormal(item, available));
    }

    private static AssetId? ResolveMouth(
        ExpressionImages images,
        MouthPose pose,
        Func<AssetId, bool> available)
    {
        var candidates = pose switch
        {
            MouthPose.Silent => new[] { images.Normal },
            MouthPose.Small => new[] { images.MouthSmall, images.MouthStandard, images.MouthLarge, images.Normal },
            MouthPose.Standard => new[] { images.MouthStandard, images.MouthSmall, images.MouthLarge, images.Normal },
            MouthPose.Large => new[] { images.MouthLarge, images.MouthStandard, images.MouthSmall, images.Normal },
            _ => throw new ArgumentOutOfRangeException(nameof(pose)),
        };
        return candidates.FirstOrDefault(candidate => candidate is { } id && available(id));
    }

    private static AssetId? ResolveBlink(
        ExpressionImages images,
        MouthPose pose,
        AssetId? currentMouth,
        Func<AssetId, bool> available)
    {
        AssetId?[] candidates = pose == MouthPose.Silent
            ? [images.EyesClosedIdle, images.Normal]
            : [images.EyesClosedSpeaking, images.EyesClosedIdle, currentMouth];
        return candidates.FirstOrDefault(candidate => candidate is { } id && available(id));
    }

    private static bool HasAvailableNormal(Expression? expression, Func<AssetId, bool> available) =>
        expression?.Images.Normal is { } assetId && available(assetId);
}
