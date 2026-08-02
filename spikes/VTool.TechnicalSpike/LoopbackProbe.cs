using NAudio.Wave;

namespace VTool.TechnicalSpike;

internal static class LoopbackProbe
{
    public static async Task<LoopbackProbeResult> RunAsync(TimeSpan duration)
    {
        WasapiLoopbackCapture? capture = null;
        var callbacks = 0;
        var bytes = 0L;

        try
        {
            capture = new WasapiLoopbackCapture();
            capture.DataAvailable += (_, args) =>
            {
                Interlocked.Increment(ref callbacks);
                Interlocked.Add(ref bytes, args.BytesRecorded);
            };
            capture.StartRecording();
            await Task.Delay(duration);
            capture.StopRecording();
            return new LoopbackProbeResult(true, callbacks, bytes, null);
        }
        catch (Exception exception)
        {
            return new LoopbackProbeResult(false, callbacks, bytes, exception.Message);
        }
        finally
        {
            capture?.Dispose();
        }
    }
}

internal sealed record LoopbackProbeResult(bool Started, int Callbacks, long Bytes, string? Error);
