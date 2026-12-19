namespace VTool.App.Services;

// The capture callback and the UI timer can switch sampling windows concurrently.
internal sealed class CalibrationSamples
{
    private readonly object _sync = new();
    private List<double>? _samples;

    public void Start()
    {
        lock (_sync) _samples = [];
    }

    public void Record(double level)
    {
        lock (_sync)
        {
            _samples?.Add(Math.Clamp(double.IsFinite(level) ? level / 0.20 : 0, 0, 1));
        }
    }

    public double[] Take(bool continueRecording)
    {
        lock (_sync)
        {
            var result = _samples?.ToArray() ?? [];
            _samples = continueRecording ? [] : null;
            return result;
        }
    }

    public void Stop()
    {
        lock (_sync) _samples = null;
    }
}
