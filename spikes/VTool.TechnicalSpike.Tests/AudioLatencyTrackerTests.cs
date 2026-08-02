namespace VTool.TechnicalSpike.Tests;

public sealed class AudioLatencyTrackerTests
{
    [Fact]
    public void Percentile_UsesNearestRank()
    {
        var values = Enumerable.Range(1, 100).Select(value => (double)value).ToArray();

        Assert.Equal(50, AudioLatencyTracker.Percentile(values, 0.50));
        Assert.Equal(95, AudioLatencyTracker.Percentile(values, 0.95));
    }

    [Fact]
    public void Snapshot_PassesWhenEstimatedP95IsWithinTarget()
    {
        var tracker = new AudioLatencyTracker();
        for (var index = 0; index < 40; index++)
        {
            tracker.Record(20, 12);
        }

        var summary = tracker.Snapshot();

        Assert.Equal(32, summary.EstimatedInputToPresentP95Milliseconds);
        Assert.True(summary.MeetsFiftyMillisecondTarget);
    }

    [Fact]
    public void Snapshot_RequiresEnoughSamples()
    {
        var tracker = new AudioLatencyTracker();
        tracker.Record(20, 12);

        Assert.False(tracker.Snapshot().MeetsFiftyMillisecondTarget);
    }
}
