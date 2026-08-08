using System.Globalization;

namespace VTool.Core.Models;

public static class HotkeyEditor
{
    public static CharacterProfile AssignExpression(
        CharacterProfile profile,
        ExpressionId expressionId,
        Hotkey? hotkey)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var index = FindExpression(profile, expressionId);
        var normalized = hotkey is null ? null : Normalize(hotkey);
        EnsureAvailable(profile, normalized, expressionId, false);

        var expressions = profile.Expressions.ToArray();
        expressions[index] = expressions[index] with { Hotkey = normalized };
        return profile with { Expressions = expressions };
    }

    public static CharacterProfile AssignOpenSettings(CharacterProfile profile, Hotkey? hotkey)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalized = hotkey is null ? null : Normalize(hotkey);
        EnsureAvailable(profile, normalized, null, true);
        return profile with { OpenSettingsHotkey = normalized };
    }

    public static CharacterProfile ClearAll(CharacterProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            Expressions = profile.Expressions.Select(item => item with { Hotkey = null }).ToArray(),
            OpenSettingsHotkey = null,
        };
    }

    public static Hotkey Normalize(Hotkey hotkey)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        if (!HotkeyKey.TryGetVirtualKey(hotkey.Key, out var virtualKey))
        {
            throw new ArgumentException("The hotkey key is not supported.", nameof(hotkey));
        }

        var modifiers = hotkey.Modifiers
            .Distinct()
            .OrderBy(ModifierOrder)
            .ToArray();
        if (modifiers.Length == 0 && !HotkeyKey.IsFunctionKey(virtualKey))
        {
            throw new ArgumentException("A modifier is required for this key.", nameof(hotkey));
        }

        return new Hotkey(modifiers, HotkeyKey.FromVirtualKey(virtualKey));
    }

    public static string FormatIdentity(Hotkey hotkey)
    {
        var normalized = Normalize(hotkey);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{string.Join('+', normalized.Modifiers)}+{normalized.Key}");
    }

    private static void EnsureAvailable(
        CharacterProfile profile,
        Hotkey? hotkey,
        ExpressionId? excludedExpressionId,
        bool excludeOpenSettings)
    {
        if (hotkey is null)
        {
            return;
        }

        var identity = FormatIdentity(hotkey);
        var conflict = profile.Expressions.FirstOrDefault(item =>
            item.ExpressionId != excludedExpressionId
            && item.Hotkey is not null
            && string.Equals(FormatIdentity(item.Hotkey), identity, StringComparison.OrdinalIgnoreCase));
        if (conflict is not null)
        {
            throw new HotkeyConflictException(conflict.Name);
        }

        if (!excludeOpenSettings
            && profile.OpenSettingsHotkey is not null
            && string.Equals(
                FormatIdentity(profile.OpenSettingsHotkey),
                identity,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new HotkeyConflictException("設定を開く");
        }
    }

    private static int FindExpression(CharacterProfile profile, ExpressionId expressionId)
    {
        for (var index = 0; index < profile.Expressions.Count; index++)
        {
            if (profile.Expressions[index].ExpressionId == expressionId)
            {
                return index;
            }
        }

        throw new ArgumentException("The expression does not exist.", nameof(expressionId));
    }

    private static int ModifierOrder(HotkeyModifier modifier) => modifier switch
    {
        HotkeyModifier.Control => 0,
        HotkeyModifier.Alt => 1,
        HotkeyModifier.Shift => 2,
        HotkeyModifier.Windows => 3,
        _ => 4,
    };
}

public static class HotkeyKey
{
    private const uint F1 = 0x70;
    private const uint F24 = 0x87;

    public static string FromVirtualKey(uint virtualKey)
    {
        if (virtualKey is >= 0x30 and <= 0x39)
        {
            return string.Create(CultureInfo.InvariantCulture, $"d{(char)virtualKey}");
        }

        if (virtualKey is >= 0x41 and <= 0x5A)
        {
            return ((char)virtualKey).ToString().ToLowerInvariant();
        }

        if (IsFunctionKey(virtualKey))
        {
            return string.Create(CultureInfo.InvariantCulture, $"f{virtualKey - F1 + 1}");
        }

        if (virtualKey is > 0 and <= 0xFE)
        {
            return string.Create(CultureInfo.InvariantCulture, $"vk-{virtualKey:X2}");
        }

        throw new ArgumentOutOfRangeException(nameof(virtualKey));
    }

    public static bool TryGetVirtualKey(string? key, out uint virtualKey)
    {
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        var normalized = key.Trim().ToLowerInvariant();
        if (normalized.Length == 2 && normalized[0] == 'd' && char.IsDigit(normalized[1]))
        {
            virtualKey = normalized[1];
            return true;
        }

        if (normalized.Length == 1 && normalized[0] is >= 'a' and <= 'z')
        {
            virtualKey = char.ToUpperInvariant(normalized[0]);
            return true;
        }

        if (normalized[0] == 'f'
            && uint.TryParse(normalized.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number is >= 1 and <= 24)
        {
            virtualKey = F1 + number - 1;
            return true;
        }

        return normalized.StartsWith("vk-", StringComparison.Ordinal)
            && uint.TryParse(normalized.AsSpan(3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out virtualKey)
            && virtualKey is > 0 and <= 0xFE;
    }

    public static bool IsFunctionKey(uint virtualKey) => virtualKey is >= F1 and <= F24;
}

public sealed class HotkeyConflictException(string ownerName)
    : InvalidOperationException($"The hotkey is already used by {ownerName}.")
{
    public string OwnerName { get; } = ownerName;
}
