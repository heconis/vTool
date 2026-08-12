using System.Security.Cryptography;
using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Migration;
using VTool.Infrastructure.Persistence;

namespace VTool.Infrastructure.Setup;

public sealed record FirstRunCompletion(
    CharacterProfile Profile,
    ApplicationSettings ApplicationSettings,
    string NormalImagePath);

public sealed record LegacyImportCompletion(
    FirstRunDraft Draft,
    ApplicationSettings ApplicationSettings,
    LegacyMigrationResult Result);

public sealed class FirstRunSetupService : IDisposable
{
    private readonly AppDataPaths _paths;
    private readonly ApplicationSettingsRepository _applicationSettingsRepository;
    private readonly ProfileRepository _profileRepository;
    private readonly FirstRunDraftRepository _draftRepository;
    private readonly ManagedImageImporter _imageImporter;
    private readonly LegacySettingsReader _legacyReader;
    private readonly LegacyMigrationService _legacyMigrationService;
    private readonly Func<DateTimeOffset> _clock;

    public FirstRunSetupService(
        AppDataPaths paths,
        ApplicationSettingsRepository applicationSettingsRepository,
        ProfileRepository profileRepository,
        ManagedImageImporter imageImporter,
        Func<DateTimeOffset>? clock = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _applicationSettingsRepository = applicationSettingsRepository
            ?? throw new ArgumentNullException(nameof(applicationSettingsRepository));
        _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
        _imageImporter = imageImporter ?? throw new ArgumentNullException(nameof(imageImporter));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _draftRepository = new FirstRunDraftRepository(paths, _clock);
        _legacyReader = new LegacySettingsReader();
        _legacyMigrationService = new LegacyMigrationService(paths, _legacyReader, imageImporter, _clock);
    }

    public async Task<FirstRunDraft> LoadDraftAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await _draftRepository.LoadAsync(cancellationToken).ConfigureAwait(false);
        var draft = loaded.Value;
        if (draft.NormalImage is null)
        {
            return draft;
        }

        var imagePath = ResolveDraftImagePath(draft, draft.NormalImage);
        if (File.Exists(imagePath))
        {
            return draft;
        }

        var repaired = draft with
        {
            ProfileId = ProfileId.New(),
            LastStep = SetupStep.Image,
            NormalImage = null,
            ImportedLegacyProfile = false,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(repaired, cancellationToken).ConfigureAwait(false);
        return repaired;
    }

    public async Task<FirstRunDraft> SelectImageAsync(
        FirstRunDraft current,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        var imported = await _imageImporter.ImportAsync(
            sourcePath,
            _paths.FirstRunDraftAssetsPath,
            cancellationToken).ConfigureAwait(false);
        var updated = current with
        {
            ProfileId = current.ImportedLegacyProfile ? ProfileId.New() : current.ProfileId,
            NormalImage = imported,
            ImportedLegacyProfile = false,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };

        try
        {
            await _draftRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            TryDelete(ResolveDraftImagePath(imported));
            throw;
        }

        if (!current.ImportedLegacyProfile
            && current.NormalImage is not null
            && current.NormalImage.AssetId != imported.AssetId)
        {
            TryDelete(ResolveDraftImagePath(current.NormalImage));
        }

        return updated;
    }

    public Task<LegacyMigrationPreview?> DetectLegacySettingsAsync(
        FirstRunDraft draft,
        ApplicationSettings settings,
        bool reconsiderPreviousDecision = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(settings);
        if (draft.NormalImage is not null
            || (!reconsiderPreviousDecision
                && settings.LegacyImport.Decision != LegacyImportDecision.NotAsked))
        {
            return Task.FromResult<LegacyMigrationPreview?>(null);
        }

        return _legacyReader.DetectAsync(_paths.LegacySettingsDatabasePath, cancellationToken);
    }

