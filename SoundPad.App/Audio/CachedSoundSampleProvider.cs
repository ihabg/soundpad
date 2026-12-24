using NAudio.Wave;

namespace SoundPad.App.Audio;











public class CachedSoundSampleProvider : ISampleProvider
{
    private readonly CachedSound _sound;

    
    private readonly int _startSample;
    private readonly int _endSample;
    private readonly int _fadeInSamples;
    private readonly int _fadeOutSamples;

    
    private readonly IReadOnlyList<(int S, int E)>? _segments;
    private int _segIdx;        
    private int _segPos;        
    private int _totalPlayed;   
    private int _totalLength;   

    
    private int _position; 

    private int _seekTo = -1;
    private volatile bool _paused;

    // A paused sound stays in the mixer and plays silence.
    internal bool Paused { get => _paused; set => _paused = value; }

    // Length and position of what is played, in samples, without the parts that were cut.
    internal int Length => _segments is not null ? _totalLength : _endSample - _startSample;
    internal int Position
    {
        get
        {
            int pending = Volatile.Read(ref _seekTo);
            return pending >= 0 ? pending : _segments is not null ? _totalPlayed : _position - _startSample;
        }
    }

    // About -46 dB: quieter than this at the end of a sound is treated as silence.
    private const float AudibleLevel = 0.005f;
    private int _audibleLength = -1;

    // Length without the silence at the end. Searched from the end once, when first needed.
    internal int AudibleLength => _audibleLength >= 0 ? _audibleLength : _audibleLength = FindAudibleLength();

    private int FindAudibleLength()
    {
        IReadOnlyList<(int S, int E)> segments = _segments ?? [(_startSample, _endSample)];
        var block = new float[9600];
        int remaining = Length;
        for (int i = segments.Count - 1; i >= 0; i--)
        {
            for (int end = segments[i].E; end > segments[i].S;)
            {
                int count = Math.Min(block.Length, end - segments[i].S);
                _sound.CopySamples(end - count, block, 0, count);
                for (int sample = count - 1; sample >= 0; sample--)
                    if (Math.Abs(block[sample]) > AudibleLevel) return remaining - (count - 1 - sample);
                remaining -= count;
                end -= count;
            }
        }
        return 0;
    }

    // Whether there is still something to hear from the current position on.
    internal bool IsAudible => !IsFinished && !Paused && AudibleLength > 0 && (Loop || Position < AudibleLength);

    // Applied by the audio thread at its next read, so it never changes a block halfway.
    internal void Seek(int sample)
        => Volatile.Write(ref _seekTo, Math.Clamp(sample, 0, Math.Max(0, Length - 2)) & ~1);

    private void ApplySeek()
    {
        int target = Interlocked.Exchange(ref _seekTo, -1);
        if (target < 0) return;
        if (_segments is null) { _position = _startSample + target; return; }
        _segIdx      = 0;
        _segPos      = _segments.Count > 0 ? _segments[0].S : 0;
        _totalPlayed = 0;
        SkipSegmentSamples(target);
    }

    // Repeats the segments, including their fades, until the provider is removed.
    internal bool Loop { get; set; }

    public WaveFormat WaveFormat => _sound.WaveFormat;

    public bool IsFinished => _segments is not null
        ? _segIdx >= _segments.Count && (!Loop || _totalLength <= 0)
        : _position >= _endSample;

    
    
    
    
    
    
    
    public CachedSoundSampleProvider(CachedSound sound,
        int startSample    = 0,
        int endSample      = -1,
        int fadeInSamples  = 0,
        int fadeOutSamples = 0)
    {
        _sound       = sound;
        _startSample = Math.Clamp(startSample, 0, sound.TotalSamples);
        _endSample   = endSample < 0
            ? sound.TotalSamples
            : Math.Clamp(endSample, _startSample, sound.TotalSamples);

        int trimLen      = _endSample - _startSample;
        _fadeInSamples   = Math.Clamp(fadeInSamples,  0, trimLen);
        _fadeOutSamples  = Math.Clamp(fadeOutSamples, 0, trimLen);
        _position        = _startSample;
    }

    
    
    
    
    
    
