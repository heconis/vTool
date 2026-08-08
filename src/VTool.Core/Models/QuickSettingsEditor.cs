using System.Globalization;

namespace VTool.Core.Models;

public static class QuickSettingsEditor
{
    public static CharacterProfile ReplaceActiveNormalImage(CharacterProfile profile, ManagedAsset asset)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(asset);
        var index = FindActiveExpressionIndex(profile);
        var expressions = profile.Expressions.ToArray();
        expressions[index] = expressions[index] with
        {
            Images = expressions[index].Images with { Normal = asset.AssetId },
        };
        return profile with
        {
            Assets = [.. profile.Assets.Where(item => item.AssetId != asset.AssetId), asset],
            Expressions = expressions,
        };
    }

    public static CharacterProfile SelectMicrophone(CharacterProfile profile, AudioInputDevice? microphone)
        => AudioSettingsEditor.SelectMicrophone(profile, microphone);

    public static string CreateOpaqueColor(byte red, byte green, byte blue) =>
        string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}FF");

    private static int FindActiveExpressionIndex(CharacterProfile profile)
    {
        for (var index = 0; index < profile.Expressions.Count; index++)
        {
            if (profile.Expressions[index].ExpressionId == profile.ActiveExpressionId)
            {
                return index;
            }
        }

        throw new InvalidOperationException("The active expression does not exist.");
    }
}
