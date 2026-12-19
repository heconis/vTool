using System.Windows.Media.Imaging;
using VTool.Core.Models;
using VTool.Infrastructure.Diagnostics;
using VTool.Infrastructure.Persistence;

namespace VTool.App.Services;

internal sealed class ExpressionImageCache
{
    private const int AvailableImageCacheCapacity = 8;
    private readonly Dictionary<AssetId, BitmapSource> _availableImages = [];
    private readonly Dictionary<AssetId, LinkedListNode<AssetId>> _availableImageUsageNodes = [];
    private readonly LinkedList<AssetId> _availableImageUsage = [];
    private readonly Dictionary<AssetId, string> _availableImagePaths = [];
    private readonly RollingFileLogger _logger;

    public ExpressionImageCache(CharacterProfile profile, AppDataPaths paths, RollingFileLogger logger,
        string normalImagePath, BitmapSource normalImage)
    {
        _logger = logger;
        var profileDirectory = paths.GetProfileDirectory(profile.ProfileId);
        var knownNormal = FindNormalAsset(profile);
        if (knownNormal is not null)
        {
            CacheAvailableImage(knownNormal.AssetId, normalImage);
            _availableImagePaths[knownNormal.AssetId] = normalImagePath;
        }

        foreach (var asset in profile.Assets)
        {
            if (_availableImagePaths.ContainsKey(asset.AssetId))
            {
                continue;
            }

            try
            {
                var path = paths.ResolveContainedRelativePath(profileDirectory, asset.RelativePath);
                if (File.Exists(path))
                {
                    _availableImagePaths[asset.AssetId] = path;
                }
            }
            catch (Exception exception)
            {
                _logger.Warning("output.assetUnavailable", $"Could not load asset {asset.AssetId}: {exception.Message}");
            }
        }
    }

    public bool Contains(AssetId id) => _availableImagePaths.ContainsKey(id);

    public void Register(AssetId id, string path, BitmapSource image)
    {
        _availableImagePaths[id] = path;
        CacheAvailableImage(id, image);
    }

    public bool TryGet(AssetId assetId, out BitmapSource image)
    {
        if (_availableImages.TryGetValue(assetId, out image!))
        {
            MarkAvailableImageUsed(assetId);
            return true;
        }

        if (!_availableImagePaths.TryGetValue(assetId, out var path))
        {
            image = null!;
            return false;
        }

        try
        {
            image = BitmapLoader.Load(path);
            CacheAvailableImage(assetId, image);
            return true;
        }
        catch (Exception exception)
        {
            _availableImagePaths.Remove(assetId);
            image = null!;
            _logger.Warning("output.assetUnavailable", $"Could not load asset {assetId}: {exception.Message}");
            return false;
        }
    }

    private void CacheAvailableImage(AssetId assetId, BitmapSource image)
    {
        _availableImages[assetId] = image;
        MarkAvailableImageUsed(assetId);
        while (_availableImages.Count > AvailableImageCacheCapacity)
        {
            var leastRecentlyUsed = _availableImageUsage.First!;
            _availableImageUsage.RemoveFirst();
            _availableImageUsageNodes.Remove(leastRecentlyUsed.Value);
            _availableImages.Remove(leastRecentlyUsed.Value);
        }
    }

    private void MarkAvailableImageUsed(AssetId assetId)
    {
        if (_availableImageUsageNodes.TryGetValue(assetId, out var existingNode))
        {
            _availableImageUsage.Remove(existingNode);
            _availableImageUsage.AddLast(existingNode);
            return;
        }

        var node = _availableImageUsage.AddLast(assetId);
        _availableImageUsageNodes.Add(assetId, node);
    }

    public static ManagedAsset? FindNormalAsset(CharacterProfile profile)
    {
        var expression = profile.Expressions.FirstOrDefault(item => item.ExpressionId == profile.ActiveExpressionId)
            ?? profile.Expressions.FirstOrDefault();
        return expression?.Images.Normal is { } assetId
            ? profile.Assets.FirstOrDefault(asset => asset.AssetId == assetId)
            : null;
    }
}
