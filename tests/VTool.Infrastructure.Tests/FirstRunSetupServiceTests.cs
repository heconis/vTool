using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Persistence;
using VTool.Infrastructure.Setup;

namespace VTool.Infrastructure.Tests;

public sealed class FirstRunSetupServiceTests
{
    [Fact]
    public async Task Draft_RestoresSelectedImageAndLastStepAfterRestart()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "character.png");
        await File.WriteAllBytesAsync(source, TestImage.PngBytes);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "app-data"));
        paths.EnsureCreated();
        using var applicationRepository = new ApplicationSettingsRepository(paths);
        var profileRepository = new ProfileRepository(paths);
        var clock = new FixedClock(new DateTimeOffset(2026, 8, 2, 10, 0, 0, TimeSpan.Zero));

        ProfileId profileId;
        using (var service = new FirstRunSetupService(
            paths,
            applicationRepository,
            profileRepository,
            new ManagedImageImporter(),
            clock.GetUtcNow))
        {
            var draft = await service.LoadDraftAsync();
            draft = await service.SelectImageAsync(draft, source);
            draft = await service.MoveToMicrophoneStepAsync(draft);
            profileId = draft.ProfileId;
        }

        using var reopened = new FirstRunSetupService(
            paths,
            applicationRepository,
            profileRepository,
            new ManagedImageImporter(),
            clock.GetUtcNow);
        var restored = await reopened.LoadDraftAsync();

        Assert.Equal(profileId, restored.ProfileId);
        Assert.Equal(SetupStep.Microphone, restored.LastStep);
        Assert.NotNull(restored.NormalImage);
        Assert.True(File.Exists(reopened.GetDraftImagePath(restored)));
    }

    [Fact]
    public async Task Complete_CreatesProfileCopiesImageAndMarksSetupComplete()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "character.png");
        await File.WriteAllBytesAsync(source, TestImage.PngBytes);
        var originalSource = await File.ReadAllBytesAsync(source);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "app-data"));
        paths.EnsureCreated();
        using var applicationRepository = new ApplicationSettingsRepository(paths);
        var profileRepository = new ProfileRepository(paths);
        using var service = new FirstRunSetupService(
            paths,
            applicationRepository,
            profileRepository,
            new ManagedImageImporter());
        var draft = await service.LoadDraftAsync();
        draft = await service.SelectImageAsync(draft, source);
        draft = await service.MoveToMicrophoneStepAsync(draft);
        var microphone = new AudioInputDevice("stable-endpoint-id", "Test Microphone", IsSystemDefault: false);
        draft = await service.SelectMicrophoneAsync(draft, microphone);
        draft = await service.UpdateVoiceMotionAsync(
            draft,
            brightnessEnabled: false,
            jumpEnabled: true);

        var completion = await service.CompleteAsync(
            draft,
            ApplicationSettings.CreateDefault(),
            skipMicrophone: false);
        var application = await applicationRepository.LoadAsync();
        var profile = await profileRepository.LoadAsync(
            draft.ProfileId,
            () => CharacterProfile.CreateDefault("fallback", DateTimeOffset.UtcNow) with
            {
                ProfileId = draft.ProfileId,
            });

        Assert.True(application.Value.Setup.Completed);
        Assert.Equal(draft.ProfileId, application.Value.CurrentProfileId);
        Assert.Equal(RepositoryLoadSource.Primary, profile.Source);
        Assert.Equal(AudioEndpointSelection.Specific, profile.Value.Audio.Microphone.Selection);
        Assert.Equal("stable-endpoint-id", profile.Value.Audio.Microphone.EndpointId);
        Assert.False(profile.Value.Motion.BrightnessEnabled);
        Assert.True(profile.Value.Motion.JumpEnabled);
        Assert.Equal(
            profile.Value.Expressions[0].Images.Normal,
            profile.Value.Expressions[0].Images.MouthStandard);
        Assert.True(File.Exists(completion.NormalImagePath));
        Assert.False(Directory.Exists(paths.FirstRunDraftDirectory));
        Assert.Equal(originalSource, await File.ReadAllBytesAsync(source));
    }

    [Fact]
    public async Task CompleteWithoutMicrophone_SavesNotConfiguredState()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "character.png");
        await File.WriteAllBytesAsync(source, TestImage.PngBytes);
        var paths = new AppDataPaths(Path.Combine(temporary.Path, "app-data"));
        paths.EnsureCreated();
        using var applicationRepository = new ApplicationSettingsRepository(paths);
        var profileRepository = new ProfileRepository(paths);
        using var service = new FirstRunSetupService(
            paths,
            applicationRepository,
            profileRepository,
            new ManagedImageImporter());
        var draft = await service.SelectImageAsync(await service.LoadDraftAsync(), source);

        var completion = await service.CompleteAsync(
            draft,
            ApplicationSettings.CreateDefault(),
            skipMicrophone: true);

        Assert.Equal(
            AudioEndpointSelection.NotConfigured,
            completion.Profile.Audio.Microphone.Selection);
    }

    private sealed class FixedClock(DateTimeOffset value)
    {
        public DateTimeOffset GetUtcNow() => value;
    }
}
