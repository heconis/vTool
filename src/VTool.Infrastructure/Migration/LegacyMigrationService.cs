using System.Globalization;
using System.Text.Json;
using VTool.Core.Models;
using VTool.Core.Validation;
using VTool.Infrastructure.Assets;
using VTool.Infrastructure.Persistence;

namespace VTool.Infrastructure.Migration;

public sealed class LegacyMigrationException : Exception
{
    public LegacyMigrationException(string message, LegacyMigrationResult result, Exception? innerException = null)
        : base(message, innerException)
    {
        Result = result;
    }

    public LegacyMigrationResult Result { get; }
}

public sealed class LegacyMigrationService
{
    private const string ImporterVersion = "1";
    private static readonly IReadOnlyDictionary<string, string> RoleNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["oc"] = "通常",
            ["ms"] = "口あき（小）",
            ["oo"] = "口あき",
            ["ml"] = "口あき（大）",
            ["cc"] = "目閉じ",
            ["co"] = "目閉じ（口あき）",
        };

    private readonly AppDataPaths _paths;
    private readonly LegacySettingsReader _reader;
    private readonly ManagedImageImporter _imageImporter;
    private readonly Func<DateTimeOffset> _clock;

    public LegacyMigrationService(
        AppDataPaths paths,
        LegacySettingsReader reader,
        ManagedImageImporter imageImporter,
        Func<DateTimeOffset>? clock = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _imageImporter = imageImporter ?? throw new ArgumentNullException(nameof(imageImporter));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public async Task<LegacyProfileImport> ImportAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        LegacyDatabaseSnapshot? snapshot = null;
        var issues = new List<LegacyMigrationIssue>();
        var replacements = new List<string>();
        var stagingDirectory = Path.Combine(_paths.MigrationPath, $"staging-{Guid.NewGuid():D}");

        try
        {
            snapshot = await _reader.ReadAsync(databasePath, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(stagingDirectory);
            var assetsDirectory = Path.Combine(stagingDirectory, "assets");
            var assetsBySource = new Dictionary<string, ManagedAsset>(StringComparer.OrdinalIgnoreCase);
            var assetsByTabAndRole = new Dictionary<(int Tab, string Role), ManagedAsset>();

            foreach (var image in snapshot.Images.Where(image => RoleNames.ContainsKey(image.Role)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sourceKey = GetSourceKey(image);
                if (!assetsBySource.TryGetValue(sourceKey, out var asset))
                {
                    try
                    {
                        asset = await ImportImageAsync(snapshot, image, assetsDirectory, cancellationToken)
                            .ConfigureAwait(false);
                        assetsBySource[sourceKey] = asset;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        issues.Add(new LegacyMigrationIssue
                        {
                            Code = "image-unavailable",
                            ItemName = $"表情{image.TabNumber}・{RoleNames[image.Role]}",
                            Reason = exception.Message,
                        });
                        continue;
                    }
                }

                assetsByTabAndRole[(image.TabNumber, image.Role)] = asset;
            }

            var tabs = snapshot.Tabs.OrderBy(tab => tab.Id).Take(5).ToArray();
            var expressionIds = tabs.ToDictionary(tab => tab.Id, _ => ExpressionId.New());
            var expressions = tabs.Select((tab, index) => new Expression
            {
                ExpressionId = expressionIds[tab.Id],
                Name = index == 0 ? "通常" : $"表情{index + 1}",
                SortOrder = index,
                Hotkey = new Hotkey([HotkeyModifier.Alt], $"d{index + 1}"),
                Images = CreateExpressionImages(tab, assetsByTabAndRole),
            }).ToArray();

            var normalExpression = expressions.FirstOrDefault(expression => expression.Images.Normal is not null);
            if (normalExpression is null)
            {
                throw new InvalidDataException("引き継げる通常画像が見つかりませんでした。");
            }

            var activeTab = ReadInt(snapshot.Settings, "tab_num", tabs[0].Id);
            var activeExpression = expressions.FirstOrDefault(
                expression => expression.ExpressionId == expressionIds.GetValueOrDefault(activeTab));
            if (activeExpression is null)
            {
                replacements.Add("選択中の表情");
                activeExpression = normalExpression;
            }

            var now = _clock().ToUniversalTime();
            var profileId = ProfileId.New();
            var profile = new CharacterProfile
            {
                ProfileId = profileId,
                Name = "メイン",
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                BaseExpressionId = normalExpression.ExpressionId,
                ActiveExpressionId = activeExpression.ExpressionId,
                Assets = assetsBySource.Values.ToArray(),
                Expressions = expressions,
                Audio = CreateAudioSettings(snapshot.Settings, replacements),
                Motion = CreateMotionSettings(snapshot.Settings),
                Display = CreateDisplaySettings(snapshot.Settings, replacements),
            };
            CharacterProfileValidator.Validate(profile);
            await WriteProfileAsync(stagingDirectory, profile, cancellationToken).ConfigureAwait(false);
            await EnsureSourceUnchangedAsync(snapshot, cancellationToken).ConfigureAwait(false);

            var finalDirectory = _paths.GetProfileDirectory(profileId);
            Directory.CreateDirectory(_paths.ProfilesPath);
            Directory.Move(stagingDirectory, finalDirectory);
            var result = CreateResult(
                snapshot,
                issues.Count == 0 && replacements.Count == 0
                    ? LegacyMigrationStatus.Success
                    : LegacyMigrationStatus.PartialSuccess,
                expressions.Length,
                assetsBySource.Count,
                replacements,
                issues);
            await WriteResultAsync(result, cancellationToken).ConfigureAwait(false);

            var normalAsset = profile.Assets.Single(asset => asset.AssetId == normalExpression.Images.Normal!.Value);
            var normalPath = _paths.ResolveContainedRelativePath(finalDirectory, normalAsset.RelativePath);
            return new LegacyProfileImport(profile, normalAsset, normalPath, result);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            var result = snapshot is null
                ? CreateUnknownFailureResult(databasePath, exception)
                : CreateResult(
                    snapshot,
                    LegacyMigrationStatus.Failed,
                    0,
                    0,
                    replacements,
                    [.. issues, new LegacyMigrationIssue
                    {
                        Code = "migration-failed",
                        ItemName = "設定の引き継ぎ",
                        Reason = exception.Message,
                    }]);
            await WriteResultAsync(result, CancellationToken.None).ConfigureAwait(false);
            throw new LegacyMigrationException("旧版設定を引き継げませんでした。", result, exception);
        }
        finally
        {
            TryDeleteDirectory(stagingDirectory);
        }
    }

    private async Task<ManagedAsset> ImportImageAsync(
        LegacyDatabaseSnapshot snapshot,
        LegacyImageReference image,
        string assetsDirectory,
        CancellationToken cancellationToken)
    {
        if (image.Source.Length != 2)
        {
            var path = LegacySettingsReader.ResolveExternalImagePath(image.Source)
                ?? throw new FileNotFoundException("画像の保存場所を読み取れませんでした。");
            return await _imageImporter.ImportAsync(path, assetsDirectory, cancellationToken).ConfigureAwait(false);
        }

        if (!snapshot.EmbeddedImages.TryGetValue(image.Source, out var encoded))
        {
            throw new FileNotFoundException("旧版の組み込み画像が見つかりませんでした。");
        }

        var temporaryImage = Path.Combine(
            Path.GetDirectoryName(assetsDirectory)!,
            $"embedded-{Guid.NewGuid():N}.png");
        try
        {
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(encoded);
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException("旧版の組み込み画像が壊れています。", exception);
            }

            await File.WriteAllBytesAsync(temporaryImage, bytes, cancellationToken).ConfigureAwait(false);
            return await _imageImporter.ImportAsync(temporaryImage, assetsDirectory, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDeleteFile(temporaryImage);
        }
    }

    private static ExpressionImages CreateExpressionImages(
        LegacyTab tab,
        IReadOnlyDictionary<(int Tab, string Role), ManagedAsset> images) => new()
        {
            Normal = GetAssetId(images, tab.Id, "oc"),
            MouthSmall = tab.SmallMouthEnabled ? GetAssetId(images, tab.Id, "ms") : null,
            MouthStandard = GetAssetId(images, tab.Id, "oo"),
            MouthLarge = tab.LargeMouthEnabled ? GetAssetId(images, tab.Id, "ml") : null,
            EyesClosedIdle = GetAssetId(images, tab.Id, "cc"),
            EyesClosedSpeaking = GetAssetId(images, tab.Id, "co"),
        };

    private static AssetId? GetAssetId(
        IReadOnlyDictionary<(int Tab, string Role), ManagedAsset> images,
        int tab,
        string role) => images.TryGetValue((tab, role), out var asset) ? asset.AssetId : null;

    private static AudioSettings CreateAudioSettings(
        IReadOnlyDictionary<string, string> settings,
        ICollection<string> replacements)
    {
        var small = ReadPercent(settings, "small_volume_threshold", 0.25);
        var standard = ReadPercent(settings, "volume_threshold", 0.50);
        var large = ReadPercent(settings, "large_volume_threshold", 0.75);
        if (small > standard || standard > large)
        {
            replacements.Add("音量しきい値");
            (small, standard, large) = (0.25, 0.50, 0.75);
        }

        return new AudioSettings
        {
            Microphone = new AudioEndpointSettings { Selection = AudioEndpointSelection.NotConfigured },
            AutomaticThreshold = false,
            Thresholds = new AudioThresholds { Small = small, Standard = standard, Large = large },
            Decay = ReadBoolean(settings, "is_decay", true) ? Strength.Standard : Strength.Small,
        };
    }

    private static MotionSettings CreateMotionSettings(IReadOnlyDictionary<string, string> settings)
    {
        var blink = ReadInt(settings, "blink_num", 3);
        var breathing = ReadInt(settings, "breath_num", 3);
        return new MotionSettings
        {
            BlinkEnabled = blink > 0,
            BlinkFrequency = blink <= 2 ? Frequency.Low : blink >= 4 ? Frequency.High : Frequency.Standard,
            BreathingEnabled = ReadBoolean(settings, "breathing", true),
            BreathingStrength = breathing <= 2 ? Strength.Small : breathing >= 4 ? Strength.Large : Strength.Standard,
        };
    }

    private static DisplaySettings CreateDisplaySettings(
        IReadOnlyDictionary<string, string> settings,
        ICollection<string> replacements)
    {
        var color = "#EAF5FFFF";
        if (settings.TryGetValue("background_color", out var encodedColor))
        {
            var values = encodedColor.Split(',', StringSplitOptions.TrimEntries);
            if (values.Length == 4
                && values.Select(ParseColorComponent).All(value => value.HasValue))
            {
                var components = values.Select(ParseColorComponent).Select(value => value!.Value).ToArray();
                color = $"#{components[0]:X2}{components[1]:X2}{components[2]:X2}{components[3]:X2}";
            }
            else
            {
                replacements.Add("背景色");
            }
        }

        return new DisplaySettings
        {
            BackgroundMode = ReadBoolean(settings, "transparent", false)
                ? BackgroundMode.Transparent
                : BackgroundMode.Solid,
            BackgroundColor = color,
        };
    }

    private static int? ParseColorComponent(string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            || !double.IsFinite(parsed))
        {
            return null;
        }

        return (int)Math.Round(Math.Clamp(parsed, 0, 255), MidpointRounding.AwayFromZero);
    }

    private static double ReadPercent(IReadOnlyDictionary<string, string> settings, string key, double fallback) =>
        settings.TryGetValue(key, out var value)
        && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
        && double.IsFinite(parsed)
            ? Math.Clamp(parsed / 100d, 0, 1)
            : fallback;

    private static int ReadInt(IReadOnlyDictionary<string, string> settings, string key, int fallback) =>
        settings.TryGetValue(key, out var value)
        && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static bool ReadBoolean(IReadOnlyDictionary<string, string> settings, string key, bool fallback) =>
        settings.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed) ? parsed : fallback;

    private static string GetSourceKey(LegacyImageReference image) => image.Source.Length == 2
        ? $"embedded:{image.Source.ToLowerInvariant()}"
        : $"file:{LegacySettingsReader.ResolveExternalImagePath(image.Source) ?? image.Source}";

    private static async Task WriteProfileAsync(
        string stagingDirectory,
        CharacterProfile profile,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(stagingDirectory, "profile.json");
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            64 * 1024,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await JsonSerializer.SerializeAsync(stream, profile, VToolJsonSerializer.CreateOptions(), cancellationToken)
            .ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static async Task EnsureSourceUnchangedAsync(
        LegacyDatabaseSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var info = new FileInfo(snapshot.DatabasePath);
        var hash = await LegacySettingsReader.ComputeSha256Async(snapshot.DatabasePath, cancellationToken)
            .ConfigureAwait(false);
        if (!info.Exists
            || info.Length != snapshot.Size
            || new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero) != snapshot.LastWriteTimeUtc
            || !string.Equals(hash, snapshot.Fingerprint, StringComparison.Ordinal))
        {
            throw new IOException("引き継ぎ中に旧版の設定ファイルが変更されました。");
        }
    }

    private LegacyMigrationResult CreateResult(
        LegacyDatabaseSnapshot snapshot,
        LegacyMigrationStatus status,
        int expressions,
        int images,
        IReadOnlyList<string> replacements,
        IReadOnlyList<LegacyMigrationIssue> issues) => new()
        {
            SourceFingerprint = snapshot.Fingerprint,
            SourceSize = snapshot.Size,
            SourceLastWriteTimeUtc = snapshot.LastWriteTimeUtc,
            ImportedAtUtc = _clock().ToUniversalTime(),
            ImporterVersion = ImporterVersion,
            Status = status,
            RestoredExpressionCount = expressions,
            RestoredImageCount = images,
            ReplacedSettings = replacements,
            Issues = issues,
        };

    private LegacyMigrationResult CreateUnknownFailureResult(string databasePath, Exception exception)
    {
        var info = new FileInfo(databasePath);
        return new LegacyMigrationResult
        {
            SourceFingerprint = "unavailable",
            SourceSize = info.Exists ? info.Length : 0,
            SourceLastWriteTimeUtc = info.Exists
                ? new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)
                : DateTimeOffset.UnixEpoch,
            ImportedAtUtc = _clock().ToUniversalTime(),
            ImporterVersion = ImporterVersion,
            Status = LegacyMigrationStatus.Failed,
            RestoredExpressionCount = 0,
            RestoredImageCount = 0,
            Issues =
            [
                new LegacyMigrationIssue
                {
                    Code = "database-unreadable",
                    ItemName = "旧版設定ファイル",
                    Reason = exception.Message,
                },
            ],
        };
    }

    private async Task WriteResultAsync(LegacyMigrationResult result, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.MigrationPath);
        var temporaryPath = $"{_paths.LegacyMigrationResultPath}.tmp-{Guid.NewGuid():D}";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                32 * 1024,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, result, VToolJsonSerializer.CreateOptions(), cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, _paths.LegacyMigrationResultPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(temporaryPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
