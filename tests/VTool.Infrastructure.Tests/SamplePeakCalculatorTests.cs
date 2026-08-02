using NAudio.Wave;
using VTool.Infrastructure.Audio;

namespace VTool.Infrastructure.Tests;

public sealed class SamplePeakCalculatorTests
{
    [Fact]
    public void Calculate_ReadsFloat32Peak()
    {
        var samples = new[] { 0.1f, -0.75f, 0.25f };
        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);

        var peak = SamplePeakCalculator.Calculate(bytes, format);

        Assert.Equal(0.75, peak, precision: 6);
    }

    [Fact]
    public void Calculate_ReadsPcm16Peak()
    {
        short[] samples = [1000, -16384, 4000];
        var bytes = new byte[samples.Length * sizeof(short)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        var format = new WaveFormat(48000, 16, 1);

        var peak = SamplePeakCalculator.Calculate(bytes, format);

        Assert.Equal(0.5, peak, precision: 6);
    }
}
