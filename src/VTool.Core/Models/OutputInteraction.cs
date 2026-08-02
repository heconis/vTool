namespace VTool.Core.Models;

public static class OutputInteractionCalculator
{
    public const double MinimumScale = 0.20;
    public const double MaximumScale = 3.00;
    private const double MaximumOffset = 0.90;

    public static AvatarPlacement Move(AvatarPlacement current, double normalizedX, double normalizedY)
    {
        ArgumentNullException.ThrowIfNull(current);
        return current with
        {
            OffsetX = Math.Clamp(current.OffsetX + FiniteOrZero(normalizedX), -MaximumOffset, MaximumOffset),
            OffsetY = Math.Clamp(current.OffsetY + FiniteOrZero(normalizedY), -MaximumOffset, MaximumOffset),
        };
    }

    public static AvatarPlacement Scale(AvatarPlacement current, double wheelNotches)
    {
        ArgumentNullException.ThrowIfNull(current);
        var notches = double.IsFinite(wheelNotches) ? wheelNotches : 0;
        var scale = current.Scale * Math.Pow(1.08, notches);
        return current with { Scale = Math.Clamp(scale, MinimumScale, MaximumScale) };
    }

    private static double FiniteOrZero(double value) => double.IsFinite(value) ? value : 0;
}
