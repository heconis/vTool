using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class HotkeyEditorTests
{
    [Fact]
    public void AssignExpression_NormalizesAndStoresHotkey()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var updated = HotkeyEditor.AssignExpression(
            profile,
            profile.Expressions[0].ExpressionId,
            new Hotkey([HotkeyModifier.Shift, HotkeyModifier.Control, HotkeyModifier.Control], "A"));

        Assert.Equal([HotkeyModifier.Control, HotkeyModifier.Shift], updated.Expressions[0].Hotkey!.Modifiers);
        Assert.Equal("a", updated.Expressions[0].Hotkey!.Key);
    }

    [Fact]
    public void AssignExpression_RejectsConflictWithOtherExpression()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        profile = ExpressionEditor.Add(profile, "笑顔");

        var exception = Assert.Throws<HotkeyConflictException>(() => HotkeyEditor.AssignExpression(
            profile,
            profile.Expressions[1].ExpressionId,
            new Hotkey([HotkeyModifier.Alt], "d1")));

        Assert.Equal("通常", exception.OwnerName);
    }

    [Fact]
    public void AssignOpenSettings_RejectsConflictWithExpression()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);

        var exception = Assert.Throws<HotkeyConflictException>(() => HotkeyEditor.AssignOpenSettings(
            profile,
            new Hotkey([HotkeyModifier.Alt], "d1")));

        Assert.Equal("通常", exception.OwnerName);
    }

    [Fact]
    public void Assign_AllowsFunctionKeyWithoutModifier()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);
        var updated = HotkeyEditor.AssignOpenSettings(profile, new Hotkey([], "F12"));

        Assert.Empty(updated.OpenSettingsHotkey!.Modifiers);
        Assert.Equal("f12", updated.OpenSettingsHotkey.Key);
    }

    [Fact]
    public void Assign_RejectsOrdinaryKeyWithoutModifier()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow);

        Assert.Throws<ArgumentException>(() =>
            HotkeyEditor.AssignOpenSettings(profile, new Hotkey([], "a")));
    }

    [Fact]
    public void ClearAll_RemovesExpressionAndSettingsHotkeys()
    {
        var profile = CharacterProfile.CreateDefault("test", DateTimeOffset.UtcNow) with
        {
            OpenSettingsHotkey = new Hotkey([HotkeyModifier.Control], "vk-BC"),
        };

        var updated = HotkeyEditor.ClearAll(profile);

        Assert.All(updated.Expressions, expression => Assert.Null(expression.Hotkey));
        Assert.Null(updated.OpenSettingsHotkey);
    }

    [Theory]
    [InlineData(0x31u, "d1")]
    [InlineData(0x41u, "a")]
    [InlineData(0x7Bu, "f12")]
    [InlineData(0x20u, "vk-20")]
    public void HotkeyKey_RoundTripsVirtualKeys(uint virtualKey, string expected)
    {
        var key = HotkeyKey.FromVirtualKey(virtualKey);

        Assert.Equal(expected, key);
        Assert.True(HotkeyKey.TryGetVirtualKey(key, out var restored));
        Assert.Equal(virtualKey, restored);
    }
}
