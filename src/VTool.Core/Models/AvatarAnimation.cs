namespace VTool.Core.Models;

public static class VoicePoseClassifier
{
    private const double Hysteresis = 0.05;

    public static MouthPose Classify(double inputLevel, AudioThresholds thresholds)
        => Classify(inputLevel, thresholds, MouthPose.Silent);

    public static MouthPose Classify(
        double inputLevel,
        AudioThresholds thresholds,
        MouthPose previous)
    {
        var normalized = Math.Clamp(double.IsFinite(inputLevel) ? inputLevel / 0.20 : 0, 0, 1);
        var candidate = ClassifyNormalized(normalized, thresholds);
        return previous switch
        {
            MouthPose.Small when candidate == MouthPose.Silent
                && normalized >= thresholds.Small - Hysteresis => MouthPose.Small,
            MouthPose.Standard when (int)candidate < (int)MouthPose.Standard
                && normalized >= thresholds.Standard - Hysteresis => MouthPose.Standard,
            MouthPose.Large when (int)candidate < (int)MouthPose.Large
                && normalized >= thresholds.Large - Hysteresis => MouthPose.Large,
            _ => candidate,
        };
    }

    private static MouthPose ClassifyNormalized(double normalized, AudioThresholds thresholds)
    {
        if (normalized < thresholds.Small)
        {
            return MouthPose.Silent;
        }

        if (normalized < thresholds.Standard)
        {
            return MouthPose.Small;
        }

        return normalized < thresholds.Large ? MouthPose.Standard : MouthPose.Large;
    }
}

public static class AvatarAnimationCalculator
{
    private const double BlinkDurationSeconds = 0.14;
    private const double BreathingPeriodSeconds = 4.2;

    public static bool IsBlinking(TimeSpan elapsed, bool enabled, Frequency frequency)
    {
        if (!enabled || elapsed < TimeSpan.Zero)
        {
            return false;
        }

        var interval = frequency switch
        {
            Frequency.Low => 6.5,
            Frequency.Standard => 4.5,
            Frequency.High => 2.8,
            _ => 4.5,
        };
        return elapsed.TotalSeconds % interval >= interval - BlinkDurationSeconds;
    }

    public static double BreathingOffset(
        TimeSpan elapsed,
        bool enabled,
        Strength strength,
        bool reducedMotion)
    {
        if (!enabled || reducedMotion || elapsed < TimeSpan.Zero)
        {
            return 0;
        }

        var amplitude = strength switch
        {
            Strength.Small => 1.5,
            Strength.Standard => 3,
            Strength.Large => 5,
            _ => 3,
        };
        return -amplitude * (0.5 + (0.5 * Math.Sin(
            (elapsed.TotalSeconds / BreathingPeriodSeconds * Math.Tau) - (Math.PI / 2))));
    }
}
