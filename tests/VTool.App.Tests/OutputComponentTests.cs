using System.IO;
using VTool.App.Services;
using VTool.App.ViewModels;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;

namespace VTool.App.Tests;

public sealed class OutputComponentTests
{
    [Fact]
    public void CalibrationSeparatesAmbientAndVoiceAndIgnoresIdleSamples()
    {
        var samples = new CalibrationSamples();
        samples.Record(.1);
        samples.Start();
        samples.Record(double.NaN);
        samples.Record(.1);
        Assert.Equal([0d, .5], samples.Take(continueRecording: true));
        samples.Record(.4);
        Assert.Equal([1d], samples.Take(continueRecording: false));
        samples.Record(.1);
        Assert.Empty(samples.Take(continueRecording: false));
    }

    [Fact]
    public void MissingSpecificDeviceDoesNotSilentlySwitchToDefault()
    {
        AudioInputDevice[] devices = [new("other", "Other", false), new("default", "Default", true)];
        var settings = new AudioEndpointSettings();
        Assert.Same(devices[1], AudioInputSession.ResolveSelectedEndpoint(devices, settings));
        Assert.Null(AudioInputSession.ResolveSelectedEndpoint(devices,
            settings with { Selection = AudioEndpointSelection.Specific, EndpointId = "missing" }));
    }

    [Fact]
    public void MissingApplicationRetainsSavedIdentityAndName()
    {
        var settings = new ApplicationAudioSettings { Identity = "player.exe", DisplayName = "Player" };
        Assert.Equal(new ApplicationAudioSource("player.exe", "Player"),
            AudioInputSession.ResolveSelectedApplication([], settings));
    }

    [Fact]
    public void EvictedImageIsReloadedOrRemovedIfFileDisappeared()
    {
        using var files = new TestFiles();
        var path = Path.Combine(AppContext.BaseDirectory, "test.png");
        var bitmap = BitmapLoader.Load(path);
        var images = new ExpressionImageCache(files.Profile, files.Paths, files.Logger, path, bitmap);
        var missing = AssetId.New();
        var reload = AssetId.New();
        images.Register(missing, Path.Combine(files.Paths.RootPath, "missing.png"), bitmap);
        images.Register(reload, path, bitmap);
        for (var i = 0; i < 8; i++) images.Register(AssetId.New(), path, bitmap);
        Assert.True(images.TryGet(reload, out var decoded));
        Assert.NotSame(bitmap, decoded);
        Assert.False(images.TryGet(missing, out _));
        Assert.False(images.Contains(missing));
    }

    [Fact]
    public async Task OnlyStartupNotifiesAndInstallRequiresExplicitAction()
    {
        using var files = new TestFiles();
        using var settings = new ApplicationSettingsRepository(files.Paths);
        var saves = new SettingsSaveCoordinator(files.Profile, ApplicationSettings.CreateDefault(),
            new ProfileRepository(files.Paths), settings, files.Logger);
        var service = new UpdateService();
        using var updates = new UpdateViewModel(saves, service, files.Logger);
        var notifications = 0;
        updates.UpdateAvailable += (_, _) => notifications++;
        await updates.InitializeUpdatesAsync();
        await updates.CheckForUpdatesAsync();
        Assert.Equal(1, notifications);
        Assert.True(updates.CanInstallUpdate);
        Assert.False(service.Applied);
        Assert.Equal("available", (await settings.LoadAsync()).Value.Update.LastResult);
        await updates.DownloadAndApplyUpdateAsync();
        Assert.True(service.Applied);
        Assert.Equal("3.0.1", (await settings.LoadAsync()).Value.Update.PendingTargetVersion);
    }

    private sealed class TestFiles : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public AppDataPaths Paths { get; }
        public RollingFileLogger Logger { get; }
        public CharacterProfile Profile { get; } = CharacterProfile.CreateDefault("Test", DateTimeOffset.UtcNow);

        public TestFiles()
        {
            Paths = new AppDataPaths(_root.FullName);
            Logger = new RollingFileLogger(Paths.LogsPath);
        }

        public void Dispose()
        {
            Logger.Dispose();
            _root.Delete(true);
        }
    }

    private sealed class UpdateService : IApplicationUpdateService
    {
        public bool Applied { get; private set; }
        public string CurrentVersion => "3.0.0";
        public bool IsInstalled => true;
        public Task<ApplicationUpdateCheckResult> CheckAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ApplicationUpdateCheckResult(ApplicationUpdateAvailability.Available,
                CurrentVersion, "3.0.1"));
        public Task DownloadAsync(IProgress<int>? progress, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public void BeginApplyAndRestart() => Applied = true;
    }
}
