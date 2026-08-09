namespace VTool.Infrastructure.Assets;

public static class AlphaPixelPreprocessor
{
    public static void PremultiplyBgra(Span<byte> pixels)
    {
        if (pixels.Length % 4 != 0)
        {
            throw new ArgumentException("BGRA pixel data must contain complete pixels.", nameof(pixels));
        }

        for (var index = 0; index < pixels.Length; index += 4)
        {
            var alpha = pixels[index + 3];
            if (alpha == byte.MaxValue)
            {
                continue;
            }

            if (alpha == 0)
            {
                pixels[index] = 0;
                pixels[index + 1] = 0;
                pixels[index + 2] = 0;
                continue;
            }

            pixels[index] = Premultiply(pixels[index], alpha);
            pixels[index + 1] = Premultiply(pixels[index + 1], alpha);
            pixels[index + 2] = Premultiply(pixels[index + 2], alpha);
        }
    }

    private static byte Premultiply(byte color, byte alpha) =>
        (byte)(((color * alpha) + 127) / 255);
}
