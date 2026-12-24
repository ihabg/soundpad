namespace SoundPad.App.Audio;

// Integrated loudness as defined by ITU-R BS.1770 for 48 kHz stereo: how loud a sound
// feels, unlike its peak. Reads in blocks, so long sounds are never loaded whole.
internal static class LoudnessMeter
{
    public const double SilenceDb = -70;
    public const double TargetDb  = -18;
    private const double MaxChangeDb = 12;
    private const int StepFrames = 4800; // 100 ms; gating blocks are four steps long

    public static (double Loudness, double Peak) Measure(CachedSound sound, IReadOnlyList<(int S, int E)> segments)
    {
        var left = new Weighting();
        var right = new Weighting();
        var steps = new List<double>();
        var block = new float[StepFrames * 2];
        double energy = 0, peak = 0;
        int frames = 0;
        foreach (var (start, end) in segments)
        {
            for (int position = start; position < end;)
            {
                int count = Math.Min(block.Length, end - position);
                sound.CopySamples(position, block, 0, count);
                position += count;
                for (int i = 0; i + 1 < count; i += 2)
                {
                    peak = Math.Max(peak, Math.Max(Math.Abs(block[i]), Math.Abs(block[i + 1])));
                    double l = left.Next(block[i]), r = right.Next(block[i + 1]);
                    energy += l * l + r * r;
                    if (++frames < StepFrames) continue;
                    steps.Add(energy / StepFrames);
                    energy = 0;
                    frames = 0;
                }
            }
        }

        var blocks = new List<double>();
        for (int i = 3; i < steps.Count; i++)
            blocks.Add((steps[i] + steps[i - 1] + steps[i - 2] + steps[i - 3]) / 4);
        if (blocks.Count == 0) // shorter than one gating block: use all of it
        {
            double total = steps.Sum() * StepFrames + energy;
            int all = steps.Count * StepFrames + frames;
            if (all > 0) blocks.Add(total / all);
        }

        var audible = blocks.Where(b => ToDb(b) > SilenceDb).ToList();
        if (audible.Count == 0) return (SilenceDb, peak);
        double gate = ToDb(audible.Average()) - 10;
        return (ToDb(audible.Where(b => ToDb(b) > gate).Average()), peak);
    }

    // Gain that brings a sound to the common loudness without letting its peaks clip.
    public static float GainFor(double loudness, double peak)
    {
        if (loudness <= SilenceDb || peak <= 0) return 1f;
        double gain = Math.Pow(10, Math.Clamp(TargetDb - loudness, -24, MaxChangeDb) / 20);
        return (float)(gain > 1 ? Math.Max(1, Math.Min(gain, 0.98 / peak)) : gain);
    }

    private static double ToDb(double energy) => -0.691 + 10 * Math.Log10(energy + 1e-20);

    // The two BS.1770 filters: a high shelf for the head, then a high pass.
    private sealed class Weighting
    {
        private double _a1, _a2, _b1, _b2;

        public double Next(double x)
        {
            double y = 1.53512485958697 * x + _a1;
            _a1 = -2.69169618940638 * x + 1.69065929318241 * y + _a2;
            _a2 = 1.19839281085285 * x - 0.73248077421585 * y;
            double z = y + _b1;
            _b1 = -2 * y + 1.99004745483398 * z + _b2;
            _b2 = y - 0.99007225036621 * z;
            return z;
        }
    }
}
