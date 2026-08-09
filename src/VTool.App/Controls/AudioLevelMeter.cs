using System.Windows;
using System.Windows.Media;

namespace VTool.App.Controls;

public sealed class AudioLevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level),
        typeof(double),
        typeof(AudioLevelMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender, null, CoerceLevel));

    public static readonly DependencyProperty SegmentCountProperty = DependencyProperty.Register(
        nameof(SegmentCount),
        typeof(int),
        typeof(AudioLevelMeter),
        new FrameworkPropertyMetadata(30, FrameworkPropertyMetadataOptions.AffectsRender, null, CoerceSegmentCount));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum),
        typeof(double),
        typeof(AudioLevelMeter),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender, null, CoerceMaximum));

    public static readonly DependencyProperty ActiveBrushProperty = DependencyProperty.Register(
        nameof(ActiveBrush),
        typeof(Brush),
        typeof(AudioLevelMeter),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(91, 187, 46)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty InactiveBrushProperty = DependencyProperty.Register(
        nameof(InactiveBrush),
        typeof(Brush),
        typeof(AudioLevelMeter),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(226, 230, 234)), FrameworkPropertyMetadataOptions.AffectsRender));

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public int SegmentCount
    {
        get => (int)GetValue(SegmentCountProperty);
        set => SetValue(SegmentCountProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public Brush ActiveBrush
    {
        get => (Brush)GetValue(ActiveBrushProperty);
        set => SetValue(ActiveBrushProperty, value);
    }

    public Brush InactiveBrush
    {
        get => (Brush)GetValue(InactiveBrushProperty);
        set => SetValue(InactiveBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var count = SegmentCount;
        var gap = Math.Max(3d, ActualWidth * 0.008);
        var segmentWidth = Math.Max(2d, (ActualWidth - (gap * (count - 1))) / count);
        var normalizedLevel = Math.Clamp(Level / Maximum, 0d, 1d);
        var activeSegments = (int)Math.Round(normalizedLevel * count, MidpointRounding.AwayFromZero);
        var radius = Math.Min(segmentWidth / 2, ActualHeight / 2);

        for (var index = 0; index < count; index++)
        {
            var x = index * (segmentWidth + gap);
            var rect = new Rect(x, 0, segmentWidth, ActualHeight);
            drawingContext.DrawRoundedRectangle(index < activeSegments ? ActiveBrush : InactiveBrush, null, rect, radius, radius);
        }
    }

    private static object CoerceLevel(DependencyObject dependencyObject, object baseValue) =>
        Math.Max(0d, (double)baseValue);

    private static object CoerceMaximum(DependencyObject dependencyObject, object baseValue) =>
        Math.Max(double.Epsilon, (double)baseValue);

    private static object CoerceSegmentCount(DependencyObject dependencyObject, object baseValue) =>
        Math.Clamp((int)baseValue, 4, 64);
}
