using System.Runtime.InteropServices;
using NAudio.Wave;

namespace SoundPad.App.Audio;

// Fades its source to Target: quickly when someone starts talking, slowly afterwards.
internal sealed class DuckingProvider(ISampleProvider source) : ISampleProvider
{
    private const float DownPerFrame = 1f / (0.05f * 48000); // full range in 50 ms
    private const float UpPerFrame   = 1f / (0.50f * 48000); // full range in 500 ms
    private float _gain = 1f;
    private volatile float _target = 1f;

    public float Target { get => _target; set => _target = value; }
    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int read = source.Read(buffer, offset, count);
        float target = _target;
        if (_gain == 1f && target == 1f) return read;
        for (int i = 0; i + 1 < read; i += 2)
        {
            if (_gain > target)      _gain = Math.Max(target, _gain - DownPerFrame);
            else if (_gain < target) _gain = Math.Min(target, _gain + UpPerFrame);
            buffer[offset + i]     *= _gain;
            buffer[offset + i + 1] *= _gain;
        }
        return read;
    }
}

// Decides from the microphone level whether someone is talking. It uses the audio that
// microphone passthrough already captures, so it never opens the microphone itself.
internal sealed class VoiceDucker(Action<float> setGain)
{
    private const int HoldMilliseconds = 400; // bridges the short gaps between words
    private long _lastVoice = long.MinValue / 2;

    public float DuckedGain { get; set; } = 0.16f;
    public double ThresholdDb { get; set; } = -40;

    public void Process(byte[] pcm16, int bytes) => Process(pcm16, bytes, Environment.TickCount64);

    internal void Process(byte[] pcm16, int bytes, long now)
    {
        var samples = MemoryMarshal.Cast<byte, short>(pcm16.AsSpan(0, bytes & ~1));
        if (samples.IsEmpty) return;
        double sum = 0;
        foreach (short sample in samples) sum += (double)sample * sample;
        double level = 10 * Math.Log10(sum / samples.Length / (32768.0 * 32768.0) + 1e-12);
        if (level > ThresholdDb) _lastVoice = now;
        setGain(now - _lastVoice <= HoldMilliseconds ? DuckedGain : 1f);
    }
}
