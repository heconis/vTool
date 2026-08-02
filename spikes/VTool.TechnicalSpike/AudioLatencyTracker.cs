namespace VTool.TechnicalSpike;

internal sealed record AudioLatencySummary(
    int Samples,
    double BufferDurationP50Milliseconds,
    double BufferDurationP95Milliseconds,
    double CallbackToPresentP50Milliseconds,
    double CallbackToPresentP95Milliseconds,
    double CallbackToPresentMaxMilliseconds,
    double EstimatedInputToPresentP95Milliseconds,
    bool MeetsFiftyMillisecondTarget);

internal sealed class AudioLatencyTracker
{
    private const int MaximumSamples = 2_000;
    private readonly Lock _gate = new();
    private readonly List<double> _bufferDurations = [];
    private readonly List<double> _callbackToPresent = [];

    public void Record(double bufferDurationMilliseconds, double callbackToPresentMilliseconds)
    {
        lock (_gate)
        {
            if (_callbackToPresent.Count >= MaximumSamples)
            {
                _callbackToPresent.RemoveAt(0);
                _bufferDurations.RemoveAt(0);
            }

            _bufferDurations.Add(bufferDurationMilliseconds);
            _callbackToPresent.Add(callbackToPresentMilliseconds);
        }
    }

    public AudioLatencySummary Snapshot()
    {
        double[] bufferDurations;
        double[] callbackToPresent;
        lock (_gate)
        {
            bufferDurations = [.. _bufferDurations];
            callbackToPresent = [.. _callbackToPresent];
        }

        Array.Sort(bufferDurations);
        Array.Sort(callbackToPresent);
        var bufferP50 = Percentile(bufferDurations, 0.50);
        var bufferP95 = Percentile(bufferDurations, 0.95);
        var callbackP50 = Percentile(callbackToPresent, 0.50);
        var callbackP95 = Percentile(callbackToPresent, 0.95);
        var estimatedP95 = bufferP95 + callbackP95;

        return new AudioLatencySummary(
            callbackToPresent.Length,
            Math.Round(bufferP50, 2),
            Math.Round(bufferP95, 2),
            Math.Round(callbackP50, 2),
            Math.Round(callbackP95, 2),
            Math.Round(callbackToPresent.Length == 0 ? 0 : callbackToPresent[^1], 2),
            Math.Round(estimatedP95, 2),
            callbackToPresent.Length >= 30 && estimatedP95 <= 50);
    }

    internal static double Percentile(IReadOnlyList<double> sortedValues, double percentile)
    {
        if (sortedValues.Count == 0)
        {
            return 0;
        }

        var index = Math.Clamp((int)Math.Ceiling(percentile * sortedValues.Count) - 1, 0, sortedValues.Count - 1);
        return sortedValues[index];
    }
}
