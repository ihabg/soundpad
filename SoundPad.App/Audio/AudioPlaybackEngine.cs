using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Collections.Concurrent;

namespace SoundPad.App.Audio;



public sealed record PlaybackHandle(
    ISampleProvider           TopProvider,
    CachedSoundSampleProvider SourceProvider)
{
    public bool IsFinished => SourceProvider.IsFinished;
}





public class AudioPlaybackEngine : IDisposable
{
    // Without a read for this long, an open output is considered dead even if
    // the driver never reported an error.
    private const long StallMilliseconds = 2000;

    // Above 1 only when Even loudness raises a quiet sound.
    private const float MaxSoundGain = 4f;

    private IWavePlayer?                   _outputDevice;
    private readonly MixingSampleProvider  _mixer;      // everything sent to the device
    private readonly MixingSampleProvider  _soundMixer; // sound effects only, not the microphone
    private readonly VolumeSampleProvider  _soundGain;
    private readonly DuckingProvider       _ducking;
    private readonly ReadTracker           _tracker;
    private bool _failed;
    private bool _disposed;

    // Raised when the output device stops by itself, for example after being unplugged.
    public event Action? OutputFailed;

    
    
    
    
    private readonly ConcurrentDictionary<ISampleProvider, byte> _active = new();

    
    
    
    
    
    
    
    
    public AudioPlaybackEngine(int deviceNumber    = AudioDevice.DefaultDeviceNumber,
                                int desiredLatency  = 300,
                                int numberOfBuffers = 3)
        : this(CreateOutput(deviceNumber, desiredLatency, numberOfBuffers))
    {
    }

    internal static IWavePlayer CreateOutput(int deviceNumber, int desiredLatency, int numberOfBuffers)
        => new WaveOutEvent
        {
            DeviceNumber = deviceNumber,
            DesiredLatency = desiredLatency,
            NumberOfBuffers = numberOfBuffers
        };

    internal AudioPlaybackEngine(IWavePlayer outputDevice)
    {
        
        
        _mixer = new MixingSampleProvider(CachedSound.TargetFormat)
        {
            ReadFully = true
        };
        _soundMixer = new MixingSampleProvider(CachedSound.TargetFormat) { ReadFully = true };
        _soundMixer.MixerInputEnded += (sender, e) => _active.TryRemove(e.SampleProvider, out _);
        _soundGain = new VolumeSampleProvider(_soundMixer);
        _ducking = new DuckingProvider(_soundGain);
        _mixer.AddMixerInput(_ducking);
        _tracker = new ReadTracker(_mixer);

        
        Open(outputDevice);
    }

    // Master volume of all sounds on this output. The microphone has its own volume.
    public float SoundVolume
    {
        get => _soundGain.Volume;
        set => _soundGain.Volume = Math.Clamp(value, 0f, 1f);
    }

    // Volume the sounds fade to while someone is talking; 1 means no ducking.
    // Safe to set from any thread.
    public float DuckingGain
    {
        get => _ducking.Target;
        set => _ducking.Target = Math.Clamp(value, 0f, 1f);
    }

    public bool HasFailed => _failed
        || Environment.TickCount64 - _tracker.LastRead > StallMilliseconds;

    // Moves this engine to another device. Playing sounds and the microphone continue there.
    internal void SwitchOutput(Func<IWavePlayer> createOutput)
    {
        _failed = true;
        CloseOutput();
        Open(createOutput());
    }

    private void Open(IWavePlayer output)
    {
        try
        {
            output.PlaybackStopped += Output_PlaybackStopped;
            output.Init(_tracker);
            output.Play();
        }
        catch
        {
            output.PlaybackStopped -= Output_PlaybackStopped;
            output.Dispose();
            throw;
        }
        _outputDevice     = output;
        _tracker.LastRead = Environment.TickCount64;
        _failed           = false;
    }

    private void CloseOutput()
    {
        if (_outputDevice is not { } output) return;
        _outputDevice = null;
        output.PlaybackStopped -= Output_PlaybackStopped;
        try { output.Stop(); } catch { }
        // Closing a device that was unplugged can report a driver error.
        try { output.Dispose(); } catch { }
    }

    private void Output_PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed || !ReferenceEquals(sender, _outputDevice)) return;
        _failed = true;
        OutputFailed?.Invoke();
    }

    private sealed class ReadTracker(ISampleProvider source) : ISampleProvider
    {
        public long LastRead = Environment.TickCount64;
        public WaveFormat WaveFormat => source.WaveFormat;
        public int Read(float[] buffer, int offset, int count)
        {
            Volatile.Write(ref LastRead, Environment.TickCount64);
            return source.Read(buffer, offset, count);
        }
    }

    
    
    public PlaybackHandle Play(CachedSound sound)
    {
        var source = new CachedSoundSampleProvider(sound);
        _active.TryAdd(source, 0);
        _soundMixer.AddMixerInput(source);
        return new PlaybackHandle(source, source);
    }

    
    
    
    public PlaybackHandle Play(CachedSound sound, float volume)
    {
        var source = new CachedSoundSampleProvider(sound);
        ISampleProvider top = source;
        if (Math.Abs(volume - 1f) > 0.001f)
            top = new VolumeSampleProvider(source) { Volume = Math.Clamp(volume, 0f, MaxSoundGain) };
        _active.TryAdd(top, 0);
        _soundMixer.AddMixerInput(top);
        return new PlaybackHandle(top, source);
    }

    
    
    
    
    public PlaybackHandle Play(CachedSound sound, float volume,
        int startSample, int endSample, int fadeInSamples, int fadeOutSamples)
    {
        var source = new CachedSoundSampleProvider(
            sound, startSample, endSample, fadeInSamples, fadeOutSamples);
        ISampleProvider top = source;
        if (Math.Abs(volume - 1f) > 0.001f)
            top = new VolumeSampleProvider(source) { Volume = Math.Clamp(volume, 0f, MaxSoundGain) };
        _active.TryAdd(top, 0);
        _soundMixer.AddMixerInput(top);
        return new PlaybackHandle(top, source);
    }

    
    
    
    public PlaybackHandle Play(CachedSound sound, float volume,
        IReadOnlyList<(int S, int E)> segments, int fadeInSamples, int fadeOutSamples, int skipSamples = 0,
        bool loop = false)
    {
        var source = new CachedSoundSampleProvider(sound, segments, fadeInSamples, fadeOutSamples);
        source.SkipSegmentSamples(skipSamples);
        source.Loop = loop;
        ISampleProvider top = source;
        if (Math.Abs(volume - 1f) > 0.001f)
            top = new VolumeSampleProvider(source) { Volume = Math.Clamp(volume, 0f, MaxSoundGain) };
        _active.TryAdd(top, 0);
        _soundMixer.AddMixerInput(top);
        return new PlaybackHandle(top, source);
    }

    
    
    public void StopAll()
    {
        foreach (var provider in _active.Keys)
            _soundMixer.RemoveMixerInput(provider);

        _active.Clear();
    }

    
    
    
    public void StopOne(ISampleProvider topProvider)
    {
        if (_active.TryRemove(topProvider, out _))
            _soundMixer.RemoveMixerInput(topProvider);
    }

    
    
    
    public void AddMixerInput(ISampleProvider provider)
    {
        _mixer.AddMixerInput(provider);
    }

    
    
    public void RemoveMixerInput(ISampleProvider provider)
    {
        _mixer.RemoveMixerInput(provider);
    }

    public void Dispose()
    {
        _disposed = true;
        StopAll();
        CloseOutput();
    }
}
