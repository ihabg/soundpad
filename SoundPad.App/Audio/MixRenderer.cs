using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SoundPad.App.Models;
using SoundPad.App.Services;

namespace SoundPad.App.Audio;

// Gain is below 1 when the whole mix had to be turned down to avoid clipping.
public sealed record MixResult(float[] Samples, float Gain);

// Keeps processed sources between renders, so only changed clips are processed again.
// Long sounds are kept on disk by CachedSound.
public sealed class MixRenderCache
{
    private const long MaxResidentBytes = 32L * 1024 * 1024;
    private readonly Dictionary<string, CachedSound> _sounds = new();

    internal CachedSound? Find(string key)
    {
        lock (_sounds) return _sounds.GetValueOrDefault(key);
    }

    internal void Add(string key, CachedSound sound)
    {
        lock (_sounds)
            if (_sounds.Values.Sum(s => s.ResidentBytes) + sound.ResidentBytes <= MaxResidentBytes)
                _sounds[key] = sound;
    }

    internal void KeepOnly(IReadOnlySet<string> keys)
    {
        lock (_sounds)
            foreach (var key in _sounds.Keys.Where(k => !keys.Contains(k)).ToList()) _sounds.Remove(key);
    }

    public void Clear()
    {
        lock (_sounds) _sounds.Clear();
    }
}

public static class MixRenderer
{
    public const int MaxMixSeconds = 600;
    private const int MaxMixSamples = 48000 * 2 * MaxMixSeconds;

    private sealed record Job(MixClip Clip, bool Audible, float TrackGain, SoundItem Item, CachedSound Sound,
        List<(int S, int E)> Segments, Dictionary<string, double> Effects);

    public static float[] Render(
        IReadOnlyList<MixTrack>                tracks,
        IReadOnlyDictionary<Guid, SoundItem>   soundItems,
        IReadOnlyDictionary<Guid, CachedSound> cachedSounds)
        => RenderMix(tracks, soundItems, cachedSounds).Samples;

    public static MixResult RenderMix(
        IReadOnlyList<MixTrack>                tracks,
        IReadOnlyDictionary<Guid, SoundItem>   soundItems,
        IReadOnlyDictionary<Guid, CachedSound> cachedSounds,
        MixRenderCache?                        cache = null,
        CancellationToken                      cancellation = default)
    {
        var jobs = new List<(string Key, Job Job)>();
        foreach (var track in tracks)
            foreach (var clip in track.Clips)
            {
                if (!soundItems.TryGetValue(clip.SoundItemId, out var item))    continue;
                if (!cachedSounds.TryGetValue(clip.SoundItemId, out var sound)) continue;
                var segments = EffectProcessor.GetSegments(sound, item);
                var effects  = AudioEffectCatalog.Resolve(item, clip.Effects);
                jobs.Add((SourceKey(clip.SoundItemId, segments, effects),
                    new Job(clip, MixTrack.IsAudible(track, tracks), track.Volume * track.Volume, item, sound, segments, effects)));
            }

        var mix       = Array.Empty<float>();
        int mixLength = 0;
        var block     = new float[16384];

        // Pieces cut from the same sound share one processed source.
        foreach (var group in jobs.Where(j => j.Job.Audible).GroupBy(j => j.Key, j => j.Job))
        {
            cancellation.ThrowIfCancellationRequested();
            var first    = group.First();
            var source   = first.Sound;
            var segments = first.Segments;
            if (AudioEffectCatalog.HasEffects(first.Effects))
            {
                source   = cache?.Find(group.Key) ?? Process(first, group.Key, cache, cancellation);
                segments = [(0, source.TotalSamples)];
            }
            int sourceLength = segments.Sum(s => s.E - s.S);

            foreach (var job in group)
            {
                var clip = job.Clip;
                int offset = CachedSound.ToSamples(clip.StartOffsetSeconds);
                if (offset >= MaxMixSamples) continue;
                double trimStart = clip.LocalTrimStartSeconds ?? 0;
                int start = Math.Min(CachedSound.ToSamples(trimStart), sourceLength);
                int length = sourceLength - start;
                // Measured on the timeline, so clips that touch leave no gap between them.
                if (clip.LocalTrimEndSeconds is { } trimEnd)
                    length = Math.Clamp(CachedSound.ToSamples(clip.StartOffsetSeconds + trimEnd - trimStart) - offset, 0, length);
                if (length <= 0) continue;

                int end = (int)Math.Min((long)offset + length, MaxMixSamples);
                if (end > mix.Length) Array.Resize(ref mix, end);
                mixLength = Math.Max(mixLength, end);

                float gain  = job.Item.Volume * job.Item.Volume * clip.Volume * job.TrackGain;
                int fadeIn  = Math.Min(CachedSound.ToSamples(clip.FadeInSeconds),  length / 2);
                int fadeOut = Math.Min(CachedSound.ToSamples(clip.FadeOutSeconds), length / 2);

                for (int done = 0; done < end - offset;)
                {
                    int count = Math.Min(block.Length, end - offset - done);
                    CopySource(source, segments, start + done, block, count);
                    for (int i = 0; i < count; i++)
                    {
                        int   position = done + i;
                        float g        = gain;
                        if (position < fadeIn)            g *= (float)position / fadeIn;
                        if (position >= length - fadeOut) g *= (float)(length - 1 - position) / fadeOut;
                        mix[offset + position] += block[i] * g;
                    }
                    done += count;
                }
            }
        }
        cache?.KeepOnly(jobs.Select(j => j.Key).ToHashSet());
        if (mixLength == 0) return new MixResult(Array.Empty<float>(), 1);

        float peak = 0f;
        foreach (float s in mix) peak = Math.Max(peak, MathF.Abs(s));
        if (peak <= 1.0f) return new MixResult(mix, 1);
        float scale = 1.0f / peak;
        for (int i = 0; i < mix.Length; i++) mix[i] *= scale;
        return new MixResult(mix, scale);
    }

    private static CachedSound Process(Job job, string key, MixRenderCache? cache, CancellationToken cancellation)
    {
        try
        {
            var processed = new CachedSound(EffectProcessor.Render(job.Sound, job.Segments, job.Effects));
            cancellation.ThrowIfCancellationRequested();
            cache?.Add(key, processed);
            return processed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLogger.Error("MixRenderer", $"Clip render failed for '{job.Item.DisplayName}'", ex);
            throw new InvalidOperationException(
                $"the effects on '{job.Item.DisplayName}' could not be processed. Reset its effects or remove the clip.", ex);
        }
    }

    private static string SourceKey(Guid id, List<(int S, int E)> segments, Dictionary<string, double> effects)
        => id + "|" + string.Join(";", segments.Select(s => $"{s.S}-{s.E}")) + "|"
            + string.Join(";", effects.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + "=" + p.Value.ToString("R", CultureInfo.InvariantCulture)));

    // Copies from the joined segments, as if the removed parts did not exist.
    private static void CopySource(CachedSound sound, List<(int S, int E)> segments, int from, float[] block, int count)
    {
        int written = 0;
        foreach (var (s, e) in segments)
        {
            int length = e - s;
            if (from >= length) { from -= length; continue; }
            int copy = Math.Min(length - from, count - written);
            sound.CopySamples(s + from, block, written, copy);
            written += copy;
            from = 0;
            if (written == count) return;
        }
    }
}
