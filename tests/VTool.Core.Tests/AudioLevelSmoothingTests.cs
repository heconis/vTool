using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class AudioLevelSmoothingTests
{
    [Fact]
    public void SilenceStopsDecayWithoutSuppressingQuietInput()
    {
        var level = AvatarReactionCalculator.SmoothLevel(0, 0.18);
        Assert.Equal(0.18, level);
        Assert.Equal(0.1296, AvatarReactionCalculator.SmoothLevel(level, 0), 8);
        for (var i = 0; i < 40; i++)
        {
            level = AvatarReactionCalculator.SmoothLevel(level, 0);
        }

        Assert.Equal(0, level);
        Assert.Equal(1e-8, AvatarReactionCalculator.SmoothLevel(level, 1e-8));
    }
}
