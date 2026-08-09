using System.Windows.Media.Imaging;

namespace VTool.App.Services;

public static class BitmapLoader
{
    private const int MaximumDecodedDimension = 2048;

    public static BitmapSource Load(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var metadata = BitmapFrame.Create(
            stream,
            BitmapCreateOptions.DelayCreation | BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.None);
        var decodeWidth = metadata.PixelWidth;
        var decodeHeight = metadata.PixelHeight;
        stream.Position = 0;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        if (Math.Max(decodeWidth, decodeHeight) > MaximumDecodedDimension)
        {
            if (decodeWidth >= decodeHeight)
            {
                image.DecodePixelWidth = MaximumDecodedDimension;
            }
            else
            {
                image.DecodePixelHeight = MaximumDecodedDimension;
            }
        }

        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
