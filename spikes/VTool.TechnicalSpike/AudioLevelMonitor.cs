using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VTool.TechnicalSpike;

internal sealed class AudioLevelMonitor : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private WasapiCapture? _capture;

    public event EventHandler<AudioLevelEventArgs>? LevelAvailable;

    public string? LastError { get; private set; }

    public string? ActiveDeviceName { get; private set; }

    public int CallbackCount { get; private set; }

    public IReadOnlyList<string> CaptureDevices()
    {
        try
        {
            return _enumerator
                .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                .Select(device => device.FriendlyName)
                .ToArray();
        }
        catch (Exception exception)
        {
            LastError = exception.Message;
            return [];
        }
    }

    public void StartDefaultCapture()
    {
        try
        {
            Stop();
            var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            ActiveDeviceName = device.FriendlyName;
            _capture = new WasapiCapture(device, false, 20);
            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += (_, args) =>
            {
                if (args.Exception is not null)
                {
                    LastError = args.Exception.Message;
                }
            };
            _capture.StartRecording();
        }
        catch (Exception exception)
        {
            LastError = exception.Message;
            Stop();
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var capture = _capture;
        if (capture is null || e.BytesRecorded == 0)
        {
            return;
        }

        var peak = SamplePeakCalculator.Calculate(e.Buffer.AsSpan(0, e.BytesRecorded), capture.WaveFormat);
        var bufferDurationMilliseconds = e.BytesRecorded * 1000d / capture.WaveFormat.AverageBytesPerSecond;
        CallbackCount++;
        LevelAvailable?.Invoke(
            this,
            new AudioLevelEventArgs(peak, Stopwatch.GetTimestamp(), bufferDurationMilliseconds));
    }

    private void Stop()
    {
        if (_capture is null)
        {
            return;
        }

        _capture.DataAvailable -= OnDataAvailable;
        try
        {
            _capture.StopRecording();
        }
        catch
        {
            // Device removal must not prevent shutdown.
        }
        _capture.Dispose();
        _capture = null;
    }

    public void Dispose()
    {
        Stop();
        _enumerator.Dispose();
    }
}

internal sealed record AudioLevelEventArgs(double Peak, long Timestamp, double BufferDurationMilliseconds);
