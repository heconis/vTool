using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using VTool.Core.Models;
using VTool.Core.Ports;

namespace VTool.Infrastructure.Audio;

public sealed class WasapiMicrophoneMonitor : IAudioInputMonitor
{
    private readonly object _sync = new();
    private readonly MMDeviceEnumerator _enumerator = new();
    private WasapiCapture? _capture;
    private MMDevice? _captureDevice;
    private bool _disposed;

    public event EventHandler<double>? LevelChanged;

    public IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? defaultId = null;
        try
        {
            using var defaultDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            defaultId = defaultDevice.ID;
        }
        catch (COMException)
        {
        }

        var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
        var result = new List<AudioInputDevice>(devices.Count);
        foreach (var device in devices)
        {
            using (device)
            {
                result.Add(new AudioInputDevice(
                    device.ID,
                    device.FriendlyName,
                    string.Equals(device.ID, defaultId, StringComparison.Ordinal)));
            }
        }

        return result
            .OrderByDescending(device => device.IsSystemDefault)
            .ThenBy(device => device.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public void Start(string endpointId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointId);
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_sync)
        {
            StopCore();
            _captureDevice = _enumerator.GetDevice(endpointId);
            _capture = new WasapiCapture(_captureDevice);
            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += OnRecordingStopped;
            try
            {
                _capture.StartRecording();
            }
            catch
            {
                StopCore();
                throw;
            }
        }
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            StopCore();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            StopCore();
            _enumerator.Dispose();
            _disposed = true;
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var capture = _capture;
        if (capture is null || e.BytesRecorded <= 0)
        {
            return;
        }

        var level = SamplePeakCalculator.Calculate(
            e.Buffer.AsSpan(0, e.BytesRecorded),
            capture.WaveFormat);
        LevelChanged?.Invoke(this, level);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            LevelChanged?.Invoke(this, 0);
        }
    }

    private void StopCore()
    {
        if (_capture is not null)
        {
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            try
            {
                _capture.StopRecording();
            }
            catch (InvalidOperationException)
            {
            }

            _capture.Dispose();
            _capture = null;
        }

        _captureDevice?.Dispose();
        _captureDevice = null;
    }
}
