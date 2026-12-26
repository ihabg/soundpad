using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SoundPad.App.Audio;
using SoundPad.App.Controls;
using SoundPad.App.Dialogs;
using SoundPad.App.Models;

internal static class EditorFixChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<bool, string> check)
    {
        Rendering(check);
        Waveforms(check);
        Workspace(check);
        EditWindow(check);
    }

    private static CachedSound Sound(double seconds, Func<double, float> left, Func<double, float> right)
    {
        var samples = new float[CachedSound.ToSamples(seconds)];
        for (int i = 0; i < samples.Length; i++) samples[i] = (i % 2 == 0 ? left : right)(i / 2 / 48000d);
        return new CachedSound(samples);
    }

    private static MixResult Mix(CachedSound sound, SoundItem item, MixRenderCache? cache, params MixClip[] clips)
    {
        foreach (var clip in clips) clip.SoundItemId = item.Id;
        return MixRenderer.RenderMix([new MixTrack { Clips = [.. clips] }],
            new Dictionary<Guid, SoundItem> { [item.Id] = item }, new Dictionary<Guid, CachedSound> { [item.Id] = sound }, cache);
    }

    private static void Rendering(Action<bool, string> check)
    {
        var leftOnly = Sound(5, _ => .5f, _ => 0);
        var random = new Random(7);
        bool aligned = true, seamless = true, kept = true;
        for (int i = 0; i < 200; i++)
        {
            double cut = .5 + random.NextDouble() * 3, offset = random.NextDouble() * 2, end = cut + .1 + random.NextDouble();
            var mix = Mix(leftOnly, new SoundItem(), null,
                new MixClip { StartOffsetSeconds = offset, LocalTrimEndSeconds = cut },
                new MixClip { StartOffsetSeconds = offset + cut, LocalTrimStartSeconds = cut }).Samples;
            for (int s = 0; s < mix.Length; s += 2)
            {
                aligned &= mix[s + 1] == 0;
                seamless &= s < CachedSound.ToSamples(offset) || mix[s] == .5f;
            }
            var saved = Mix(leftOnly, new SoundItem { Segments = [new AudioSegment(0, cut), new AudioSegment(end, 5)] }, null, new MixClip()).Samples;
            kept &= saved.Length % 2 == 0 && saved.Where((_, s) => s % 2 == 1).All(v => v == 0);
            var trimmed = EffectProcessor.GetSegments(leftOnly, new SoundItem { TrimStartSeconds = cut, TrimEndSeconds = end }).Single();
            kept &= trimmed.S % 2 == 0 && trimmed.E % 2 == 0;
        }
        check(aligned, "Cut and moved clips never swap the left and right channels");
        check(seamless, "Two halves of a cut clip join without a silent gap");
        check(kept, "Saved trims and cuts keep left and right in place");

        var tone = Sound(2, t => (float)Math.Sin(t * 2000) * .3f, t => (float)Math.Sin(t * 900) * .3f);
        var item = new SoundItem { Effects = new() { ["pitch"] = 4 } };
        var cache = new MixRenderCache();
        var whole = Mix(tone, item, cache, new MixClip()).Samples;
        object Entry() => ((Dictionary<string, CachedSound>)typeof(MixRenderCache).GetField("_sounds", Private)!.GetValue(cache)!).Values.Single();
        var processed = Entry();
        var pieces = Mix(tone, item, cache, Enumerable.Range(0, 8).Select(i => new MixClip
            { StartOffsetSeconds = i * .25, LocalTrimStartSeconds = i * .25, LocalTrimEndSeconds = (i + 1) * .25 }).ToArray()).Samples;
        check(whole.SequenceEqual(pieces) && ReferenceEquals(processed, Entry()),
            "Pieces of a cut sound share one processed source and sound the same as the whole");
        Mix(tone, new SoundItem(), cache, new MixClip());
        check(((Dictionary<string, CachedSound>)typeof(MixRenderCache).GetField("_sounds", Private)!.GetValue(cache)!).Count == 0,
            "Processed audio that is no longer used is released");

        var mono = new float[96000];
        for (int i = 0; i < mono.Length; i++) mono[i] = (float)Math.Sin(i / 2 * .05) * .3f;
        var almost = (float[])mono.Clone(); almost[1] += 1e-6f;
        var a = CreativeEffects.PitchShift(mono, CachedSound.TargetFormat, 5);
        var b = CreativeEffects.PitchShift(almost, CachedSound.TargetFormat, 5);
        check(a.Zip(b).All(p => Math.Abs(p.First - p.Second) < .001), "The faster pitch shift for mono content sounds the same");

        var loud = Mix(leftOnly, new SoundItem(), null, new MixClip { Volume = 2 }, new MixClip { Volume = 2 });
        check(Math.Abs(loud.Gain - .5) < .001 && Math.Abs(loud.Samples.Max() - 1) < .001 && Mix(leftOnly, new SoundItem(), null, new MixClip()).Gain == 1,
            "A mix that is too loud reports how far it was turned down");

        var broken = Sound(12, _ => .1f, _ => .1f);
        ((FileStream)typeof(CachedSound).GetField("_disk", Private)!.GetValue(broken)!).Dispose();
        string message = "";
        try { Mix(broken, new SoundItem { DisplayName = "Airhorn", ReverseAudio = true }, null, new MixClip()); }
        catch (InvalidOperationException ex) { message = ex.Message; }
        check(message.Contains("Airhorn"), "A clip that cannot be processed stops the mix and is named, instead of going missing");
    }

    private static void Waveforms(Action<bool, string> check)
    {
        // Quiet first half, loud second half.
        var peaks = Enumerable.Range(0, 1000).Select(i => i < 500 ? .1f : .5f).ToArray();
        float[] Bars(Dictionary<string, double> effects, double to, params (double, double)[] segments)
            => ClipWaveform.Bars(peaks, 10, segments, effects, 0, to, 10);
        check(Bars([], 10, (0, 10)).SequenceEqual([.1f, .1f, .1f, .1f, .1f, .5f, .5f, .5f, .5f, .5f]), "Clip waveform matches the original sound");
        check(Bars(new() { ["reverse"] = 1 }, 10, (0, 10)).SequenceEqual([.5f, .5f, .5f, .5f, .5f, .1f, .1f, .1f, .1f, .1f]), "A reversed clip shows a reversed waveform");
        check(Bars([], 4, (3, 5), (8, 10)).SequenceEqual([.1f, .1f, .1f, .1f, .1f, .5f, .5f, .5f, .5f, .5f]), "The waveform leaves out parts already cut from the sound");
        check(Bars(new() { ["speed"] = 2 }, 5, (0, 10)).SequenceEqual([.1f, .1f, .1f, .1f, .1f, .5f, .5f, .5f, .5f, .5f]), "The waveform follows the clip's speed");
        check(Bars(new() { ["echo"] = 50, ["normalize"] = 1 }, 20, (0, 10)).SequenceEqual([.2f, .2f, .2f, 1, 1, 0, 0, 0, 0, 0])
            || Bars(new() { ["echo"] = 50, ["normalize"] = 1 }, 20, (0, 10)).SequenceEqual([.2f, .2f, 1, 1, 1, 0, 0, 0, 0, 0]),
            "The waveform shows normalized loudness and an empty effect tail");
    }

    private static void Workspace(Action<bool, string> check)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var output = new OverlapPlaybackChecks.SilentOutput();
        using var engine = new AudioPlaybackEngine(output);
        var ramp = Sound(10, t => (float)(t / 10 * .8), t => (float)(t / 10 * .8));
        var item = new SoundItem { DisplayName = "Ramp", FilePath = Path.Combine(directory, "ramp.wav") };
        var editor = new SoundEditorWorkspace(new Dictionary<Guid, CachedSound> { [item.Id] = ramp }, [item], () => engine, Path.Combine(directory, "draft.json"));
        object? Get(string field) => typeof(SoundEditorWorkspace).GetField(field, Private)!.GetValue(editor);
        void Set(string field, object value) => typeof(SoundEditorWorkspace).GetField(field, Private)!.SetValue(editor, value);
        object? Call(string name, params object[] args) => typeof(SoundEditorWorkspace).GetMethod(name, Private)!.Invoke(editor, args);
        double Head() => (double)Get("_playheadSeconds")!;
        bool Playing() => Get("_previewHandle") is not null;
        double Heard() => output.Read(2)[0] / .8 * 10;
        bool Near(double a, double b) => Math.Abs(a - b) < .15;
        void Pump()
        {
            var limit = DateTime.Now.AddSeconds(20);
            while (!Playing() && DateTime.Now < limit)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(5);
            }
        }
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            editor.AddSource(item);
            var tracks = (List<MixTrack>)Get("_tracks")!;
            double pps() => (double)Get("_pixelsPerSecond")!;
            Set("_playheadSeconds", 2d);
            Call("StartPreview"); Pump();
            check(Playing() && Near(Heard(), 2), "Mix preview starts at the playhead");
            var rendered = Get("_previewMix");
            Call("BeginScrub", 7 * pps());
            check(!Playing() && Near(Head(), 7), "Holding the ruler pauses the preview at that position");
            Call("ScrubTo", 6 * pps()); Call("FinishScrub");
            check(Playing() && Near(Head(), 6) && Near(Heard(), 6), "Letting go continues the preview from the chosen position");
            check(ReferenceEquals(rendered, Get("_previewMix")), "Jumping in an unchanged mix does not render it again");
            Call("StopAll"); Call("BeginScrub", 3 * pps()); Call("FinishScrub");
            check(!Playing() && Near(Head(), 3), "Moving the playhead while stopped does not start playback");

            var clips = tracks[0].Clips;
            Set("_selectedClipId", clips[0].Id); Call("DuplicateClip");
            Set("_selectedClipId", clips[0].Id); Call("DuplicateClip");
            check(clips.Select(c => c.StartOffsetSeconds).Order().SequenceEqual([0d, 10, 20]), "Duplicating twice places the copies one after another");
            Set("_selectedClipId", clips[0].Id); Call("CopyClip"); Set("_playheadSeconds", 5d); Call("PasteClip");
            check(clips[^1].StartOffsetSeconds == 30, "Pasting over a clip uses the next free space");

            clips.RemoveRange(2, clips.Count - 2);
            var first = clips.Single(c => c.StartOffsetSeconds == 0); var second = clips.Single(c => c != first);
            first.LocalTrimEndSeconds = 6; second.LocalTrimStartSeconds = 8; second.StartOffsetSeconds = 7;
            Call("CaptureDragLimits", first, 0); Call("TrimRightTo", first, 9d);
            check(Math.Abs(first.LocalTrimEndSeconds!.Value - 7) < 1e-9, "Extending a clip's end stops at the next clip");
            Call("CaptureDragLimits", second, 0); Call("TrimLeftTo", second, 2d);
            check(second.StartOffsetSeconds == 7 && second.LocalTrimStartSeconds == 8, "Extending a clip's start stops at the previous clip");

            Call("RebuildTimeline");
            var block = ((Dictionary<Guid, Border>)Get("_clipBlocks")!)[second.Id];
            second.StartOffsetSeconds = 7.5; Call("MoveClipBlocks");
            check(ReferenceEquals(block, ((Dictionary<Guid, Border>)Get("_clipBlocks")!)[second.Id]) && Math.Abs(Canvas.GetLeft(block) - 7.5 * pps()) < .001,
                "Dragging moves the existing block instead of drawing the timeline again");

            second.StartOffsetSeconds = 700;
            check((bool)Call("IsTooLong")! && ((TextBlock)editor.FindName("StatusText")).Text.Contains("10 minutes"),
                "A mix past ten minutes is refused with an explanation instead of being cut off");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            editor.Dispose();
            Directory.Delete(directory, true);
        }
    }

    private static void EditWindow(Action<bool, string> check)
    {
        var owner = new Window();
        new System.Windows.Interop.WindowInteropHelper(owner).EnsureHandle();
        var dialog = new EditSoundDialog(owner, new SoundItem(), Sound(10, _ => .2f, _ => .2f), [], [], null);
        try
        {
            void Call(string name) => typeof(EditSoundDialog).GetMethod(name, Private)!.Invoke(dialog, null);
            var canvas = (Canvas)dialog.FindName("WaveformCanvas");
            canvas.Measure(new Size(500, 100)); canvas.Arrange(new Rect(0, 0, 500, 100));
            Call("RedrawCanvas");
            var before = canvas.Children.Cast<UIElement>().ToList();
            typeof(EditSoundDialog).GetField("_playheadVisualSec", Private)!.SetValue(dialog, 5d);
            Call("MovePlayhead");
            var shift = (System.Windows.Media.TranslateTransform)typeof(EditSoundDialog).GetField("_playheadShift", Private)!.GetValue(dialog)!;
            check(before.Count < 40 && before.SequenceEqual(canvas.Children.Cast<UIElement>()) && Math.Abs(shift.X - canvas.ActualWidth / 2) < .5,
                "Edit window preview moves only the playhead");
        }
        finally { dialog.Close(); owner.Close(); }
    }
}
