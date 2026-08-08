using System.Globalization;
using System.Text.RegularExpressions;
using VTool.Core.Models;

namespace VTool.Core.Validation;

public static partial class ApplicationSettingsValidator
{
    public static void Validate(ApplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EnsureSupportedSchema("application", settings.SchemaVersion, ApplicationSettings.CurrentSchemaVersion);

        var errors = new List<string>();
        ValidateFinite(settings.OutputWindow.Left, "Output window left", errors);
        ValidateFinite(settings.OutputWindow.Top, "Output window top", errors);
        ValidatePositive(settings.OutputWindow.Width, "Output window width", errors);
        ValidatePositive(settings.OutputWindow.Height, "Output window height", errors);
        ValidateUtc(settings.Update.LastCheckedAtUtc, "Last update check", errors);

        if (settings.Setup.Completed && settings.CurrentProfileId is null)
        {
            errors.Add("Completed setup requires a current profile.");
        }

        ThrowIfInvalid(errors);
    }

    internal static void EnsureSupportedSchema(string documentName, int actual, int current)
    {
        if (actual > current)
        {
            throw new UnsupportedSchemaVersionException(documentName, actual, current);
        }

        if (actual < 1)
        {
            throw new DomainValidationException(["Schema version must be at least 1."]);
        }
    }

    internal static void ValidateFinite(double value, string name, ICollection<string> errors)
    {
        if (!double.IsFinite(value))
        {
            errors.Add($"{name} must be finite.");
        }
    }

    private static void ValidatePositive(double value, string name, ICollection<string> errors)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            errors.Add($"{name} must be positive and finite.");
        }
    }

    private static void ValidateUtc(DateTimeOffset? value, string name, ICollection<string> errors)
    {
        if (value is not null && value.Value.Offset != TimeSpan.Zero)
        {
            errors.Add($"{name} must be UTC.");
        }
    }

    internal static void ThrowIfInvalid(IReadOnlyCollection<string> errors)
    {
        if (errors.Count > 0)
        {
            throw new DomainValidationException(errors);
        }
    }
}

public static partial class CharacterProfileValidator
{
    [GeneratedRegex("^#[0-9A-Fa-f]{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    public static void Validate(CharacterProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ApplicationSettingsValidator.EnsureSupportedSchema("profile", profile.SchemaVersion, CharacterProfile.CurrentSchemaVersion);

        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            errors.Add("Profile name is required.");
        }

        if (profile.CreatedAtUtc.Offset != TimeSpan.Zero || profile.UpdatedAtUtc.Offset != TimeSpan.Zero)
        {
            errors.Add("Profile timestamps must be UTC.");
        }

        if (profile.UpdatedAtUtc < profile.CreatedAtUtc)
        {
            errors.Add("Updated timestamp must not precede created timestamp.");
        }

        ValidateAssets(profile, errors);
        ValidateExpressions(profile, errors);
        ValidateThresholds(profile.Audio.Thresholds, errors);
        ValidateDisplay(profile.Display, errors);
        ApplicationSettingsValidator.ThrowIfInvalid(errors);
    }

    private static void ValidateAssets(CharacterProfile profile, ICollection<string> errors)
    {
        if (profile.Assets.Select(asset => asset.AssetId).Distinct().Count() != profile.Assets.Count)
        {
            errors.Add("Asset IDs must be unique.");
        }

        foreach (var asset in profile.Assets)
        {
            if (Path.IsPathRooted(asset.RelativePath) || string.IsNullOrWhiteSpace(asset.RelativePath))
            {
                errors.Add("Asset paths must be relative.");
            }

            if (!Sha256Pattern().IsMatch(asset.Sha256))
            {
                errors.Add($"Asset {asset.AssetId} has an invalid SHA-256 value.");
            }

            if (asset.PixelWidth <= 0 || asset.PixelHeight <= 0)
            {
                errors.Add($"Asset {asset.AssetId} has invalid dimensions.");
            }
        }
    }

