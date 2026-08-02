using NAudio.Wave;

namespace VTool.TechnicalSpike;

internal static class SamplePeakCalculator
{
    public static double Calculate(ReadOnlySpan<byte> buffer, WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            var peak = 0f;
            for (var index = 0; index <= buffer.Length - sizeof(float); index += sizeof(float))
            {
                peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(buffer[index..(index + sizeof(float))])));
            }
            return Math.Clamp(peak, 0, 1);
        }

        if (format.BitsPerSample == 16)
        {
            var peak = 0d;
            for (var index = 0; index <= buffer.Length - sizeof(short); index += sizeof(short))
            {
                var sample = BitConverter.ToInt16(buffer[index..(index + sizeof(short))]);
                peak = Math.Max(peak, Math.Abs(sample / 32768d));
            }
            return Math.Clamp(peak, 0, 1);
        }

        return 0;
    }
}
