using VTool.Core.Models;

namespace VTool.Core.Tests;

public sealed class OutputInteractionTests
{
    [Fact]
    public void Move_AppliesNormalizedDeltaAndKeepsAvatarRecoverable()
    {
        var start = new AvatarPlacement { OffsetX = 0.1, OffsetY = -0.2 };

        var moved = OutputInteractionCalculator.Move(start, 0.2, 4);

        Assert.Equal(0.3, moved.OffsetX, 10);
        Assert.Equal(0.9, moved.OffsetY, 10);
    }

    [Fact]
    public void Scale_AccumulatesFineWheelInputAndClampsToSafeRange()
    {
        var start = new AvatarPlacement { Scale = 1 };

        var enlarged = OutputInteractionCalculator.Scale(start, 0.5);
        var clamped = OutputInteractionCalculator.Scale(enlarged, -100);

        Assert.InRange(enlarged.Scale, 1.03, 1.05);
        Assert.Equal(OutputInteractionCalculator.MinimumScale, clamped.Scale);
    }

    [Fact]
    public void InvalidPointerDelta_DoesNotCorruptPlacement()
    {
        var start = new AvatarPlacement { OffsetX = 0.2, OffsetY = 0.3 };

        var moved = OutputInteractionCalculator.Move(start, double.NaN, double.PositiveInfinity);

        Assert.Equal(start, moved);
    }
}
