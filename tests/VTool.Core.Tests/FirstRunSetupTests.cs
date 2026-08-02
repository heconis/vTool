using VTool.Core.Models;
using VTool.Core.Validation;

namespace VTool.Core.Tests;

public sealed class FirstRunSetupTests
{
    [Theory]
    [InlineData(0, 0.72, 0, false)]
    [InlineData(0.1, 0.86, -7, true)]
    [InlineData(0.2, 1, -14, true)]
    [InlineData(1, 1, -14, true)]
    public void AvatarReaction_MapsLevelToBrightnessAndJump(
        double level,
        double expectedBrightness,
        double expectedOffset,
        bool expectedVoice)
    {
        var result = AvatarReactionCalculator.Calculate(level, reducedMotion: false);

        Assert.Equal(expectedBrightness, result.Brightness, precision: 6);
        Assert.Equal(expectedOffset, result.OffsetY, precision: 6);
        Assert.Equal(expectedVoice, result.VoiceDetected);
    }

    [Fact]
    public void AvatarReaction_RemovesJumpWhenReducedMotionIsEnabled()
    {
        var result = AvatarReactionCalculator.Calculate(0.5, reducedMotion: true);

        Assert.Equal(1, result.Brightness);
        Assert.Equal(0, result.OffsetY);
        Assert.True(result.VoiceDetected);
    }

    [Fact]
    public void MicrophoneStep_RequiresSelectedImage()
    {
        var draft = FirstRunDraft.CreateDefault(DateTimeOffset.UtcNow) with
        {
            LastStep = SetupStep.Microphone,
        };

        var exception = Assert.Throws<DomainValidationException>(
            () => FirstRunDraftValidator.Validate(draft));

        Assert.Contains("requires a selected image", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
