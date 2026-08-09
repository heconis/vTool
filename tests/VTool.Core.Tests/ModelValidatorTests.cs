using VTool.Core.Models;
using VTool.Core.Validation;

namespace VTool.Core.Tests;

public sealed class ModelValidatorTests
{
    [Fact]
    public void DefaultModels_AreValid()
    {
        var now = DateTimeOffset.UtcNow;
        var settings = ApplicationSettings.CreateDefault();
        var profile = CharacterProfile.CreateDefault("メイン", now);

        ApplicationSettingsValidator.Validate(settings);
        CharacterProfileValidator.Validate(profile);
        Assert.Equal("#00FF00FF", profile.Display.BackgroundColor);
    }

    [Fact]
    public void CompletedSetup_RequiresCurrentProfile()
    {
        var settings = ApplicationSettings.CreateDefault() with
        {
            Setup = new SetupState { Completed = true },
        };

        var exception = Assert.Throws<DomainValidationException>(
            () => ApplicationSettingsValidator.Validate(settings));

        Assert.Contains("current profile", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Profile_RejectsUnorderedThresholds()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow) with
        {
            Audio = new AudioSettings
            {
                Thresholds = new AudioThresholds
                {
                    Small = 0.8,
                    Standard = 0.4,
                    Large = 0.2,
                },
            },
        };

        var exception = Assert.Throws<DomainValidationException>(
            () => CharacterProfileValidator.Validate(profile));

        Assert.Contains("threshold", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Profile_RejectsImageReferenceToMissingAsset()
    {
        var profile = CharacterProfile.CreateDefault("メイン", DateTimeOffset.UtcNow);
        var expression = profile.Expressions[0] with
        {
            Images = new ExpressionImages { Normal = AssetId.New() },
        };
        profile = profile with { Expressions = [expression] };

        var exception = Assert.Throws<DomainValidationException>(
            () => CharacterProfileValidator.Validate(profile));

        Assert.Contains("missing asset", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NewerSchema_IsRejectedWithoutDowngrading()
    {
        var settings = ApplicationSettings.CreateDefault() with { SchemaVersion = 2 };

        var exception = Assert.Throws<UnsupportedSchemaVersionException>(
            () => ApplicationSettingsValidator.Validate(settings));

        Assert.Equal(2, exception.ActualVersion);
        Assert.Equal(ApplicationSettings.CurrentSchemaVersion, exception.CurrentVersion);
    }
}
