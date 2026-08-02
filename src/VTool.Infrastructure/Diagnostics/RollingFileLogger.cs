using System.IO;
using System.Text;

namespace VTool.Infrastructure.Diagnostics;

public sealed class RollingFileLogger : IDisposable
{
    private readonly object _sync = new();
    private readonly string _logsDirectory;
    private readonly int _retainedFiles;
    private readonly long _maximumFileBytes;
    private StreamWriter _writer;
    private bool _disposed;

    public RollingFileLogger(
        string logsDirectory,
        int retainedFiles = 5,
        long maximumFileBytes = 1024 * 1024)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logsDirectory);
        if (retainedFiles < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retainedFiles));
        }

        if (maximumFileBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumFileBytes));
        }

        _logsDirectory = Path.GetFullPath(logsDirectory);
        _retainedFiles = retainedFiles;
        _maximumFileBytes = maximumFileBytes;
        Directory.CreateDirectory(_logsDirectory);
        DeleteOldLogs(_logsDirectory, _retainedFiles - 1);
        _writer = CreateWriter();
    }

    private StreamWriter CreateWriter()
    {
        var fileName = $"vtool-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log";
        var stream = new FileStream(
            Path.Combine(_logsDirectory, fileName),
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.WriteThrough);
        return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
        };
    }

    public void Information(string eventName, string message) => Write("INFO", eventName, message, null);

    public void Warning(string eventName, string message) => Write("WARN", eventName, message, null);

    public void Error(string eventName, string message, Exception? exception = null) =>
        Write("ERROR", eventName, message, exception);

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer.Dispose();
        }
    }

    private void Write(string level, string eventName, string message, Exception? exception)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_writer.BaseStream.Length >= _maximumFileBytes)
            {
                _writer.Dispose();
                DeleteOldLogs(_logsDirectory, _retainedFiles - 1);
                _writer = CreateWriter();
            }

            var sanitizedMessage = Sanitize(message);
            _writer.WriteLine($"{DateTimeOffset.UtcNow:O} [{level}] {eventName} {sanitizedMessage}");
            if (exception is not null)
            {
                _writer.WriteLine($"{exception.GetType().Name}: {Sanitize(exception.Message)}");
            }
        }
    }

    private static string Sanitize(string value) => value.Replace('\r', ' ').Replace('\n', ' ');

    private static void DeleteOldLogs(string logsDirectory, int filesToKeep)
    {
        var oldFiles = Directory.EnumerateFiles(logsDirectory, "vtool-*.log")
            .OrderByDescending(File.GetCreationTimeUtc)
            .Skip(filesToKeep);
        foreach (var file in oldFiles)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Logging must not prevent the application from starting.
            }
        }
    }
}
