namespace VTool.Core.Models;

public static class AudioThresholdCalibration
{
    public static bool TryCalculate(
        IReadOnlyCollection<double> ambientSamples,
        IReadOnlyCollection<double> voiceSamples,
        out AudioThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(ambientSamples);
        ArgumentNullException.ThrowIfNull(voiceSamples);
        var noise = Percentile(ambientSamples, 0.90);
        var voiceLevel = Percentile(voiceSamples, 0.80);
        if (voiceLevel < Math.Max(0.08, noise + 0.05))
        {
            thresholds = new AudioThresholds();
            return false;
        }

        var small = Math.Clamp(Math.Max(noise + 0.04, voiceLevel * 0.20), 0.02, 0.75);
        var standard = Math.Clamp(Math.Max(small + 0.08, voiceLevel * 0.55), small + 0.01, 0.90);
        var large = Math.Clamp(Math.Max(standard + 0.08, voiceLevel * 0.85), standard + 0.01, 1);
        thresholds = new AudioThresholds
        {
            Small = small,
            Standard = standard,
            Large = large,
        };
        return true;
    }

    private static double Percentile(IReadOnlyCollection<double> values, double percentile)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values
            .Select(value => Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1))
            .Order()
            .ToArray();
        var index = (int)Math.Round((sorted.Length - 1) * Math.Clamp(percentile, 0, 1));
        return sorted[index];
    }
}
