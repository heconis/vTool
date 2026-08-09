using System.Runtime.InteropServices;
using System.Diagnostics;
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
    private MMDevice? _applicationDevice;
    private AudioSessionManager? _applicationSessionManager;
    private readonly List<AudioSessionControl> _applicationSessions = [];
    private System.Threading.Timer? _applicationTimer;
    private string? _applicationIdentity;
    private DateTime _nextApplicationRefreshUtc;
    private bool? _lastApplicationAvailability;
    private bool _disposed;

    public event EventHandler<double>? LevelChanged;

    public event EventHandler<bool>? ApplicationAvailabilityChanged;

    public IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices() =>
        GetActiveDevices(DataFlow.Capture);

    public IReadOnlyList<AudioInputDevice> GetActiveRenderDevices() =>
        GetActiveDevices(DataFlow.Render);

    public IReadOnlyList<ApplicationAudioSource> GetActiveApplicationAudioSources()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var manager = device.AudioSessionManager;
        try
        {
            manager.RefreshSessions();
            var sessions = manager.Sessions;
            var sources = new Dictionary<string, ApplicationAudioSource>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < sessions.Count; index++)
            {
                using var session = sessions[index];
                if (TryCreateApplicationSource(session, out var source))
                {
                    sources.TryAdd(source.Identity, source);
                }
            }

            return sources.Values
                .OrderBy(source => source.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        finally
        {
            manager.Dispose();
        }
    }

    public void StartMicrophone(string endpointId) =>
        SwitchCapture(endpointId, static device => new WasapiCapture(device));

    public void StartLoopback(string endpointId) =>
        SwitchCapture(endpointId, static device => new WasapiLoopbackCapture(device));

    public void StartApplication(string identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_sync)
        {
            StopCore();
            _applicationIdentity = identity;
            _lastApplicationAvailability = null;
            _applicationDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _applicationSessionManager = _applicationDevice.AudioSessionManager;
            RefreshApplicationSessionsCore();
            _applicationTimer = new System.Threading.Timer(
                PollApplicationLevel,
                null,
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(50));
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

    private void PollApplicationLevel(object? state)
    {
        double level = 0;
        var shouldRaise = false;
        bool? availabilityChange = null;
        lock (_sync)
        {
            if (_disposed || _applicationIdentity is null || _applicationSessionManager is null)
            {
                return;
            }

            try
            {
                if (DateTime.UtcNow >= _nextApplicationRefreshUtc)
                {
                    RefreshApplicationSessionsCore();
                }

                foreach (var session in _applicationSessions)
                {
                    level = Math.Max(level, session.AudioMeterInformation.MasterPeakValue);
                }

                var availableNow = _applicationSessions.Count > 0;
                if (_lastApplicationAvailability != availableNow)
                {
                    _lastApplicationAvailability = availableNow;
                    availabilityChange = availableNow;
                }

                shouldRaise = true;
            }
            catch (COMException)
            {
                _nextApplicationRefreshUtc = DateTime.UtcNow;
            }
            catch (InvalidOperationException)
            {
                _nextApplicationRefreshUtc = DateTime.UtcNow;
            }
        }

        if (shouldRaise)
        {
            LevelChanged?.Invoke(this, level);
        }

        if (availabilityChange is { } isAvailable)
        {
            ApplicationAvailabilityChanged?.Invoke(this, isAvailable);
        }
    }

    private void RefreshApplicationSessionsCore()
    {
        foreach (var session in _applicationSessions)
        {
            session.Dispose();
        }

        _applicationSessions.Clear();
        _applicationSessionManager!.RefreshSessions();
        var sessions = _applicationSessionManager.Sessions;
        for (var index = 0; index < sessions.Count; index++)
        {
            var session = sessions[index];
            if (TryCreateApplicationSource(session, out var source)
                && string.Equals(source.Identity, _applicationIdentity, StringComparison.OrdinalIgnoreCase))
            {
                _applicationSessions.Add(session);
            }
            else
            {
                session.Dispose();
            }
        }

        _nextApplicationRefreshUtc = DateTime.UtcNow.AddSeconds(1);
    }

    private static bool TryCreateApplicationSource(
        AudioSessionControl session,
        out ApplicationAudioSource source)
    {
        source = null!;
        try
        {
            if (session.IsSystemSoundsSession)
            {
                return false;
            }

            var processId = checked((int)session.GetProcessID);
            if (processId <= 0 || processId == Environment.ProcessId)
            {
                return false;
            }

            using var process = Process.GetProcessById(processId);
            var identity = process.ProcessName.ToLowerInvariant();
            var displayName = TryGetProcessDisplayName(process) ?? process.ProcessName;
            source = new ApplicationAudioSource(identity, displayName);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string? TryGetProcessDisplayName(Process process)
    {
        try
        {
            var description = process.MainModule?.FileVersionInfo.FileDescription;
            return string.IsNullOrWhiteSpace(description) ? null : description;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void StopCore()
    {
        _applicationTimer?.Dispose();
        _applicationTimer = null;
        foreach (var session in _applicationSessions)
        {
            session.Dispose();
        }

        _applicationSessions.Clear();
        _applicationSessionManager?.Dispose();
        _applicationSessionManager = null;
        _applicationDevice?.Dispose();
        _applicationDevice = null;
        _applicationIdentity = null;
        _lastApplicationAvailability = null;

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
