using NAudio.Wave;

namespace VTool.TechnicalSpike.Tests;

public sealed class SamplePeakCalculatorTests
{
    [Fact]
    public void Calculate_ReturnsAbsolutePeakForFloatSamples()
    {
        var bytes = new[] { -0.25f, 0.8f, 0.1f }
            .SelectMany(BitConverter.GetBytes)
            .ToArray();

        var peak = SamplePeakCalculator.Calculate(bytes, WaveFormat.CreateIeeeFloatWaveFormat(48_000, 1));

        Assert.Equal(0.8, peak, precision: 5);
    }

    [Fact]
    public void Calculate_ReturnsAbsolutePeakForPcm16Samples()
    {
        var bytes = new short[] { -8_192, 24_576, 1_024 }
            .SelectMany(BitConverter.GetBytes)
            .ToArray();

        var peak = SamplePeakCalculator.Calculate(bytes, new WaveFormat(48_000, 16, 1));

        Assert.Equal(0.75, peak, precision: 5);
    }

    [Fact]
    public void Calculate_ClampsInvalidFloatSamples()
    {
        var bytes = new[] { 2.5f }.SelectMany(BitConverter.GetBytes).ToArray();

        var peak = SamplePeakCalculator.Calculate(bytes, WaveFormat.CreateIeeeFloatWaveFormat(48_000, 1));

        Assert.Equal(1, peak);
    }
}