    public async Task<ApplicationSettings> DeclineLegacySettingsAsync(
        ApplicationSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var updated = settings with
        {
            LegacyImport = settings.LegacyImport with
            {
                Decision = LegacyImportDecision.Declined,
                LastResult = "declined",
            },
        };
        await _applicationSettingsRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<LegacyImportCompletion> ImportLegacySettingsAsync(
        FirstRunDraft draft,
        ApplicationSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(settings);
        var imported = await _legacyMigrationService.ImportAsync(
            _paths.LegacySettingsDatabasePath,
            cancellationToken).ConfigureAwait(false);
        var updatedDraft = draft with
        {
            ProfileId = imported.Profile.ProfileId,
            LastStep = SetupStep.Microphone,
            NormalImage = imported.NormalImage,
            ImportedLegacyProfile = true,
            Microphone = null,
            BrightnessEnabled = imported.Profile.Motion.BrightnessEnabled,
            JumpEnabled = imported.Profile.Motion.JumpEnabled,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(updatedDraft, cancellationToken).ConfigureAwait(false);

        var updatedSettings = settings with
        {
            LegacyImport = settings.LegacyImport with
            {
                Decision = LegacyImportDecision.Accepted,
                SourceFingerprint = imported.Result.SourceFingerprint,
                LastResult = imported.Result.Status.ToString(),
            },
        };
        await _applicationSettingsRepository.SaveAsync(updatedSettings, cancellationToken).ConfigureAwait(false);
        return new LegacyImportCompletion(updatedDraft, updatedSettings, imported.Result);
    }

    public async Task<FirstRunDraft> MoveToImageStepAsync(
        FirstRunDraft current,
        CancellationToken cancellationToken = default)
    {
        var updated = current with
        {
            LastStep = SetupStep.Image,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<FirstRunDraft> MoveToMicrophoneStepAsync(
        FirstRunDraft current,
        CancellationToken cancellationToken = default)
    {
        if (current.NormalImage is null)
        {
            throw new InvalidOperationException("An image must be selected before choosing a microphone.");
        }

        var updated = current with
        {
            LastStep = SetupStep.Microphone,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<FirstRunDraft> SelectMicrophoneAsync(
        FirstRunDraft current,
        AudioInputDevice? microphone,
        CancellationToken cancellationToken = default)
    {
        var updated = current with
        {
            Microphone = microphone,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<FirstRunDraft> UpdateVoiceMotionAsync(
        FirstRunDraft current,
        bool brightnessEnabled,
        bool jumpEnabled,
        CancellationToken cancellationToken = default)
    {
        var updated = current with
        {
            BrightnessEnabled = brightnessEnabled,
            JumpEnabled = jumpEnabled,
            UpdatedAtUtc = _clock().ToUniversalTime(),
        };
        await _draftRepository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public string GetDraftImagePath(FirstRunDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.NormalImage is null
            ? throw new InvalidOperationException("The draft does not contain an image.")
            : ResolveDraftImagePath(draft, draft.NormalImage);
    }

    public async Task<FirstRunCompletion> CompleteAsync(
        FirstRunDraft draft,
        ApplicationSettings currentSettings,
        bool skipMicrophone,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(currentSettings);
        var image = draft.NormalImage
            ?? throw new InvalidOperationException("An image is required to complete setup.");
        var sourceImagePath = ResolveDraftImagePath(draft, image);
        if (!File.Exists(sourceImagePath))
        {
            throw new FileNotFoundException("The selected draft image is missing.", sourceImagePath);
        }

        var now = _clock().ToUniversalTime();
        CharacterProfile profile;
        string profileImagePath;
        if (draft.ImportedLegacyProfile)
        {
            var loaded = await _profileRepository.LoadAsync(
                draft.ProfileId,
                () => throw new InvalidDataException("The imported profile is missing."),
                cancellationToken).ConfigureAwait(false);
            if (loaded.Source != RepositoryLoadSource.Primary)
            {
                throw new InvalidDataException("The imported profile could not be loaded.");
            }

            profile = loaded.Value with
            {
                UpdatedAtUtc = now,
                Audio = loaded.Value.Audio with
                {
                    Microphone = CreateAudioSettings(skipMicrophone ? null : draft.Microphone).Microphone,
                },
                Motion = loaded.Value.Motion with
                {
                    BrightnessEnabled = draft.BrightnessEnabled,
                    JumpEnabled = draft.JumpEnabled,
                },
            };
            profileImagePath = sourceImagePath;
        }
        else
        {
            profileImagePath = await CopyProfileAssetAsync(
                draft.ProfileId,
                image,
                sourceImagePath,
                cancellationToken).ConfigureAwait(false);
            profile = CharacterProfile.CreateDefault("メイン", now) with
            {
                ProfileId = draft.ProfileId,
                Assets = [image],
                Audio = CreateAudioSettings(skipMicrophone ? null : draft.Microphone),
                Motion = new MotionSettings
                {
                    BrightnessEnabled = draft.BrightnessEnabled,
                    JumpEnabled = draft.JumpEnabled,
                },
            };
            var expression = profile.Expressions[0] with
            {
                Images = new ExpressionImages
                {
                    Normal = image.AssetId,
                    MouthStandard = image.AssetId,
                },
            };
            profile = profile with { Expressions = [expression] };
        }

        await _profileRepository.SaveAsync(profile, cancellationToken).ConfigureAwait(false);
        var settings = currentSettings with
        {
            CurrentProfileId = profile.ProfileId,
            Setup = new SetupState
            {
                Completed = true,
                LastStep = SetupStep.Microphone,
                SettingsEntryHintShown = true,
            },
        };
        await _applicationSettingsRepository.SaveAsync(settings, cancellationToken).ConfigureAwait(false);
        TryDeleteCompletedDraft();
        return new FirstRunCompletion(profile, settings, profileImagePath);
    }

    public void Dispose() => _draftRepository.Dispose();

    private static AudioSettings CreateAudioSettings(AudioInputDevice? microphone)
    {
        if (microphone is null)
        {
            return new AudioSettings
            {
                Microphone = new AudioEndpointSettings
                {
                    Selection = AudioEndpointSelection.NotConfigured,
                },
            };
        }

        return new AudioSettings
        {
            Microphone = new AudioEndpointSettings
            {
                Selection = microphone.IsSystemDefault
                    ? AudioEndpointSelection.SystemDefault
                    : AudioEndpointSelection.Specific,
                EndpointId = microphone.IsSystemDefault ? null : microphone.EndpointId,
                DisplayName = microphone.DisplayName,
            },
        };
    }

    private async Task<string> CopyProfileAssetAsync(
        ProfileId profileId,
        ManagedAsset asset,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var profileDirectory = _paths.GetProfileDirectory(profileId);
        var destinationPath = _paths.ResolveContainedRelativePath(profileDirectory, asset.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        if (File.Exists(destinationPath))
        {
            var existingHash = await ComputeSha256Async(destinationPath, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(existingHash, asset.Sha256, StringComparison.Ordinal))
            {
                throw new IOException("An existing managed image has unexpected contents.");
            }

            return destinationPath;
        }

        var temporaryPath = $"{destinationPath}.tmp-{Guid.NewGuid():D}";
        try
        {
            await using (var source = new FileStream(
                sourcePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var destination = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 64 * 1024,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
                destination.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, destinationPath);
            return destinationPath;
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    private string ResolveDraftImagePath(FirstRunDraft draft, ManagedAsset asset) =>
        _paths.ResolveContainedRelativePath(
            draft.ImportedLegacyProfile
                ? _paths.GetProfileDirectory(draft.ProfileId)
                : _paths.FirstRunDraftDirectory,
            asset.RelativePath);

    private string ResolveDraftImagePath(ManagedAsset asset) =>
        _paths.ResolveContainedRelativePath(_paths.FirstRunDraftDirectory, asset.RelativePath);

    private void TryDeleteCompletedDraft()
    {
        try
        {
            if (Directory.Exists(_paths.FirstRunDraftDirectory))
            {
                Directory.Delete(_paths.FirstRunDraftDirectory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
