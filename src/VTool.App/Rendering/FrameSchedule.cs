using System.Diagnostics;

namespace VTool.App.Rendering;

// Keep presenting static content periodically for capture clients attaching
// mid-session. A changed pose, texture or client size never waits for this interval.
internal sealed class FrameSchedule
{
    private static readonly TimeSpan StaticInterval = TimeSpan.FromMilliseconds(50);
    private CharacterRenderState? _last;
    private long _timestamp;

    public bool ShouldPresent(CharacterRenderState state, long now) =>
        _last != state || Stopwatch.GetElapsedTime(_timestamp, now) >= StaticInterval;

    public void Presented(CharacterRenderState state, long now)
    {
        _last = state;
        _timestamp = now;
    }

    public void Invalidate() => _last = null;
}
