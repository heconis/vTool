using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using VTool.App;
using VTool.App.ViewModels;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;
using VTool.Infrastructure.Update;

namespace VTool.OutputProbe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var seconds = args.Length == 0 ? 10 : int.Parse(args[0]);
        var rounds = args.Length < 2 ? 1 : int.Parse(args[1]);
        if (seconds < 1) throw new ArgumentOutOfRangeException(nameof(args));
        if (rounds < 1) throw new ArgumentOutOfRangeException(nameof(args));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            var root = Directory.CreateTempSubdirectory("vtool-probe-");
            try
            {
                await RunAsync(new AppDataPaths(root.FullName), seconds, rounds);
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                app.Shutdown(1);
            }
            finally { root.Delete(true); }
        };
        return app.Run();
    }

    private static async Task RunAsync(AppDataPaths paths, int seconds, int rounds)
    {
        paths.EnsureCreated();
        using var settings = new ApplicationSettingsRepository(paths);
        using var logger = new RollingFileLogger(paths.LogsPath);
        using var audio = new SyntheticAudio();
        var importer = new ManagedImageImporter();
        var image = Path.Combine(AppContext.BaseDirectory, "sample.png");
        var profile = CharacterProfile.CreateDefault("Probe", DateTimeOffset.UtcNow);
        var directory = paths.GetProfileAssetsDirectory(profile.ProfileId);
        var idle = await importer.ImportAsync(image, directory);
        var speaking = await importer.ImportAsync(image, directory);
        profile = ExpressionEditor.AssignImage(profile, profile.BaseExpressionId, ExpressionImageRole.Normal, idle);
        profile = ExpressionEditor.AssignImage(profile, profile.BaseExpressionId, ExpressionImageRole.MouthStandard, speaking);
        profile = ExpressionEditor.Add(profile, "Alternate");
        profile = ExpressionEditor.AssignImage(profile, profile.ActiveExpressionId, ExpressionImageRole.Normal, speaking);
        profile = profile with
        {
            ActiveExpressionId = profile.BaseExpressionId,
            Expressions = profile.Expressions.Select(e => e with { Hotkey = null }).ToArray(),
        };
        using var vm = new CharacterOutputViewModel(profile, ApplicationSettings.CreateDefault(), image,
            audio, settings, new ProfileRepository(paths), paths, importer, new VelopackApplicationUpdateService(), logger);
        var window = new CharacterOutputWindow(vm);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        Console.WriteLine($"PID={Environment.ProcessId} cores={Environment.ProcessorCount} dpi={VisualTreeHelper.GetDpi(window).PixelsPerInchX}");
        // Allow OBS Game Capture to attach before the first measured interval.
        await Task.Delay(8000);
        for (var round = 0; round < rounds; round++)
        {
            vm.SelectedExpression = vm.Expressions[0];
            foreach (var mode in new[] { "static", "breathing", "speech", "expression" })
            {
                vm.IsBreathingEnabled = mode != "static";
                await Task.Delay(1000);
                await MeasureAsync(window, vm, audio, mode, seconds);
            }
        }
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static async Task MeasureAsync(CharacterOutputWindow window, CharacterOutputViewModel vm,
        SyntheticAudio audio, string mode, int seconds)
    {
        using var process = Process.GetCurrentProcess();
        var latencies = new List<double>();
        long onset = 0, ready = 0, lastFrame = window.PresentedFrames;
        long frameBeforePose = lastFrame;
        var startFrame = lastFrame;
        int callbacks = 0, previews = 0, images = 0, onsets = 0;
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.PreviewOffsetY)) previews++;
            // The pose notification precedes the texture swap. Do not count a
            // previous frame presented while this sample waited in the dispatcher.
            if (e.PropertyName == nameof(vm.CurrentMouthText)) frameBeforePose = window.PresentedFrames;
            if (e.PropertyName != nameof(vm.CharacterImage)) return;
            images++;
            if (vm.AudioLevel >= .15)
            {
                ready = Interlocked.Exchange(ref onset, 0);
                RecordResponse();
            }
        }
        void RecordResponse()
        {
            if (ready == 0 || window.PresentedFrames <= frameBeforePose) return;
            latencies.Add(Stopwatch.GetElapsedTime(ready, window.LastPresentTimestamp).TotalMilliseconds);
            ready = 0;
        }
        void Rendered(object? sender, EventArgs e)
        {
            callbacks++;
            if (lastFrame == window.PresentedFrames) return;
            lastFrame = window.PresentedFrames;
            RecordResponse();
        }

        vm.PropertyChanged += Changed;
        // Registered after Loaded, so the production RenderFrame handler runs first.
        CompositionTarget.Rendering += Rendered;
        var start = DateTimeOffset.UtcNow;
        var cpu = process.TotalProcessorTime;
        var bytes = GC.GetTotalAllocatedBytes();
        var elapsed = Stopwatch.StartNew();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var input = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            for (int tick = 0; await timer.WaitForNextTickAsync(stop.Token); tick++)
            {
                if (mode == "speech" && tick % 12 == 0)
                {
                    Interlocked.Exchange(ref onset, Stopwatch.GetTimestamp());
                    onsets++;
                }
                audio.Emit(mode == "speech" && tick % 12 < 3 ? .18 : 0);
                if (mode == "expression" && tick % 25 == 0)
                {
                    int index = 1 - (tick / 25 % 2);
                    await window.Dispatcher.InvokeAsync(() => vm.SelectedExpression = vm.Expressions[index]);
                }
            }
        });
        try { await input; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        var duration = elapsed.Elapsed.TotalSeconds;
        var allocated = GC.GetTotalAllocatedBytes() - bytes;
        var used = (process.TotalProcessorTime - cpu).TotalSeconds;
        CompositionTarget.Rendering -= Rendered;
        vm.PropertyChanged -= Changed;
        process.Refresh();
        latencies.Sort();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode,
            start,
            duration,
            callbacks,
            previews,
            images,
            onsets,
            responses = latencies.Count,
            p95Ms = latencies.Count == 0 ? (double?)null : latencies[(int)Math.Ceiling(.95 * latencies.Count) - 1],
            presents = window.PresentedFrames - startFrame,
            cpuPercent = 100 * used / duration / Environment.ProcessorCount,
            allocatedKiBps = allocated / 1024 / duration,
            privateMiB = process.PrivateMemorySize64 / 1048576d,
            workingMiB = process.WorkingSet64 / 1048576d,
            managedMiB = GC.GetTotalMemory(false) / 1048576d,
            collections = GC.CollectionCount(0),
        }));
        if (window.PresentedFrames == startFrame || window.RendererError != null || vm.HasSaveError)
            throw new InvalidOperationException(window.RendererError ?? "No frames or save failure.");
        if (mode == "speech" && latencies.Count == 0)
            throw new InvalidOperationException("No speech responses detected.");
    }

    private sealed class SyntheticAudio : IAudioInputMonitor
    {
        public event EventHandler<double>? LevelChanged;
        public event EventHandler<bool>? ApplicationAvailabilityChanged { add { } remove { } }
        public void Emit(double value) => LevelChanged?.Invoke(this, value);
        public IReadOnlyList<AudioInputDevice> GetActiveCaptureDevices() => [];
        public IReadOnlyList<AudioInputDevice> GetActiveRenderDevices() => [];
        public IReadOnlyList<ApplicationAudioSource> GetActiveApplicationAudioSources() => [];
        public void StartMicrophone(string endpointId) => throw new NotSupportedException();
        public void StartLoopback(string endpointId) => throw new NotSupportedException();
        public void StartApplication(string identity) => throw new NotSupportedException();
        public void Stop() { }
        public void Dispose() { }
    }
}
