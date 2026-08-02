using VTool.Core.Models;

namespace VTool.Core.Ports;

public enum RepositoryLoadSource
{
    Primary,
    Backup,
    Defaults,
}

public sealed record RepositoryLoadResult<T>(
    T Value,
    RepositoryLoadSource Source,
    bool WasMissing,
    string? DiagnosticCode = null);

public interface IApplicationSettingsRepository
{
    Task<RepositoryLoadResult<ApplicationSettings>> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default);
}

public interface IProfileRepository
{
    Task<RepositoryLoadResult<CharacterProfile>> LoadAsync(
        ProfileId profileId,
        Func<CharacterProfile> defaultFactory,
        CancellationToken cancellationToken = default);

    Task SaveAsync(CharacterProfile profile, CancellationToken cancellationToken = default);
}
