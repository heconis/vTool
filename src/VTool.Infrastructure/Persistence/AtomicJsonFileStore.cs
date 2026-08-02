using System.Text.Json;
using VTool.Core.Validation;

namespace VTool.Infrastructure.Persistence;

public enum JsonLoadSource
{
    Primary,
    Backup,
    Defaults,
}

public sealed record JsonLoadResult<T>(
    T Value,
    JsonLoadSource Source,
    bool WasMissing,
    string? DiagnosticCode = null);

public interface IAtomicFileCommitter
{
    void Commit(string temporaryPath, string targetPath, string backupPath);
}

public sealed class AtomicFileCommitter : IAtomicFileCommitter
{
    public void Commit(string temporaryPath, string targetPath, string backupPath)
    {
        if (File.Exists(targetPath))
        {
            File.Replace(temporaryPath, targetPath, backupPath, ignoreMetadataErrors: true);
            return;
        }

        File.Move(temporaryPath, targetPath);
    }
}

public sealed class AtomicJsonFileStore<T> : IDisposable
    where T : class
{
    private readonly string _filePath;
    private readonly string _backupPath;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly Action<T> _validate;
    private readonly Func<T> _defaultFactory;
    private readonly IAtomicFileCommitter _committer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public AtomicJsonFileStore(
        string filePath,
        JsonSerializerOptions serializerOptions,
        Action<T> validate,
        Func<T> defaultFactory,
        IAtomicFileCommitter? committer = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
        _backupPath = $"{_filePath}.bak";
        _serializerOptions = serializerOptions ?? throw new ArgumentNullException(nameof(serializerOptions));
        _validate = validate ?? throw new ArgumentNullException(nameof(validate));
        _defaultFactory = defaultFactory ?? throw new ArgumentNullException(nameof(defaultFactory));
        _committer = committer ?? new AtomicFileCommitter();
    }

    public async Task<JsonLoadResult<T>> LoadAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var primaryExists = File.Exists(_filePath);
            var backupExists = File.Exists(_backupPath);
            var primary = await TryReadAsync(_filePath, cancellationToken).ConfigureAwait(false);
            if (primary.Value is not null)
            {
                return new JsonLoadResult<T>(primary.Value, JsonLoadSource.Primary, WasMissing: false);
            }

            var backup = await TryReadAsync(_backupPath, cancellationToken).ConfigureAwait(false);
            if (backup.Value is not null)
            {
                return new JsonLoadResult<T>(
                    backup.Value,
                    JsonLoadSource.Backup,
                    WasMissing: false,
                    primary.ErrorCode ?? "primaryMissing");
            }

            var defaults = _defaultFactory();
            _validate(defaults);
            var wasMissing = !primaryExists && !backupExists;
            return new JsonLoadResult<T>(
                defaults,
                JsonLoadSource.Defaults,
                wasMissing,
                wasMissing ? null : CombineErrors(primary.ErrorCode, backup.ErrorCode));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(T value, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(value);
        _validate(value);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? temporaryPath = null;
        try
        {
            var directory = Path.GetDirectoryName(_filePath)
                ?? throw new InvalidOperationException("Settings file must have a containing directory.");
            Directory.CreateDirectory(directory);
            temporaryPath = Path.Combine(directory, $"{Path.GetFileName(_filePath)}.tmp-{Guid.NewGuid():D}");

            await WriteAndFlushAsync(temporaryPath, value, cancellationToken).ConfigureAwait(false);
            var verification = await TryReadAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            if (verification.Value is null)
            {
                throw new InvalidDataException($"Temporary JSON verification failed: {verification.ErrorCode}");
            }

            cancellationToken.ThrowIfCancellationRequested();
            _committer.Commit(temporaryPath, _filePath, _backupPath);
            temporaryPath = null;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                TryDelete(temporaryPath);
            }

            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gate.Dispose();
    }

    private async Task<(T? Value, string? ErrorCode)> TryReadAsync(
        string path,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return (null, null);
        }

        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var value = await JsonSerializer.DeserializeAsync<T>(stream, _serializerOptions, cancellationToken)
                .ConfigureAwait(false);
            if (value is null)
            {
                return (null, "documentEmpty");
            }

            _validate(value);
            return (value, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (JsonException)
        {
            return (null, "jsonInvalid");
        }
        catch (IOException)
        {
            return (null, "readFailed");
        }
        catch (UnauthorizedAccessException)
        {
            return (null, "accessDenied");
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or InvalidDataException
                or DomainValidationException
                or UnsupportedSchemaVersionException)
        {
            return (null, "contentInvalid");
        }
    }

    private async Task WriteAndFlushAsync(string path, T value, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 16 * 1024,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await JsonSerializer.SerializeAsync(stream, value, _serializerOptions, cancellationToken)
            .ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static string? CombineErrors(string? primary, string? backup)
    {
        if (primary is null)
        {
            return backup;
        }

        return backup is null ? primary : $"{primary};{backup}";
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A stale temporary file is safe to remove during a later maintenance pass.
        }
    }
}
