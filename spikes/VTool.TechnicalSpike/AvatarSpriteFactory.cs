using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VTool.TechnicalSpike;

internal static class AvatarSpriteFactory
{
    private static readonly Lazy<BitmapSource> Idle = new(() => CreateCore(false));
    private static readonly Lazy<BitmapSource> Talking = new(() => CreateCore(true));

    public static BitmapSource Create(bool talking) => talking ? Talking.Value : Idle.Value;

    private static BitmapSource CreateCore(bool talking)
    {
        const int width = 360;
        const int height = 520;

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(125, 211, 252)), null, new Point(180, 330), 150, 180);
            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(254, 215, 170)), null, new Point(180, 150), 112, 120);
            drawing.DrawEllipse(Brushes.White, null, new Point(138, 135), 24, 30);
            drawing.DrawEllipse(Brushes.White, null, new Point(222, 135), 24, 30);
            drawing.DrawEllipse(Brushes.SlateGray, null, new Point(138, 140), 9, 13);
            drawing.DrawEllipse(Brushes.SlateGray, null, new Point(222, 140), 9, 13);
            drawing.DrawEllipse(
                new SolidColorBrush(Color.FromRgb(244, 114, 182)),
                null,
                new Point(180, 205),
                talking ? 31 : 19,
                talking ? 38 : 9);
        }

        var rendered = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rendered.Render(visual);

        // Encode and decode once so this spike exercises the user-image alpha-PNG path.
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rendered));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var result = decoder.Frames[0];
        result.Freeze();
        return result;
    }
}
