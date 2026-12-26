using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SoundPad.App.Audio;
using SoundPad.App.Controls;
using SoundPad.App.Dialogs;
using SoundPad.App.Models;
using SoundPad.App.Services;

internal static class EditorToolChecks
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    internal static void Run(Action<bool, string> check)
    {
        Surround(check);
        Workspace(check);
        EditWindow(check);
    }

    private static void Surround(Action<bool, string> check)
    {
        // A steady 440 Hz tone, the same in both ears. One turn takes 4 seconds.
        var tone = new float[CachedSound.ToSamples(8)];
        for (int i = 0; i < tone.Length; i++) tone[i] = (float)Math.Sin(i / 2 / 48000d * 440 * 2 * Math.PI) * .5f;
        var sound = new CachedSound(tone);
        float[] Render(double amount, double turn) => EffectProcessor.Render(sound, [(0, sound.TotalSamples)],
            new Dictionary<string, double> { ["surround"] = amount, ["surroundTurn"] = turn });
        double Level(float[] data, double at, int ear)
        {
            int from = CachedSound.ToSamples(at) + ear; double sum = 0;
            for (int i = 0; i < 9600; i += 2) sum += data[from + i] * data[from + i];
            return Math.Sqrt(sum / 4800);
        }
        var full = Render(100, 4);
        check(full.Length == tone.Length && full.All(s => float.IsFinite(s) && Math.Abs(s) <= 1), "8D keeps the length and never clips");
        check(Level(full, .95, 1) > Level(full, .95, 0) * 5 && Level(full, 2.95, 0) > Level(full, 2.95, 1) * 5, "8D moves the sound to the right ear, then to the left");
        check(Math.Abs(Level(full, 1.95, 0) / Level(full, 1.95, 1) - 1) < .15 && Level(full, 1.95, 0) < Level(full, 3.95, 0) * .9, "8D is centered but quieter behind the head");
        check(Math.Abs(Level(full, .95, 1) - Level(full, 4.95, 1)) < .01, "8D repeats after the chosen time per turn");
        var slow = Render(100, 8);
        check(Level(slow, 1.95, 1) > Level(slow, 1.95, 0) * 5, "Time per turn changes how fast the sound circles");
        var light = Render(30, 4);
        check(Level(light, .95, 1) / Level(light, .95, 0) is > 1.2 and < 3, "A lower strength moves the sound less");
        check(Render(0, 4).SequenceEqual(tone) && !AudioEffectCatalog.HasEffects(new Dictionary<string, double> { ["surroundTurn"] = 4 }),
            "At 0% 8D does nothing, whatever the time per turn is");
    }

    private static CachedSound Ramp(double seconds)
    {
        var samples = new float[CachedSound.ToSamples(seconds)];
        for (int i = 0; i < samples.Length; i++) samples[i] = (float)(i / 2 / 48000d / seconds * .8);
        return new CachedSound(samples);
    }

    private static void Wait(Func<bool> done)
    {
        var limit = DateTime.Now.AddSeconds(20);
        while (!done() && DateTime.Now < limit)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }
    }

    private static void Workspace(Action<bool, string> check)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string draftPath = Path.Combine(directory, "draft.json");
        using var output = new OverlapPlaybackChecks.SilentOutput();
        using var engine = new AudioPlaybackEngine(output);
        var item = new SoundItem { DisplayName = "Ramp", FilePath = Path.Combine(directory, "ramp.wav") };
        var sounds = new Dictionary<Guid, CachedSound> { [item.Id] = Ramp(10) };
        var editor = new SoundEditorWorkspace(sounds, [item], () => engine, draftPath);
        object? Get(string field) => typeof(SoundEditorWorkspace).GetField(field, Any)!.GetValue(editor);
        void Set(string field, object? value) => typeof(SoundEditorWorkspace).GetField(field, Any)!.SetValue(editor, value);
        object? Call(string name, params object?[] args) => typeof(SoundEditorWorkspace).GetMethod(name, Any)!.Invoke(editor, args);
        string Status() => ((TextBlock)editor.FindName("StatusText")).Text;
        bool Playing() => Get("_previewHandle") is not null;
        double Heard() => output.Read(2)[0] / .8 * 10;
        MixClip Clip(double start, double length = 2, double from = 0) => new()
            { SoundItemId = item.Id, StartOffsetSeconds = start, LocalTrimStartSeconds = from, LocalTrimEndSeconds = from + length };
        var tracks = (List<MixTrack>)Get("_tracks")!;
        void Use(params MixClip[][] layout)
        {
            Call("StopAll"); tracks.Clear(); Set("_selectedClipId", Guid.Empty); Set("_playheadSeconds", 0d);
            foreach (var clips in layout) tracks.Add(new MixTrack { Clips = [.. clips] });
            Call("RebuildTimeline");
        }
        void Select(params MixClip[] clips) => Call("SetSelection", clips.Select(c => c.Id), clips[0].Id);
        bool Close(double a, double b) => Math.Abs(a - b) < .001;

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            // Mute and solo
            Use([Clip(0)], [Clip(0, 4)]);
            var map = new Dictionary<Guid, SoundItem> { [item.Id] = item };
            float Peak() => MixRenderer.RenderMix(tracks, map, sounds).Samples.Max();
            float both = Peak();
            Action<MixTrack> mute = t => t.Muted = !t.Muted, solo = t => t.Solo = !t.Solo;
            Call("ToggleTrack", 1, mute);
            float first = Peak();
            check(first < both && Close(first, .16), "A muted track is left out of the mix");
            check(Close((double)Call("ContentDuration")!, 2), "The mix ends with the last clip that can be heard");
            Call("Undo");
            check(!tracks[1].Muted && Peak() == both, "Mute can be undone");
            Call("ToggleTrack", 0, solo);
            check(Close(Peak(), .16), "Solo plays only that track");
            Call("ToggleTrack", 0, mute);
            check(!(bool)Call("HasAudibleTrack")! && Status().Contains("muted"), "A mix with every track silent explains why it cannot play");

            // Fades
            var a = Clip(0, 4); var b = Clip(5); var c = Clip(8);
            Use([a, b, c], [Clip(1)]);
            Select(a);
            Call("RebuildTimeline");
            Call("DragFadeTo", a, true, 1.5); Call("DragFadeTo", a, false, 9d);
            check(a.FadeInSeconds == 1.5 && a.FadeOutSeconds == 2 && ((TextBox)editor.FindName("PanelFadeInBox")).Text.StartsWith("1.5"),
                "Dragging a fade sets it, stops at half the clip, and updates the panel");

            // Selecting several clips
            Select(a, b);
            Call("CaptureGroup"); Call("MoveGroupBy", 10d);
            check(Close(a.StartOffsetSeconds, 1) && Close(b.StartOffsetSeconds, 6), "Selected clips move together and stop at the next clip");
            Call("MoveGroupBy", -10d);
            check(a.StartOffsetSeconds == 0 && b.StartOffsetSeconds == 5, "Selected clips stop together at the start of the timeline");
            Set("_groupStarts", null);
            Select(a, b); Call("DuplicateClip");
            var copies = tracks[0].Clips.Skip(3).OrderBy(x => x.StartOffsetSeconds).ToList();
            check(copies.Count == 2 && Close(copies[0].StartOffsetSeconds, 10) && Close(copies[1].StartOffsetSeconds, 15),
                "Duplicated clips keep their spacing and do not cover other clips");
            Call("DeleteSelectedClip");
            check(tracks[0].Clips.Count == 3 && tracks[0].Clips.Contains(c), "Delete removes all selected clips and nothing else");
            Call("Undo");
            check(tracks[0].Clips.Count == 5, "Deleting several clips is one undo step");
            Call("SelectAllClips");
            check(((List<Guid>)Call("SelectedIds")!).Count == 6 && ((TextBlock)editor.FindName("ClipInfoPlaceholder")).Text.StartsWith("6 clips"),
                "Select all covers every track");
            Set("_selectedClipId", tracks[0].Clips[1].Id);
            check(((List<Guid>)Call("SelectedIds")!).Count == 1, "Selecting one clip drops the others");
            double scale = (double)Get("_pixelsPerSecond")!;
            Call("BeginMarquee", new Point(4.5 * scale, 2), false); Call("MarqueeTo", new Point(8.5 * scale, 60)); Call("FinishMarquee");
            check(((List<Guid>)Call("SelectedIds")!).Count == 2, "Dragging a box selects the clips it touches on that track only");

            // Snap and zoom
            ((CheckBox)editor.FindName("SnapCheckBox")).IsChecked = true;
            a = Clip(0, 4); b = Clip(5);
            Use([a], [b]);
            double Snap(double start) => (double)((System.Runtime.CompilerServices.ITuple)Call("SnapBody", start, 4d, a.Id)!)[0]!;
            check(Close(Snap(.95), 1) && Close(Snap(5.05), 5), "Both ends of a moving clip snap to other clips");
            Set("_playheadSeconds", 5.06);
            check(Close(Snap(5.05), 5.06), "Snap picks the nearest target");
            Set("_pixelsPerSecond", 1d); Call("RebuildTimeline");
            var ruler = (Canvas)editor.FindName("RulerCanvas");
            check(ruler.Children.OfType<TextBlock>().Count() is > 0 and < 40, "The ruler stays readable when a whole long mix is shown");
            Set("_pixelsPerSecond", 100d);

            // Loop
            Use([Clip(0, 10)]);
            Set("_loopMark", ((double, double)?)(2, 3)); Call("SetLoop", true);
            Call("StartPreview"); Wait(Playing);
            check(Playing() && Math.Abs(Heard() - 2) < .1, "Loop preview starts at the marked part");
            output.Read(CachedSound.ToSamples(.9));
            check(Math.Abs(Heard() - 2.9) < .1, "Loop preview plays the marked part");
            output.Read(CachedSound.ToSamples(.2));
            check(Math.Abs(Heard() - 2.1) < .1, "Loop preview returns to the start of the marked part");
            Call("StopAll"); Call("ClearLoop");
            a = Clip(0, 3); Use([a, Clip(4, 3)]); Select(a);
            var range = ((double From, double To))Call("GetLoopRange", 7d)!;
            check(range == (0, 3), "Without a mark, loop uses the selected clip");

            // Projects
            var name = (TextBox)editor.FindName("MixNameBox");
            var answers = new Queue<MessageBoxResult>(); int asked = 0;
            editor.Ask = (_, _) => { asked++; return answers.Dequeue(); };
            Use([Clip(0, 3)]);
            tracks[0].Solo = true;
            name.Text = "Intro: one?";
            check((bool)Call("SaveProject")! && asked == 0, "A project is saved under its mix name");
            string file = Directory.GetFiles(Path.Combine(directory, "Projects")).Single();
            check(SoundEditorProjectService.UsesSourceFile(item.FilePath, Path.Combine(directory, "none.json")), "Audio used by a saved project is protected from deletion");
            check((bool)Call("ConfirmLeavingMix")! && asked == 0, "A saved mix can be left without a question");
            tracks[0].Clips.Add(Clip(5));
            answers.Enqueue(MessageBoxResult.Cancel);
            Call("Cancel_Click", null, null);
            check(asked == 1 && tracks.Count == 1, "New mix asks about unsaved changes, and Cancel keeps the mix");
            answers.Enqueue(MessageBoxResult.No);
            Call("Cancel_Click", null, null);
            check(tracks.Count == 0, "New mix continues without saving when told to");
            var opening = (Task)Call("OpenProject", file)!;
            Wait(() => opening.IsCompleted);
            check(tracks.Count == 1 && tracks[0].Clips.Count == 1 && tracks[0].Solo && name.Text == "Intro: one?", "Opening a project brings back its tracks, switches and name");
            Call("FlushDraft");
            check(SoundEditorProjectService.Load(draftPath)?.ProjectFile == Path.GetFileName(file), "The draft remembers which project is open");
            Set("_projectFile", null);
            answers.Enqueue(MessageBoxResult.No); asked = 0;
            check(!(bool)Call("SaveProject")! && asked == 1, "Another project with the same name is not replaced without asking");
            check(SoundEditorProjectService.FileNameFor("con") == "_con.json" && SoundEditorProjectService.FileNameFor("...") == "_.json", "Unusual project names still give valid file names");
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
        var dialog = new EditSoundDialog(owner, new SoundItem { Volume = .5f }, Ramp(10), [], [], null);
        try
        {
            void Call(string name) => typeof(EditSoundDialog).GetMethod(name, Any)!.Invoke(dialog, null);
            var undo = (Button)dialog.FindName("UndoButton");
            var volume = (Slider)dialog.FindName("VolumeSlider");
            var effects = (AudioEffectsPanel)dialog.FindName("EffectsPanel");
            var fade = (TextBox)dialog.FindName("FadeInBox");
            check(!undo.IsEnabled, "The Edit window opens with nothing to undo");
            double start = volume.Value;
            volume.Value = 60; volume.Value = 70; volume.Value = 80;
            effects.GetSlider("speed").Value = 2;
            fade.Text = "1.5";
            Call("Undo");
            check(fade.Text == "" && effects.Values["speed"] == 2, "The Edit window can undo a fade");
            Call("Undo");
            check(effects.Values["speed"] == 1 && volume.Value == 80, "The Edit window can undo an effect");
            Call("Undo");
            check(volume.Value == start && !undo.IsEnabled, "Dragging the volume is one undo step");
            Call("Redo"); Call("Redo"); Call("Redo");
            check(volume.Value == 80 && effects.Values["speed"] == 2 && fade.Text == "1.5", "Redo brings the changes back in order");
        }
        finally { dialog.Close(); owner.Close(); }
    }
}