    private static void ValidateExpressions(CharacterProfile profile, ICollection<string> errors)
    {
        if (profile.Expressions.Count == 0)
        {
            errors.Add("At least one expression is required.");
            return;
        }

        var expressionIds = profile.Expressions.Select(expression => expression.ExpressionId).ToHashSet();
        if (expressionIds.Count != profile.Expressions.Count)
        {
            errors.Add("Expression IDs must be unique.");
        }

        if (!expressionIds.Contains(profile.BaseExpressionId) || !expressionIds.Contains(profile.ActiveExpressionId))
        {
            errors.Add("Base and active expressions must exist.");
        }

        var assetIds = profile.Assets.Select(asset => asset.AssetId).ToHashSet();
        foreach (var expression in profile.Expressions)
        {
            if (string.IsNullOrWhiteSpace(expression.Name))
            {
                errors.Add($"Expression {expression.ExpressionId} requires a name.");
            }

            foreach (var assignedAsset in expression.Images.AssignedAssets())
            {
                if (!assetIds.Contains(assignedAsset))
                {
                    errors.Add($"Expression {expression.ExpressionId} refers to a missing asset.");
                }
            }
        }

        var assignedHotkeys = profile.Expressions
            .Where(expression => expression.Hotkey is not null)
            .Select(expression => expression.Hotkey!)
            .Concat(profile.OpenSettingsHotkey is null ? [] : [profile.OpenSettingsHotkey]);
        var hotkeys = new List<string>();
        foreach (var hotkey in assignedHotkeys)
        {
            try
            {
                hotkeys.Add(HotkeyEditor.FormatIdentity(hotkey));
            }
            catch (ArgumentException)
            {
                errors.Add("Hotkeys must use a supported key and valid modifiers.");
            }
        }

        if (hotkeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != hotkeys.Count)
        {
            errors.Add("Hotkeys must be unique.");
        }
    }

    private static void ValidateThresholds(AudioThresholds thresholds, ICollection<string> errors)
    {
        var valid = double.IsFinite(thresholds.Small)
            && double.IsFinite(thresholds.Standard)
            && double.IsFinite(thresholds.Large)
            && thresholds.Small is >= 0 and <= 1
            && thresholds.Standard is >= 0 and <= 1
            && thresholds.Large is >= 0 and <= 1
            && thresholds.Small <= thresholds.Standard
            && thresholds.Standard <= thresholds.Large;

        if (!valid)
        {
            errors.Add("Audio thresholds must be ordered values between 0 and 1.");
        }
    }

    private static void ValidateDisplay(DisplaySettings display, ICollection<string> errors)
    {
        if (!ColorPattern().IsMatch(display.BackgroundColor))
        {
            errors.Add("Background color must use #RRGGBBAA format.");
        }

        ApplicationSettingsValidator.ValidateFinite(display.Avatar.OffsetX, "Avatar offset X", errors);
        ApplicationSettingsValidator.ValidateFinite(display.Avatar.OffsetY, "Avatar offset Y", errors);
        if (!double.IsFinite(display.Avatar.Scale) || display.Avatar.Scale is < 0.1 or > 10)
        {
            errors.Add("Avatar scale must be between 0.1 and 10.");
        }
    }

}

public static class FirstRunDraftValidator
{
    public static void Validate(FirstRunDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ApplicationSettingsValidator.EnsureSupportedSchema(
            "first-run draft",
            draft.SchemaVersion,
            FirstRunDraft.CurrentSchemaVersion);

        var errors = new List<string>();
        if (draft.UpdatedAtUtc.Offset != TimeSpan.Zero)
        {
            errors.Add("First-run draft timestamp must be UTC.");
        }

        if (draft.LastStep == SetupStep.Microphone && draft.NormalImage is null)
        {
            errors.Add("The microphone step requires a selected image.");
        }

        if (draft.NormalImage is not null)
        {
            var profile = CharacterProfile.CreateDefault("draft-validation", draft.UpdatedAtUtc) with
            {
                ProfileId = draft.ProfileId,
                Assets = [draft.NormalImage],
            };
            var expression = profile.Expressions[0] with
            {
                Images = new ExpressionImages { Normal = draft.NormalImage.AssetId },
            };
            CharacterProfileValidator.Validate(profile with { Expressions = [expression] });
        }

        if (draft.Microphone is not null
            && (string.IsNullOrWhiteSpace(draft.Microphone.EndpointId)
                || string.IsNullOrWhiteSpace(draft.Microphone.DisplayName)))
        {
            errors.Add("Selected microphone requires an endpoint ID and display name.");
        }

        ApplicationSettingsValidator.ThrowIfInvalid(errors);
    }
}
