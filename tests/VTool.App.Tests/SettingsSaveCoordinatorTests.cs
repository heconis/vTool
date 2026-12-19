using System.IO;
using VTool.App.Services;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Diagnostics;

namespace VTool.App.Tests;

public sealed class SettingsSaveCoordinatorTests : IDisposable, IProfileRepository, IApplicationSettingsRepository
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly RollingFileLogger _logger;
    private readonly SettingsSaveCoordinator _saves;
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _writes = [];

    public SettingsSaveCoordinatorTests()
    {
        _logger = new RollingFileLogger(_root.FullName);
        _saves = new SettingsSaveCoordinator(CharacterProfile.CreateDefault("initial", DateTimeOffset.UtcNow),
            ApplicationSettings.CreateDefault(), this, this, _logger);
    }

    [Fact]
    public async Task QueuedWritesUseLatestRevisionAndSkipDuplicates()
    {
        _saves.Profile = _saves.Profile with { Name = "first" };
        var first = _saves.SaveProfileAsync();
        Assert.True(_saves.IsSaving);
        _saves.Settings = _saves.Settings with { CurrentProfileId = _saves.Profile.ProfileId };
        var settings = _saves.SaveSettingsAsync();
        _saves.Profile = _saves.Profile with { Name = "latest" };
        Assert.Equal(["first"], _writes);
        _release.SetResult();
        await Task.WhenAll(first, settings);
        Assert.True(_saves.HasUnsavedChanges);
        Assert.True(await _saves.SaveAllAsync());
        Assert.True(await _saves.SaveAllAsync());
        Assert.Equal(["first", "settings", "latest"], _writes);
        Assert.False(_saves.HasUnsavedChanges);
    }

    [Fact]
    public async Task CancellationLeavesPendingEditAndReleasesGate()
    {
        using var cancellation = new CancellationTokenSource();
        _saves.Profile = _saves.Profile with { Name = "pending" };
        var save = _saves.SaveProfileAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        Assert.False(_saves.HasSaveError);
        Assert.False(_saves.IsSaving);
        Assert.True(_saves.HasUnsavedChanges);
        _release.SetResult();
        Assert.True(await _saves.SaveProfileAsync());
        Assert.False(_saves.HasUnsavedChanges);
    }

    Task IProfileRepository.SaveAsync(CharacterProfile profile, CancellationToken token)
    {
        _writes.Add(profile.Name);
        return _release.Task.WaitAsync(token);
    }

    Task IApplicationSettingsRepository.SaveAsync(ApplicationSettings settings, CancellationToken token)
    {
        _writes.Add("settings");
        return Task.CompletedTask;
    }

    public Task<RepositoryLoadResult<CharacterProfile>> LoadAsync(ProfileId id,
        Func<CharacterProfile> factory, CancellationToken token) => throw new NotSupportedException();

    public Task<RepositoryLoadResult<ApplicationSettings>> LoadAsync(CancellationToken token) =>
        throw new NotSupportedException();

    public void Dispose()
    {
        _logger.Dispose();
        _root.Delete(true);
    }
}
