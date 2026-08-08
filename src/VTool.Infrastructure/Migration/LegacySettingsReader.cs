using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using VTool.Core.Models;

namespace VTool.Infrastructure.Migration;

public sealed class LegacySettingsReader
{
    private static readonly string[] RequiredTables = ["base64", "image_datas", "settings", "tabs"];

    public async Task<LegacyMigrationPreview?> DetectAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(databasePath) || !File.Exists(databasePath))
        {
            return null;
        }

        var snapshot = await ReadAsync(databasePath, cancellationToken).ConfigureAwait(false);
        var available = snapshot.Images.Count(image => IsImageAvailable(snapshot, image));
        return new LegacyMigrationPreview
        {
            SourceFingerprint = snapshot.Fingerprint,
            SourceSize = snapshot.Size,
            SourceLastWriteTimeUtc = snapshot.LastWriteTimeUtc,
            ExpressionCount = snapshot.Tabs.Count,
            AvailableImageCount = available,
            MissingImageCount = snapshot.Images.Count - available,
            DetectedSettings = CreateDetectedSettings(snapshot),
        };
    }

    internal async Task<LegacyDatabaseSnapshot> ReadAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(databasePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException("The legacy settings database does not exist.", fullPath);
        }

        var fingerprint = await ComputeSha256Async(fullPath, cancellationToken).ConfigureAwait(false);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureSchemaAsync(connection, cancellationToken).ConfigureAwait(false);

        var settings = await ReadSettingsAsync(connection, cancellationToken).ConfigureAwait(false);
        var tabs = await ReadTabsAsync(connection, cancellationToken).ConfigureAwait(false);
        var images = await ReadImagesAsync(connection, cancellationToken).ConfigureAwait(false);
        var embedded = await ReadEmbeddedImagesAsync(connection, cancellationToken).ConfigureAwait(false);
        if (tabs.Count == 0 || images.Count == 0)
        {
            throw new InvalidDataException("The legacy settings database does not contain expressions or images.");
        }

        return new LegacyDatabaseSnapshot(
            fullPath,
            fingerprint,
            info.Length,
            info.LastWriteTimeUtc,
            settings,
            tabs,
            images,
            embedded);
    }

    internal static string? ResolveExternalImagePath(string source)
    {
        if (string.IsNullOrWhiteSpace(source) || source.Length == 2)
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(source);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsImageAvailable(LegacyDatabaseSnapshot snapshot, LegacyImageReference image)
    {
        if (image.Source.Length == 2)
        {
            return snapshot.EmbeddedImages.ContainsKey(image.Source);
        }

        var path = ResolveExternalImagePath(image.Source);
        return path is not null && File.Exists(path);
    }

    private static IReadOnlyList<string> CreateDetectedSettings(LegacyDatabaseSnapshot snapshot)
    {
        var result = new List<string> { "表情切り替え", "口パク設定" };
        if (snapshot.Settings.ContainsKey("blink_num"))
        {
            result.Add("まばたき");
        }

        if (snapshot.Settings.ContainsKey("breathing"))
        {
            result.Add("呼吸");
        }

        if (snapshot.Settings.ContainsKey("background_color"))
        {
            result.Add("背景色");
        }

        return result;
    }

    private static async Task EnsureSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            found.Add(reader.GetString(0));
        }

        if (RequiredTables.Any(table => !found.Contains(table)))
        {
            throw new InvalidDataException("The legacy settings database has an unsupported schema.");
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadSettingsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, val FROM settings";
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var key = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture);
            var value = Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(key) && value is not null)
            {
                result[key] = value;
            }
        }

        return result;
    }

    private static async Task<IReadOnlyList<LegacyTab>> ReadTabsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, small_mouse, large_mouse FROM tabs ORDER BY id";
        var result = new List<LegacyTab>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new LegacyTab(
                Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                ParseBoolean(reader.GetValue(1)),
                ParseBoolean(reader.GetValue(2))));
        }

        return result;
    }

    private static async Task<IReadOnlyList<LegacyImageReference>> ReadImagesAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, tab_num, file_path FROM image_datas ORDER BY CAST(tab_num AS INTEGER), key";
        var result = new List<LegacyImageReference>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var role = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture);
            var source = Convert.ToString(reader.GetValue(2), CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(source))
            {
                continue;
            }

            result.Add(new LegacyImageReference(
                Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
                role.ToLowerInvariant(),
                source));
        }

        return result;
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadEmbeddedImagesAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name, base64 FROM base64 WHERE type = 'image'";
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var name = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture);
            var encoded = Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(encoded))
            {
                result[name] = encoded;
            }
        }

        return result;
    }

    private static bool ParseBoolean(object value) =>
        bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed) && parsed;

    internal static async Task<string> ComputeSha256Async(
        string path,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }
}

internal sealed record LegacyDatabaseSnapshot(
    string DatabasePath,
    string Fingerprint,
    long Size,
    DateTimeOffset LastWriteTimeUtc,
    IReadOnlyDictionary<string, string> Settings,
    IReadOnlyList<LegacyTab> Tabs,
    IReadOnlyList<LegacyImageReference> Images,
    IReadOnlyDictionary<string, string> EmbeddedImages);

internal sealed record LegacyTab(int Id, bool SmallMouthEnabled, bool LargeMouthEnabled);

internal sealed record LegacyImageReference(int TabNumber, string Role, string Source);
