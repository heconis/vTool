using System.IO;
using System.Windows.Threading;
using VTool.App.ViewModels;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Audio;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;
using VTool.Infrastructure.Update;

namespace VTool.App.Tests;

public sealed class OutputSaveTests
{
    [Fact]
    public Task StationaryPreviewDoesNotWakeBindingsEveryFrame() => RunAsync(async f =>
    {
        f.View.IsBreathingEnabled = false;
        Assert.True(await f.View.RetrySaveAsync());
        f.View.AdvanceAnimation();
        var changes = 0;
        f.View.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(f.View.PreviewOffsetY)) changes++;
        };
        for (var i = 0; i < 120; i++) f.View.AdvanceAnimation();
        Assert.Equal(0, changes);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task RetryRecoversEachFailedStore(bool profile, bool settings) => RunAsync(async f =>
    {
        var placement = WindowPlacement.CreateDefault() with { Left = 345 };
        f.View.MoveAvatar(.1, .1);
        f.ProfileCommit.Fail = profile;
        f.SettingsCommit.Fail = settings;
        Assert.False(await f.View.SaveAllAsync(placement));
        Assert.True(f.View.HasSaveError);
        f.ProfileCommit.Fail = false;
        if (settings)
        {
            Assert.False(await f.View.RetrySaveAsync());
            Assert.True(f.View.HasSaveError);
        }
        f.SettingsCommit.Fail = false;
        Assert.True(await f.View.RetrySaveAsync());
        Assert.False(f.View.HasUnsavedChanges);
        Assert.Equal(placement, (await f.Settings.LoadAsync()).Value.OutputWindow);
        Assert.Equal(f.View.Avatar, (await f.ReadProfileAsync()).Display.Avatar);
    });

    [Fact]
    public Task FailedExpressionEditPreservesPendingPlacement() => RunAsync(async f =>
    {
        f.View.MoveAvatar(.1, .1);
        var expected = f.View.Avatar;
        f.ProfileCommit.Fail = true;
        Assert.False(await f.View.AddExpressionAsync("New"));
        Assert.True(f.View.HasSaveError);
        f.ProfileCommit.Fail = false;
        Assert.True(await f.View.RetrySaveAsync());
        Assert.Equal(expected, (await f.ReadProfileAsync()).Display.Avatar);
    });

    [Fact]
    public Task FailedSaveDoesNotRollBackLaterEdit() => RunAsync(async f =>
    {
        f.ProfileCommit.Fail = true;
        f.Delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var edit = f.View.AddExpressionAsync("New");
        f.View.MoveAvatar(.1, .1);
        f.Delay.SetResult();
        Assert.False(await edit);
        Assert.True(f.View.HasSaveError);
        f.ProfileCommit.Fail = false;
        Assert.True(await f.View.RetrySaveAsync());
        var saved = await f.ReadProfileAsync();
        Assert.Equal(f.View.Avatar, saved.Display.Avatar);
        Assert.Contains(saved.Expressions, expression => expression.Name == "New");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task CloseRetriesOrKeepsLastGoodFile(bool retry) => RunAsync(async f =>
    {
        f.View.MoveAvatar(.1, .1);
        Assert.True(await f.View.SaveAvatarAsync());
        var previous = f.View.Avatar;
        f.View.MoveAvatar(.2, .2);
        Assert.NotEqual(previous, f.View.Avatar);
        f.ProfileCommit.Fail = true;
        var prompts = 0;
        var window = new CharacterOutputWindow(f.View)
        {
            ConfirmRetry = () =>
            {
                prompts++;
                f.ProfileCommit.Fail = false;
                return retry;
            },
        };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.SetResult();
        window.Close();
        await closed.Task;
        Assert.Equal(1, prompts);
        Assert.Equal(retry ? f.View.Avatar : previous, (await f.ReadProfileAsync()).Display.Avatar);
    });

    [Fact]
    public Task ClosingDuringSaveDrainsLatestEditOnce() => RunAsync(async f =>
    {
        var window = new CharacterOutputWindow(f.View) { Left = 234 };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        window.Closed += (_, _) => { count++; closed.TrySetResult(); };
        f.View.MoveAvatar(.1, .1);
        f.Delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = f.View.SaveAvatarAsync();
        f.View.MoveAvatar(.2, .2);
        var latest = f.View.Avatar;
        window.Close();
        window.Close();
        Assert.False(closed.Task.IsCompleted);
        f.Delay.SetResult();
        Assert.True(await first);
        await closed.Task;
        Assert.Equal(1, count);
        Assert.False(f.View.HasUnsavedChanges);
        Assert.Equal(latest, (await f.ReadProfileAsync()).Display.Avatar);
        Assert.Equal(234, (await f.Settings.LoadAsync()).Value.OutputWindow.Left);
    });

    private static Task RunAsync(Func<Fixture, Task> test)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    using (var fixture = new Fixture())
                    {
                        await test(fixture);
                    }
                    result.SetResult();
                }
                catch (Exception error) { result.SetException(error); }
                finally { dispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class Committer : IAtomicFileCommitter
    {
        public bool Fail { get; set; }

        public void Commit(string temporaryPath, string targetPath, string backupPath)
        {
            if (Fail) throw new IOException("Simulated write failure");
            new AtomicFileCommitter().Commit(temporaryPath, targetPath, backupPath);
        }
    }

    private sealed class Fixture : IProfileRepository, IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        private readonly CharacterProfile _profile = CharacterProfile.CreateDefault("Test", DateTimeOffset.UtcNow);
        private readonly ProfileRepository _profiles;
        private readonly WasapiMicrophoneMonitor _audio = new();
        private readonly RollingFileLogger _logger;
        public Committer ProfileCommit { get; } = new();
        public Committer SettingsCommit { get; } = new();
        public TaskCompletionSource? Delay { get; set; }
        public ApplicationSettingsRepository Settings { get; }
        public CharacterOutputViewModel View { get; }

        public Fixture()
        {
            var paths = new AppDataPaths(_root.FullName);
            _logger = new RollingFileLogger(paths.LogsPath);
            _profiles = new ProfileRepository(paths, ProfileCommit);
            Settings = new ApplicationSettingsRepository(paths, SettingsCommit);
            View = new CharacterOutputViewModel(_profile, ApplicationSettings.CreateDefault(),
                Path.Combine(AppContext.BaseDirectory, "test.png"), _audio, Settings, this, paths,
                new ManagedImageImporter(), new VelopackApplicationUpdateService(), _logger);
        }

        public async Task SaveAsync(CharacterProfile profile, CancellationToken cancellationToken)
        {
            if (Delay is not null) await Delay.Task;
            await _profiles.SaveAsync(profile, cancellationToken);
        }

        public Task<RepositoryLoadResult<CharacterProfile>> LoadAsync(ProfileId profileId,
            Func<CharacterProfile> defaultFactory, CancellationToken cancellationToken) =>
            _profiles.LoadAsync(profileId, defaultFactory, cancellationToken);

        public async Task<CharacterProfile> ReadProfileAsync() =>
            (await _profiles.LoadAsync(_profile.ProfileId, () => throw new InvalidDataException())).Value;

        public void Dispose()
        {
            View.Dispose();
            Settings.Dispose();
            _audio.Dispose();
            _logger.Dispose();
            _root.Delete(true);
        }
    }
}
