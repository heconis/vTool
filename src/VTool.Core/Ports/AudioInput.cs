using VTool.Core.Models;

namespace VTool.Core.Ports;

public interface IAudioInputMonitor : IDisposable
{
    event EventHandler<double>? LevelChanged;

    IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices();

    void Start(string endpointId);

    void Stop();
}
