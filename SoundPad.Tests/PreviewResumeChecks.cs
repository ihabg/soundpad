using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SoundPad.App.Audio;
using SoundPad.App.Dialogs;
using SoundPad.App.Models;

internal static class PreviewResumeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        using var output = new OverlapPlaybackChecks.SilentOutput();
        using var engine = new AudioPlaybackEngine(output);
        // Ten seconds whose sample value encodes its own position: 0 at the start, .8 at the end.
        var samples = new float[10 * 96000];
        for (int i = 0; i < samples.Length; i++) samples[i] = .8f * (i / 2) / (samples.Length / 2);
        var owner = new Window();
        new System.Windows.Interop.WindowInteropHelper(owner).EnsureHandle();
        var dialog = new EditSoundDialog(owner, new SoundItem(), new CachedSound(samples), [], [], engine);
        object? Get(string field) => typeof(EditSoundDialog).GetField(field, Private)!.GetValue(dialog);
        void Set(string field, object value) => typeof(EditSoundDialog).GetField(field, Private)!.SetValue(dialog, value);
        void Call(string name, params object[] args) => typeof(EditSoundDialog).GetMethod(name, Private)!.Invoke(dialog, args);
        void Click() => Call("Preview_Click", dialog, new RoutedEventArgs());
        double Head() => (double)Get("_playheadVisualSec")!;
        bool Playing() => Get("_previewHandle") is not null;
        void Elapse(double seconds) => Set("_playStartTime", DateTime.Now.AddSeconds(-seconds));
        double Heard() => output.Read(2)[0] / .8 * 10;
        bool Near(double a, double b) => Math.Abs(a - b) < .1;
        try
        {
            Click();
            check(Playing() && Near(Heard(), 0), "First preview starts at the beginning");
            Elapse(4); Click();
            check(!Playing() && Near(Head(), 4), "Pausing keeps the playhead where it was paused");
            Click();
            check(Playing() && Near(Head(), 4) && Near(Heard(), 4), "Playing again continues the audio from the paused position");
            Call("SeekPreview", 7d);
            check(Playing() && Near(Heard(), 7), "Seeking during a preview keeps playing from the new position");
            Call("RestartButton_Click", dialog, new RoutedEventArgs());
            check(Playing() && Near(Heard(), 0), "Back to Start restarts a running preview from the beginning");
            Click(); Call("SeekPreview", 6d);
            check(!Playing() && Near(Head(), 6), "Seeking while paused does not start playback");
            Click(); Elapse(5); Call("TickPlayhead");
            check(!Playing() && Head() == 10, "Preview ends with the playhead at the end");
            Click();
            check(Playing() && Near(Heard(), 0), "Playing after the end starts over");
            Click();

            ((TextBox)dialog.FindName("FadeOutBox")).Text = "4";
            Call("SeekPreview", 8d); Click();
            check(Math.Abs(output.Read(2)[0] - .64 * .5) < .01, "Resuming inside a fade-out keeps the correct fade level");
            Click(); ((TextBox)dialog.FindName("FadeOutBox")).Text = "";

            var segments = (List<AudioSegment>)Get("_segments")!;
            segments.Clear(); segments.AddRange([new AudioSegment(6, 9), new AudioSegment(0, 3)]);
            Call("SeekPreview", 4d); Click();
            check(Near(Heard(), 1), "Resuming in a later block plays the matching source audio");
            Click(); segments.Clear(); segments.Add(new AudioSegment(0, 10));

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
                ((SoundPad.App.Controls.AudioEffectsPanel)dialog.FindName("EffectsPanel")).GetSlider("speed").Value = .5;
                Call("SeekPreview", 0d); Click(); Pump();
                Elapse(8); Click();
                var render = Get("_renderedPreview");
                check(!Playing() && Near(Head(), 8), "Pausing a preview with effects keeps the playhead");
                Click();
                check(Playing() && ReferenceEquals(render, Get("_renderedPreview")) && Near(Heard(), 4),
                    "Resuming with effects continues at once without rendering again");
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }
        finally { Call("StopPreview"); dialog.Close(); owner.Close(); }
    }
}
