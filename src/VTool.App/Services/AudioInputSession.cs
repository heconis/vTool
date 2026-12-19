using VTool.Core.Models;
using VTool.Core.Ports;

namespace VTool.App.Services;

// The monitor is shared with setup; the output session only stops capture.
internal sealed class AudioInputSession : IDisposable
{
    private readonly IAudioInputMonitor _monitor;
    private readonly EventHandler<double> _levelChanged;
    private readonly EventHandler<bool> _availabilityChanged;

    public AudioInputSession(IAudioInputMonitor monitor, EventHandler<double> levelChanged,
        EventHandler<bool> availabilityChanged)
    {
        _monitor = monitor;
        _levelChanged = levelChanged;
        _availabilityChanged = availabilityChanged;
        _monitor.LevelChanged += _levelChanged;
        _monitor.ApplicationAvailabilityChanged += _availabilityChanged;
    }

    public void Dispose()
    {
        _monitor.LevelChanged -= _levelChanged;
        _monitor.ApplicationAvailabilityChanged -= _availabilityChanged;
        _monitor.Stop();
    }

    public (IReadOnlyList<AudioInputDevice> Microphones, IReadOnlyList<AudioInputDevice> Playback,
        IReadOnlyList<ApplicationAudioSource> Applications) Enumerate(AudioSettings settings)
    {
        var microphones = _monitor.GetActiveCaptureDevices();
        var playbackDevices = _monitor.GetActiveRenderDevices();
        var applicationSources = _monitor.GetActiveApplicationAudioSources().ToList();
        var selectedApplication = ResolveSelectedApplication(applicationSources, settings.Application);
        if (selectedApplication is not null
            && applicationSources.All(source => !string.Equals(
                source.Identity,
                selectedApplication.Identity,
                StringComparison.OrdinalIgnoreCase)))
        {
            applicationSources.Insert(0, selectedApplication);
        }
        return (microphones, playbackDevices, applicationSources);
    }

    public void Start(AudioSettings settingsToStart)
    {
        var mode = settingsToStart.Mode;
        if (mode == AudioMode.Application)
        {
            if (string.IsNullOrWhiteSpace(settingsToStart.Application.Identity))
            {
                throw new InvalidOperationException("No application audio source is selected.");
            }

            _monitor.StartApplication(settingsToStart.Application.Identity);
            return;
        }

        var settings = mode switch
        {
            AudioMode.Microphone => settingsToStart.Microphone,
            AudioMode.Loopback => settingsToStart.Loopback,
            _ => throw new InvalidOperationException("The selected audio mode is not available."),
        };
        if (settings.Selection == AudioEndpointSelection.NotConfigured)
        {
            throw new InvalidOperationException("No audio input is selected.");
        }

        var devices = mode == AudioMode.Microphone
            ? _monitor.GetActiveCaptureDevices()
            : _monitor.GetActiveRenderDevices();
        var selected = ResolveSelectedEndpoint(devices, settings)
            ?? throw new InvalidOperationException("The selected audio endpoint is unavailable.");
        if (mode == AudioMode.Microphone)
        {
            _monitor.StartMicrophone(selected.EndpointId);
        }
        else
        {
            _monitor.StartLoopback(selected.EndpointId);
        }
    }

    public static AudioInputDevice? ResolveSelectedEndpoint(
        IReadOnlyList<AudioInputDevice> devices,
        AudioEndpointSettings settings) => settings.Selection switch
        {
            AudioEndpointSelection.Specific => devices.FirstOrDefault(device =>
                string.Equals(device.EndpointId, settings.EndpointId, StringComparison.Ordinal)),
            AudioEndpointSelection.SystemDefault => devices.FirstOrDefault(device => device.IsSystemDefault)
                ?? devices.FirstOrDefault(),
            _ => null,
        };

    public static ApplicationAudioSource? ResolveSelectedApplication(
        IReadOnlyList<ApplicationAudioSource> sources,
        ApplicationAudioSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Identity))
        {
            return null;
        }

        return sources.FirstOrDefault(source => string.Equals(
                   source.Identity,
                   settings.Identity,
                   StringComparison.OrdinalIgnoreCase))
            ?? new ApplicationAudioSource(
                settings.Identity,
                string.IsNullOrWhiteSpace(settings.DisplayName) ? settings.Identity : settings.DisplayName);
    }
}
