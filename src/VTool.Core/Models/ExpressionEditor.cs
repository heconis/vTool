namespace VTool.Core.Models;

public enum ExpressionImageRole
{
    Normal,
    MouthSmall,
    MouthStandard,
    MouthLarge,
    EyesClosedIdle,
    EyesClosedSpeaking,
}

public static class ExpressionEditor
{
    private static readonly string[] DefaultHotkeyKeys =
        ["d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8", "d9", "d0"];

    public static CharacterProfile Add(CharacterProfile profile, string name)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalizedName = ValidateName(profile, name);
        var expression = new Expression
        {
            ExpressionId = ExpressionId.New(),
            Name = normalizedName,
            SortOrder = profile.Expressions.Count,
            Hotkey = FindAvailableDefaultHotkey(profile.Expressions),
        };
        return profile with
        {
            ActiveExpressionId = expression.ExpressionId,
            Expressions = [.. profile.Expressions, expression],
        };
    }

    public static CharacterProfile Rename(CharacterProfile profile, ExpressionId expressionId, string name)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalizedName = ValidateName(profile, name, expressionId);
        return profile with
        {
            Expressions = profile.Expressions
                .Select(item => item.ExpressionId == expressionId ? item with { Name = normalizedName } : item)
                .ToArray(),
        };
    }

    public static CharacterProfile Delete(CharacterProfile profile, ExpressionId expressionId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Expressions.Count <= 1)
        {
            throw new InvalidOperationException("At least one expression must remain.");
        }

        if (!profile.Expressions.Any(item => item.ExpressionId == expressionId))
        {
            throw new ArgumentException("The expression does not exist.", nameof(expressionId));
        }

        var remaining = profile.Expressions
            .Where(item => item.ExpressionId != expressionId)
            .Select((item, index) => item with { SortOrder = index })
            .ToArray();
        var preferred = remaining.FirstOrDefault(item => string.Equals(item.Name, "通常", StringComparison.Ordinal))
            ?? remaining[0];
        return profile with
        {
            BaseExpressionId = profile.BaseExpressionId == expressionId
                ? remaining[0].ExpressionId
                : profile.BaseExpressionId,
            ActiveExpressionId = profile.ActiveExpressionId == expressionId
                ? preferred.ExpressionId
                : profile.ActiveExpressionId,
            Expressions = remaining,
        };
    }

    public static CharacterProfile Move(CharacterProfile profile, ExpressionId expressionId, int direction)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var items = profile.Expressions.OrderBy(item => item.SortOrder).ToList();
        var current = items.FindIndex(item => item.ExpressionId == expressionId);
        var target = Math.Clamp(current + Math.Sign(direction), 0, items.Count - 1);
        if (current < 0 || current == target)
        {
            return profile;
        }

        (items[current], items[target]) = (items[target], items[current]);
        return profile with
        {
            Expressions = items.Select((item, index) => item with { SortOrder = index }).ToArray(),
        };
    }

    public static CharacterProfile Select(CharacterProfile profile, ExpressionId expressionId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.Expressions.Any(item => item.ExpressionId == expressionId))
        {
            throw new ArgumentException("The expression does not exist.", nameof(expressionId));
        }

        return profile with { ActiveExpressionId = expressionId };
    }

    public static CharacterProfile AssignImage(
        CharacterProfile profile,
        ExpressionId expressionId,
        ExpressionImageRole role,
        ManagedAsset asset)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(asset);
        var found = false;
        var expressions = profile.Expressions.Select(item =>
        {
            if (item.ExpressionId != expressionId)
            {
                return item;
            }

            found = true;
            var images = item.Images;
            if (role == ExpressionImageRole.Normal
                && images.MouthStandard is null
                && images.Normal is not null)
            {
                images = images with { MouthStandard = images.Normal };
            }

            return item with { Images = SetImage(images, role, asset.AssetId) };
        }).ToArray();
        if (!found)
        {
            throw new ArgumentException("The expression does not exist.", nameof(expressionId));
        }

        var enableBlink = role is ExpressionImageRole.EyesClosedIdle or ExpressionImageRole.EyesClosedSpeaking;
        return profile with
        {
            Assets = [.. profile.Assets.Where(item => item.AssetId != asset.AssetId), asset],
            Expressions = expressions,
            Motion = enableBlink ? profile.Motion with { BlinkEnabled = true } : profile.Motion,
        };
    }

    public static CharacterProfile ClearImage(
        CharacterProfile profile,
        ExpressionId expressionId,
        ExpressionImageRole role)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            Expressions = profile.Expressions.Select(item => item.ExpressionId == expressionId
                ? item with { Images = SetImage(item.Images, role, null) }
                : item).ToArray(),
        };
    }

    private static string ValidateName(
        CharacterProfile profile,
        string name,
        ExpressionId? excludedExpressionId = null)
    {
        var normalized = name?.Trim() ?? string.Empty;
        if (normalized.Length is < 1 or > 30)
        {
            throw new ArgumentException("Expression names must contain 1 to 30 characters.", nameof(name));
        }

        if (profile.Expressions.Any(item =>
                item.ExpressionId != excludedExpressionId
                && string.Equals(item.Name, normalized, StringComparison.Ordinal)))
        {
            throw new ArgumentException("Expression names must be unique.", nameof(name));
        }

        return normalized;
    }

    private static Hotkey? FindAvailableDefaultHotkey(IReadOnlyList<Expression> expressions)
    {
        var used = expressions
            .Where(item => item.Hotkey is { Modifiers.Count: 1 } hotkey
                && hotkey.Modifiers[0] == HotkeyModifier.Alt)
            .Select(item => item.Hotkey!.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var key = DefaultHotkeyKeys.FirstOrDefault(candidate => !used.Contains(candidate));
        return key is null ? null : new Hotkey([HotkeyModifier.Alt], key);
    }

    private static ExpressionImages SetImage(
        ExpressionImages images,
        ExpressionImageRole role,
        AssetId? assetId) => role switch
        {
            ExpressionImageRole.Normal => images with { Normal = assetId },
            ExpressionImageRole.MouthSmall => images with { MouthSmall = assetId },
            ExpressionImageRole.MouthStandard => images with { MouthStandard = assetId },
            ExpressionImageRole.MouthLarge => images with { MouthLarge = assetId },
            ExpressionImageRole.EyesClosedIdle => images with { EyesClosedIdle = assetId },
            ExpressionImageRole.EyesClosedSpeaking => images with { EyesClosedSpeaking = assetId },
            _ => throw new ArgumentOutOfRangeException(nameof(role)),
        };
}
