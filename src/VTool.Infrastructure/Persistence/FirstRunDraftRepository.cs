using VTool.Core.Models;
using VTool.Core.Ports;
using VTool.Core.Validation;

namespace VTool.Infrastructure.Persistence;

public sealed class FirstRunDraftRepository : IDisposable
{
    private readonly AtomicJsonFileStore<FirstRunDraft> _store;

    public FirstRunDraftRepository(AppDataPaths paths, Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var utcNow = clock ?? (() => DateTimeOffset.UtcNow);
        _store = new AtomicJsonFileStore<FirstRunDraft>(
            paths.FirstRunDraftJsonPath,
            VToolJsonSerializer.CreateOptions(),
            FirstRunDraftValidator.Validate,
            () => FirstRunDraft.CreateDefault(utcNow()));
    }

    public async Task<RepositoryLoadResult<FirstRunDraft>> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return new RepositoryLoadResult<FirstRunDraft>(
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

    public Task SaveAsync(FirstRunDraft draft, CancellationToken cancellationToken = default) =>
        _store.SaveAsync(draft, cancellationToken);

    public void Dispose() => _store.Dispose();
}
