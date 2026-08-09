using VTool.Infrastructure.Assets;

namespace VTool.Infrastructure.Tests;

public sealed class AlphaPixelPreprocessorTests
{
    [Fact]
    public void PremultiplyBgra_ClearsHiddenColorFromTransparentPixels()
    {
        byte[] pixels = [255, 240, 230, 0];

        AlphaPixelPreprocessor.PremultiplyBgra(pixels);

        Assert.Equal(new byte[] { 0, 0, 0, 0 }, pixels);
    }

    [Fact]
    public void PremultiplyBgra_MultipliesPartialAlphaWithRounding()
    {
        byte[] pixels = [200, 100, 50, 128];

        AlphaPixelPreprocessor.PremultiplyBgra(pixels);

        Assert.Equal(new byte[] { 100, 50, 25, 128 }, pixels);
    }

    [Fact]
    public void PremultiplyBgra_PreservesOpaquePixels()
    {
        byte[] pixels = [200, 100, 50, 255];

        AlphaPixelPreprocessor.PremultiplyBgra(pixels);

        Assert.Equal(new byte[] { 200, 100, 50, 255 }, pixels);
    }

    [Fact]
    public void PremultiplyBgra_RejectsIncompletePixels()
    {
        Assert.Throws<ArgumentException>(() =>
            AlphaPixelPreprocessor.PremultiplyBgra(new byte[3]));
    }
}
