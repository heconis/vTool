using VTool.Core.Models;

namespace VTool.Core.Ports;

public interface IAudioInputMonitor : IDisposable
{
    event EventHandler<double>? LevelChanged;

    event EventHandler<bool>? ApplicationAvailabilityChanged;

    IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices();

    IReadOnlyList<AudioInputDevice> GetActiveRenderDevices();

    IReadOnlyList<ApplicationAudioSource> GetActiveApplicationAudioSources();

    void StartMicrophone(string endpointId);

    void StartLoopback(string endpointId);

    void StartApplication(string identity);

    void Stop();
}
