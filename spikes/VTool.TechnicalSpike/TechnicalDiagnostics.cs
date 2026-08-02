using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows.Media;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Velopack;

namespace VTool.TechnicalSpike;

internal sealed class TechnicalDiagnostics(AudioLevelMonitor audio)
{
    public async Task WriteAsync(
        string path,
        MainWindow output,
        bool settingsWindowVisible,
        LoopbackProbeResult loopback,
        TechnicalSpikeStateStore stateStore)
    {
        var runningSeconds = Math.Max(output.RunningTime.TotalSeconds, 0.001);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var normalizedCpuPercent = process.TotalProcessorTime.TotalSeconds
            / runningSeconds
            / Math.Max(Environment.ProcessorCount, 1)
            * 100;
        var velopackVersion = typeof(VelopackApp).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        var report = new
        {
            generatedAt = DateTimeOffset.Now,
            environment = new
            {
                os = Environment.OSVersion.VersionString,
                framework = Environment.Version.ToString(),
                processArchitecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                renderingTier = RenderCapability.Tier >> 16,
            },
            windows = new
            {
                outputTitle = output.Title,
                outputAllowsTransparency = output.AllowsTransparency,
                outputWindowStyle = output.WindowStyle.ToString(),
                settingsWindowVisible,
                settingsIsSeparateTopLevel = settingsWindowVisible && output.OwnedWindows.Count == 0,
            },
            rendering = new
            {
                graphicsApi = "Direct3D 11",
                graphicsAdapter = output.GraphicsAdapter,
                swapChainFormat = "B8G8R8A8_UNorm",
                swapChainAlphaMode = "Ignore",
                desktopWindowTransparency = false,
                alphaInspection = output.AlphaInspection,
                rendererError = output.RendererError,
                frames = output.RenderFrames,
                seconds = Math.Round(runningSeconds, 3),
                framesPerSecond = Math.Round(output.RenderFrames / runningSeconds, 2),
                alphaPngPixelFormat = AvatarSpriteFactory.Create(false).Format.ToString(),
                workingSetMiB = Math.Round(process.WorkingSet64 / 1024d / 1024d, 2),
                averageCpuPercent = Math.Round(normalizedCpuPercent, 2),
                startupMilliseconds = Math.Round(output.StartupMilliseconds, 2),
                processStartToReportSeconds = Math.Round((DateTime.Now - process.StartTime).TotalSeconds, 3),
            },
            audio = new
            {
                activeDevice = audio.ActiveDeviceName,
                captureDeviceCount = audio.CaptureDevices().Count,
                callbacks = audio.CallbackCount,
                callbackToUiMilliseconds = Math.Round(output.LastUiLatencyMilliseconds, 2),
                latency = output.AudioLatency,
                error = audio.LastError,
                pcLoopback = loopback,
                stableApiExposesProcessLoopback = typeof(WasapiCapture)
                    .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
                    .Any(method => method.Name.Contains("Process", StringComparison.OrdinalIgnoreCase)),
            },
            update = new
            {
                velopackVersion,
                startupHookExecuted = true,
                githubReleaseRoundTripTested = false,
                statePath = stateStore.StatePath,
                persistentState = stateStore.Current,
            },
        };

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, report, new JsonSerializerOptions { WriteIndented = true });
    }
}
