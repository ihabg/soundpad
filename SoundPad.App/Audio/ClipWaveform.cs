namespace SoundPad.App.Audio;

// Turns the peaks of an original file into the bars of a clip as it will be heard:
// with the sound's saved cuts and the clip's speed, reverse and normalize applied.
internal static class ClipWaveform
{
    internal static float[] Bars(float[] peaks, double sourceSeconds,
        IReadOnlyList<(double Start, double End)> segments, IReadOnlyDictionary<string, double> effects,
        double from, double to, int count)
    {
        var bars = new float[Math.Max(0, count)];
        double kept = segments.Sum(s => s.End - s.Start);
        if (bars.Length == 0 || peaks.Length == 0 || sourceSeconds <= 0 || kept <= 0 || to <= from) return bars;

        double speed   = AudioEffectCatalog.Speed(effects);
        bool   reverse = effects.GetValueOrDefault("reverse") >= .5;
        float  gain    = 1;
        if (effects.GetValueOrDefault("normalize") >= .5)
        {
            float peak = MaxPeak(peaks, sourceSeconds, segments, 0, kept);
            if (peak > 1e-6f) gain = 1 / peak;
        }

        double step = (to - from) / bars.Length;
        for (int i = 0; i < bars.Length; i++)
        {
            double a = (from + i * step) * speed;
            double b = Math.Min(a + step * speed, kept);
            if (a >= kept) break; // An echo or reverb tail has no source audio to draw.
            if (reverse) (a, b) = (kept - b, kept - a);
            bars[i] = Math.Min(1, MaxPeak(peaks, sourceSeconds, segments, a, b) * gain);
        }
        return bars;
    }

    private static float MaxPeak(float[] peaks, double sourceSeconds,
        IReadOnlyList<(double Start, double End)> segments, double from, double to)
    {
        float  max    = 0;
        double cursor = 0;
        foreach (var (start, end) in segments)
        {
            double a = Math.Max(from, cursor), b = Math.Min(to, cursor + end - start);
            if (b > a)
            {
                int first = Math.Clamp((int)((start + a - cursor) / sourceSeconds * peaks.Length), 0, peaks.Length - 1);
                int last  = Math.Clamp((int)Math.Ceiling((start + b - cursor) / sourceSeconds * peaks.Length - 1e-9) - 1, first, peaks.Length - 1);
                for (int i = first; i <= last; i++) max = Math.Max(max, peaks[i]);
            }
            cursor += end - start;
            if (cursor >= to) break;
        }
        return max;
    }
}
