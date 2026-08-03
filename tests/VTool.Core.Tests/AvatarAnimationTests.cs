using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class AvatarAnimationTests
{
    [Theory]
    [InlineData(0.01, MouthPose.Silent)]
    [InlineData(0.06, MouthPose.Small)]
    [InlineData(0.11, MouthPose.Standard)]
    [InlineData(0.18, MouthPose.Large)]
    public void VoicePose_UsesConfiguredThreeStages(double level, MouthPose expected)
    {
        Assert.Equal(expected, VoicePoseClassifier.Classify(level, new AudioThresholds()));
    }

    [Fact]
    public void Blink_DoesNotStartImmediatelyAndClosesNearCycleEnd()
    {
        Assert.False(AvatarAnimationCalculator.IsBlinking(TimeSpan.Zero, true, Frequency.Standard));
        Assert.True(AvatarAnimationCalculator.IsBlinking(TimeSpan.FromSeconds(4.4), true, Frequency.Standard));
    }

    [Fact]
    public void VoicePose_HoldsPreviousStageNearDownwardBoundary()
    {
        var pose = VoicePoseClassifier.Classify(
            inputLevel: 0.095,
            new AudioThresholds(),
            MouthPose.Standard);

        Assert.Equal(MouthPose.Standard, pose);
    }

    [Fact]
    public void ReducedMotion_DisablesBreathingOffset()
    {
        var offset = AvatarAnimationCalculator.BreathingOffset(
            TimeSpan.FromSeconds(2),
            true,
            Strength.Large,
            reducedMotion: true);

        Assert.Equal(0, offset);
    }
}
