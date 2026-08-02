using VTool.Infrastructure.Assets;

namespace VTool.Infrastructure.Tests;

public sealed class ManagedImageImporterTests
{
    [Fact]
    public async Task Import_ValidPngCopiesManagedImageAndReadsMetadata()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "source.png");
        await File.WriteAllBytesAsync(source, TestImage.PngBytes);
        var destination = Path.Combine(temporary.Path, "managed");
        var importer = new ManagedImageImporter();

        var asset = await importer.ImportAsync(source, destination);

        Assert.Equal("image/png", asset.MediaType);
        Assert.Equal(1, asset.PixelWidth);
        Assert.Equal(1, asset.PixelHeight);
        Assert.Equal(64, asset.Sha256.Length);
        Assert.Equal("source.png", asset.OriginalFileName);
        Assert.True(File.Exists(Path.Combine(temporary.Path, "managed", Path.GetFileName(asset.RelativePath))));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task Import_InvalidImageDoesNotCreateManagedFile()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "broken.png");
        await File.WriteAllTextAsync(source, "not an image");
        var destination = Path.Combine(temporary.Path, "managed");
        var importer = new ManagedImageImporter();

        var exception = await Assert.ThrowsAsync<ImageImportException>(
            () => importer.ImportAsync(source, destination));

        Assert.Equal(ImageImportError.DecodeFailed, exception.Error);
        Assert.False(Directory.Exists(destination));
    }
}

internal static class TestImage
{
    private const string OnePixelPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Wl2nWQAAAAASUVORK5CYII=";

    public static byte[] PngBytes => Convert.FromBase64String(OnePixelPng);
}
