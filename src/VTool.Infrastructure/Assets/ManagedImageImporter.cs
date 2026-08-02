using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using VTool.Core.Models;

namespace VTool.Infrastructure.Assets;

public enum ImageImportError
{
    FileNotFound,
    UnsupportedFormat,
    FileTooLarge,
    DimensionsTooLarge,
    DecodeFailed,
    CopyFailed,
}

public sealed class ImageImportException : Exception
{
    public ImageImportException(ImageImportError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public ImageImportError Error { get; }
}

public sealed class ManagedImageImporter
{
    private const long MaximumFileBytes = 50L * 1024 * 1024;
    private const int MaximumDimension = 16384;
    private const long MaximumPixels = 100_000_000;

    public async Task<ManagedAsset> ImportAsync(
        string sourcePath,
        string destinationAssetsDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationAssetsDirectory);

        var fullSourcePath = Path.GetFullPath(sourcePath);
        if (!File.Exists(fullSourcePath))
        {
            throw new ImageImportException(ImageImportError.FileNotFound, "The selected image does not exist.");
        }

        var fileInfo = new FileInfo(fullSourcePath);
        if (fileInfo.Length is <= 0 or > MaximumFileBytes)
        {
            throw new ImageImportException(ImageImportError.FileTooLarge, "The selected image has an unsupported file size.");
        }

        var metadata = await Task.Run(() => ReadMetadata(fullSourcePath), cancellationToken).ConfigureAwait(false);
        var sha256 = await ComputeSha256Async(fullSourcePath, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        Directory.CreateDirectory(destinationAssetsDirectory);
        var assetId = AssetId.New();
        var fileName = $"{assetId}{metadata.Extension}";
        var destinationPath = Path.Combine(destinationAssetsDirectory, fileName);
        var temporaryPath = $"{destinationPath}.tmp-{Guid.NewGuid():D}";

        try
        {
            await using (var source = new FileStream(
                fullSourcePath,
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
        }
        catch (OperationCanceledException)
        {
            TryDelete(temporaryPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporaryPath);
            throw new ImageImportException(ImageImportError.CopyFailed, "The image could not be copied.", exception);
        }

        return new ManagedAsset
        {
            AssetId = assetId,
            RelativePath = $"assets/{fileName}",
            OriginalFileName = Path.GetFileName(fullSourcePath),
            MediaType = metadata.MediaType,
            Sha256 = sha256,
            PixelWidth = metadata.PixelWidth,
            PixelHeight = metadata.PixelHeight,
        };
    }

    private static ImageMetadata ReadMetadata(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = BitmapDecoder.Create(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault()
                ?? throw new ImageImportException(ImageImportError.DecodeFailed, "The image does not contain a frame.");
            if (frame.PixelWidth <= 0
                || frame.PixelHeight <= 0
                || frame.PixelWidth > MaximumDimension
                || frame.PixelHeight > MaximumDimension
                || (long)frame.PixelWidth * frame.PixelHeight > MaximumPixels)
            {
                throw new ImageImportException(ImageImportError.DimensionsTooLarge, "The image dimensions are too large.");
            }

            return decoder switch
            {
                PngBitmapDecoder => new ImageMetadata(".png", "image/png", frame.PixelWidth, frame.PixelHeight),
                JpegBitmapDecoder => new ImageMetadata(".jpg", "image/jpeg", frame.PixelWidth, frame.PixelHeight),
                GifBitmapDecoder => new ImageMetadata(".gif", "image/gif", frame.PixelWidth, frame.PixelHeight),
                _ => throw new ImageImportException(ImageImportError.UnsupportedFormat, "The image format is not supported."),
            };
        }
        catch (ImageImportException)
        {
            throw;
        }
        catch (Exception exception) when (exception is NotSupportedException or FileFormatException or IOException)
        {
            throw new ImageImportException(ImageImportError.DecodeFailed, "The image could not be decoded.", exception);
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

    private sealed record ImageMetadata(
        string Extension,
        string MediaType,
        int PixelWidth,
        int PixelHeight);
}
