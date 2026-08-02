using NAudio.Wave;

namespace VTool.Infrastructure.Audio;

public static class SamplePeakCalculator
{
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    public static double Calculate(ReadOnlySpan<byte> buffer, WaveFormat waveFormat)
    {
        ArgumentNullException.ThrowIfNull(waveFormat);
        if (buffer.IsEmpty)
        {
            return 0;
        }

        return waveFormat.BitsPerSample switch
        {
            16 => CalculatePcm16(buffer),
            24 => CalculatePcm24(buffer),
            32 when IsFloat(waveFormat) => CalculateFloat32(buffer),
            32 => CalculatePcm32(buffer),
            _ => 0,
        };
    }

    private static bool IsFloat(WaveFormat waveFormat) =>
        waveFormat.Encoding == WaveFormatEncoding.IeeeFloat
        || (waveFormat is WaveFormatExtensible extensible
            && extensible.SubFormat == IeeeFloatSubFormat);

    private static double CalculateFloat32(ReadOnlySpan<byte> buffer)
    {
        var peak = 0d;
        for (var index = 0; index + 3 < buffer.Length; index += 4)
        {
            var sample = Math.Abs(BitConverter.ToSingle(buffer[index..(index + 4)]));
            if (float.IsFinite(sample))
            {
                peak = Math.Max(peak, sample);
            }
        }

        return Math.Clamp(peak, 0, 1);
    }

    private static double CalculatePcm16(ReadOnlySpan<byte> buffer)
    {
        var peak = 0d;
        for (var index = 0; index + 1 < buffer.Length; index += 2)
        {
            var sample = Math.Abs(BitConverter.ToInt16(buffer[index..(index + 2)]) / 32768d);
            peak = Math.Max(peak, sample);
        }

        return Math.Clamp(peak, 0, 1);
    }

    private static double CalculatePcm24(ReadOnlySpan<byte> buffer)
    {
        var peak = 0d;
        for (var index = 0; index + 2 < buffer.Length; index += 3)
        {
            var value = buffer[index] | (buffer[index + 1] << 8) | (buffer[index + 2] << 16);
            if ((value & 0x800000) != 0)
            {
                value |= unchecked((int)0xFF000000);
            }

            peak = Math.Max(peak, Math.Abs(value / 8388608d));
        }

        return Math.Clamp(peak, 0, 1);
    }

    private static double CalculatePcm32(ReadOnlySpan<byte> buffer)
    {
        var peak = 0d;
        for (var index = 0; index + 3 < buffer.Length; index += 4)
        {
            var sample = Math.Abs(BitConverter.ToInt32(buffer[index..(index + 4)]) / 2147483648d);
            peak = Math.Max(peak, sample);
        }

        return Math.Clamp(peak, 0, 1);
    }
}
