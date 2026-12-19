using System.Diagnostics;
using VTool.App.Rendering;

namespace VTool.App.Tests;

public sealed class FrameScheduleTests
{
    [Fact]
    public void UnchangedContentHasAPeriodicRefresh()
    {
        var frames = new FrameSchedule();
        var state = default(CharacterRenderState);
        Assert.True(frames.ShouldPresent(state, 0));
        frames.Presented(state, 0);
        Assert.False(frames.ShouldPresent(state, Stopwatch.Frequency / 40));
        Assert.True(frames.ShouldPresent(state, Stopwatch.Frequency / 20));
    }

    [Fact]
    public void NewPoseAndTextureOrResizeBypassStaticInterval()
    {
        var frames = new FrameSchedule();
        var state = default(CharacterRenderState);
        frames.Presented(state, 0);
        Assert.True(frames.ShouldPresent(state with { ReactionOffsetY = .01f }, 1));
        Assert.True(frames.ShouldPresent(state with { ReactionBrightness = .9f }, 1));
        Assert.True(frames.ShouldPresent(state with { Scale = 2 }, 1));
        frames.Invalidate();
        Assert.True(frames.ShouldPresent(state, 1));
    }
}
