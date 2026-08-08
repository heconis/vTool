using VTool.Core.Models;

namespace VTool.Core.Ports;

public interface IAudioInputMonitor : IDisposable
{
    event EventHandler<double>? LevelChanged;

    IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices();

    IReadOnlyList<AudioInputDevice> GetActiveRenderDevices();

    void StartMicrophone(string endpointId);

    void StartLoopback(string endpointId);

    void Stop();
}
