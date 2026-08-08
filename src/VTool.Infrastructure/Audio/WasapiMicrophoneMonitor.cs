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

    public IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices() =>
        GetActiveDevices(DataFlow.Capture);

    public IReadOnlyList<AudioInputDevice> GetActiveRenderDevices() =>
        GetActiveDevices(DataFlow.Render);

    public void StartMicrophone(string endpointId) =>
        SwitchCapture(endpointId, static device => new WasapiCapture(device));

    public void StartLoopback(string endpointId) =>
        SwitchCapture(endpointId, static device => new WasapiLoopbackCapture(device));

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

    private IReadOnlyList<AudioInputDevice> GetActiveDevices(DataFlow dataFlow)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? defaultId = null;
        try
        {
            using var defaultDevice = _enumerator.GetDefaultAudioEndpoint(dataFlow, Role.Multimedia);
            defaultId = defaultDevice.ID;
        }
        catch (COMException)
        {
        }

        var devices = _enumerator.EnumerateAudioEndPoints(dataFlow, DeviceState.Active);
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

    private void SwitchCapture(string endpointId, Func<MMDevice, WasapiCapture> captureFactory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointId);
        ArgumentNullException.ThrowIfNull(captureFactory);
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_sync)
        {
            var candidateDevice = _enumerator.GetDevice(endpointId);
            WasapiCapture? candidate = null;
            try
            {
                candidate = captureFactory(candidateDevice);
                candidate.DataAvailable += OnDataAvailable;
                candidate.RecordingStopped += OnRecordingStopped;
                candidate.StartRecording();
            }
            catch
            {
                if (candidate is not null)
                {
                    candidate.DataAvailable -= OnDataAvailable;
                    candidate.RecordingStopped -= OnRecordingStopped;
                    candidate.Dispose();
                }

                candidateDevice.Dispose();
                throw;
            }

            StopCore();
            _captureDevice = candidateDevice;
            _capture = candidate;
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (sender is not WasapiCapture capture || e.BytesRecorded <= 0)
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