    public CachedSoundSampleProvider(CachedSound sound,
        IReadOnlyList<(int S, int E)> segments,
        int fadeInSamples  = 0,
        int fadeOutSamples = 0)
    {
        _sound    = sound;
        _segments = segments;
        _segIdx   = 0;
        _segPos   = segments.Count > 0 ? segments[0].S : 0;

        _totalLength = segments.Sum(seg => seg.E - seg.S);
        _fadeInSamples  = Math.Clamp(fadeInSamples,  0, _totalLength);
        _fadeOutSamples = Math.Clamp(fadeOutSamples, 0, _totalLength);

        
        _startSample = 0;
        _endSample   = 0;
    }

    

    
    
    internal void SkipSegmentSamples(int samples)
    {
        if (_segments is null) return;
        while (samples > 0 && _segIdx < _segments.Count)
        {
            int step = Math.Min(samples, _segments[_segIdx].E - _segPos);
            _segPos      += step;
            _totalPlayed += step;
            samples      -= step;
            if (_segPos >= _segments[_segIdx].E && ++_segIdx < _segments.Count)
                _segPos = _segments[_segIdx].S;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_paused)
        {
            Array.Clear(buffer, offset, count);
            return count;
        }
        ApplySeek();
        return _segments is not null
            ? ReadMultiSegment(buffer, offset, count)
            : ReadSingleSegment(buffer, offset, count);
    }

    private int ReadSingleSegment(float[] buffer, int offset, int count)
    {
        int available = _endSample - _position;
        int toRead    = Math.Min(available, count);

        if (toRead <= 0)
            return 0;

        _sound.CopySamples(_position, buffer, offset, toRead);

        if (_fadeInSamples > 0 || _fadeOutSamples > 0)
        {
            int trimLen = _endSample - _startSample;

            for (int i = 0; i < toRead; i++)
            {
                int fromStart = (_position - _startSample) + i;
                float gain = 1f;

                if (_fadeInSamples > 0 && fromStart < _fadeInSamples)
                    gain *= (float)fromStart / _fadeInSamples;

                if (_fadeOutSamples > 0)
                {
                    int fromEnd = trimLen - fromStart;
                    if (fromEnd < _fadeOutSamples)
                        gain *= Math.Max(0f, (float)fromEnd / _fadeOutSamples);
                }

                buffer[offset + i] *= gain;
            }
        }

        _position += toRead;
        return toRead;
    }

    private int ReadMultiSegment(float[] buffer, int offset, int count)
    {
        int written = 0;

        while (written < count)
        {
            if (_segIdx >= _segments!.Count)
            {
                if (!Loop || _totalLength <= 0) break;
                _segIdx      = 0;
                _segPos      = _segments[0].S;
                _totalPlayed = 0;
            }
            var (segS, segE) = _segments[_segIdx];
            int segAvailable = segE - _segPos;

            if (segAvailable <= 0)
            {
                
                _segIdx++;
                if (_segIdx < _segments.Count)
                    _segPos = _segments[_segIdx].S;
                continue;
            }

            int toRead = Math.Min(segAvailable, count - written);
            _sound.CopySamples(_segPos, buffer, offset + written, toRead);

            
            if (_fadeInSamples > 0 || _fadeOutSamples > 0)
            {
                for (int i = 0; i < toRead; i++)
                {
                    int outPos = _totalPlayed + i;
                    float gain = 1f;

                    if (_fadeInSamples > 0 && outPos < _fadeInSamples)
                        gain *= (float)outPos / _fadeInSamples;

                    if (_fadeOutSamples > 0)
                    {
                        int fromEnd = _totalLength - outPos;
                        if (fromEnd < _fadeOutSamples)
                            gain *= Math.Max(0f, (float)fromEnd / _fadeOutSamples);
                    }

                    buffer[offset + written + i] *= gain;
                }
            }

            _segPos      += toRead;
            _totalPlayed += toRead;
            written      += toRead;

            
            if (_segPos >= segE)
            {
                _segIdx++;
                if (_segIdx < _segments.Count)
                    _segPos = _segments[_segIdx].S;
            }
        }

        return written;
    }
}
