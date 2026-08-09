using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class AudioThresholdCalibrationTests
{
    [Fact]
    public void TryCalculate_CreatesOrderedThresholdsFromAmbientAndVoice()
    {
        var ambient = Enumerable.Repeat(0.02, 20).ToArray();
        var voice = Enumerable.Repeat(0.60, 40).ToArray();

        var success = AudioThresholdCalibration.TryCalculate(ambient, voice, out var thresholds);

        Assert.True(success);
        Assert.InRange(thresholds.Small, 0, 1);
        Assert.InRange(thresholds.Standard, thresholds.Small, 1);
        Assert.InRange(thresholds.Large, thresholds.Standard, 1);
    }

    [Fact]
    public void TryCalculate_RejectsVoiceThatCannotBeSeparatedFromNoise()
    {
        var ambient = Enumerable.Repeat(0.10, 20).ToArray();
        var voice = Enumerable.Repeat(0.12, 40).ToArray();

        var success = AudioThresholdCalibration.TryCalculate(ambient, voice, out _);

        Assert.False(success);
    }
}
