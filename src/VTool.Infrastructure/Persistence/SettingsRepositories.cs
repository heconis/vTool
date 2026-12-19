using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Core.Validation;

namespace VTool.Infrastructure.Persistence;

public sealed class ApplicationSettingsRepository : IApplicationSettingsRepository, IDisposable
{
    private readonly AtomicJsonFileStore<ApplicationSettings> _store;

    public ApplicationSettingsRepository(AppDataPaths paths, IAtomicFileCommitter? committer = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _store = new AtomicJsonFileStore<ApplicationSettings>(
            paths.ApplicationSettingsPath,
            VToolJsonSerializer.CreateOptions(),
            ApplicationSettingsValidator.Validate,
            ApplicationSettings.CreateDefault,
            committer);
    }

    public async Task<RepositoryLoadResult<ApplicationSettings>> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return Map(result);
    }

    public Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default) =>
        _store.SaveAsync(settings, cancellationToken);

    public void Dispose() => _store.Dispose();

    private static RepositoryLoadResult<ApplicationSettings> Map(JsonLoadResult<ApplicationSettings> result) =>
        new(result.Value, MapSource(result.Source), result.WasMissing, result.DiagnosticCode);

    private static RepositoryLoadSource MapSource(JsonLoadSource source) => source switch
    {
        JsonLoadSource.Primary => RepositoryLoadSource.Primary,
        JsonLoadSource.Backup => RepositoryLoadSource.Backup,
        JsonLoadSource.Defaults => RepositoryLoadSource.Defaults,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };
}

public sealed class ProfileRepository : IProfileRepository
{
    private readonly AppDataPaths _paths;
    private readonly IAtomicFileCommitter? _committer;
    // Reuse the serializer's type metadata across expression changes and autosaves.
    private readonly System.Text.Json.JsonSerializerOptions _serializerOptions = VToolJsonSerializer.CreateOptions();

    public ProfileRepository(AppDataPaths paths, IAtomicFileCommitter? committer = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _committer = committer;
    }

    public async Task<RepositoryLoadResult<CharacterProfile>> LoadAsync(
        ProfileId profileId,
        Func<CharacterProfile> defaultFactory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(defaultFactory);
        using var store = CreateStore(profileId, defaultFactory);
        var result = await store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return new RepositoryLoadResult<CharacterProfile>(
            result.Value,
            result.Source switch
            {
                JsonLoadSource.Primary => RepositoryLoadSource.Primary,
                JsonLoadSource.Backup => RepositoryLoadSource.Backup,
                JsonLoadSource.Defaults => RepositoryLoadSource.Defaults,
                _ => throw new ArgumentOutOfRangeException(nameof(result.Source), result.Source, null),
            },
            result.WasMissing,
            result.DiagnosticCode);
    }

    public async Task SaveAsync(CharacterProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using var store = CreateStore(profile.ProfileId, () => profile);
        await store.SaveAsync(profile, cancellationToken).ConfigureAwait(false);
    }

    private AtomicJsonFileStore<CharacterProfile> CreateStore(
        ProfileId expectedProfileId,
        Func<CharacterProfile> defaultFactory) =>
        new(
            _paths.GetProfileJsonPath(expectedProfileId),
            _serializerOptions,
            profile =>
            {
                CharacterProfileValidator.Validate(profile);
                if (profile.ProfileId != expectedProfileId)
                {
                    throw new InvalidDataException("Profile ID does not match its directory.");
                }
            },
            defaultFactory,
            _committer);
}
