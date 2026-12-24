using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.MediaFoundation;
using NAudio.Wave;
using SoundPad.App;
using SoundPad.App.Audio;
using SoundPad.App.Models;
using SoundPad.App.Services;

// Push-to-talk, ducking, loudness, now playing, random, MIDI and M4A, without real
// devices or real key presses.
internal static class VoiceAndExtrasChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Ducking(check);
        Loudness(check);
        PushToTalk(check);
        Files(check);
        Window(check);
    }

    private static float[] Tone(double peak, double seconds, double frequency = 997)
        => Enumerable.Range(0, (int)(48000 * seconds) * 2)
            .Select(i => (float)(peak * Math.Sin(2 * Math.PI * frequency * (i / 2) / 48000))).ToArray();

    private static byte[] Mic(short level)
    {
        var bytes = new byte[1920];
        Buffer.BlockCopy(Enumerable.Range(0, 960).Select(i => i % 2 == 0 ? level : (short)-level).ToArray(), 0, bytes, 0, 1920);
        return bytes;
    }

    private static void Ducking(Action<bool, string> check)
    {
        float gain = -1;
        var ducker = new VoiceDucker(g => gain = g) { DuckedGain = .2f, ThresholdDb = -40 };
        ducker.Process(Mic(30), 1920, 10_000);
        check(gain == 1f, "Background noise does not lower sounds");
        ducker.Process(Mic(3000), 1920, 10_020);
        check(gain == .2f, "Talking lowers sounds");
        ducker.Process(Mic(0), 1920, 10_300);
        check(gain == .2f, "Short pauses between words keep sounds low");
        ducker.Process(Mic(0), 1920, 10_500);
        check(gain == 1f, "Sounds return after talking stops");

        var output = new OverlapPlaybackChecks.SilentOutput();
        using var engine = new AudioPlaybackEngine(output);
        engine.Play(new CachedSound(Enumerable.Repeat(.5f, 400_000).ToArray()));
        var mic = new CachedSoundSampleProvider(new CachedSound(Enumerable.Repeat(.25f, 400_000).ToArray()));
        output.Read(200);
        engine.DuckingGain = .2f;
        var fade = output.Read(9600);
        check(fade[0] > .49f && Enumerable.Range(1, 4799).All(i => fade[i * 2] <= fade[i * 2 - 2] + 1e-6) && Math.Abs(fade[^1] - .1f) < .001f,
            "Ducking fades smoothly to the chosen level");
        engine.AddMixerInput(mic);
        check(Math.Abs(output.Read(2)[0] - .35f) < .001f, "Ducking does not lower the microphone");
        engine.RemoveMixerInput(mic);
        engine.DuckingGain = 1f; output.Read(96_000);
        check(output.Read(2)[0] == .5f, "Full volume is restored exactly");
    }

    private static void Loudness(Action<bool, string> check)
    {
        (double Loudness, double Peak) Measure(float[] data) => LoudnessMeter.Measure(new CachedSound(data), [(0, data.Length)]);
        var full = Measure(Tone(1, 2));
        check(Math.Abs(full.Loudness) < .1 && Math.Abs(full.Peak - 1) < .001, "Loudness matches the BS.1770 reference tone");
        check(Math.Abs(Measure(Tone(.1, 2)).Loudness + 20) < .1, "A tone 20 dB quieter measures 20 dB lower");
        check(Math.Abs(Measure([.. Tone(.5, 2), .. new float[48000 * 2 * 6]]).Loudness - Measure(Tone(.5, 2)).Loudness) < .7, "Silence around a sound does not change its loudness");
        check(Math.Abs(Measure(Tone(.5, .2)).Loudness + 6) < .6, "Very short sounds can be measured");
        var silent = Measure(new float[9600]);
        check(silent.Loudness == LoudnessMeter.SilenceDb && LoudnessMeter.GainFor(silent.Loudness, silent.Peak) == 1f, "Silence is left unchanged");
        double Level(double peak) { var m = Measure(Tone(peak, 1)); return peak * LoudnessMeter.GainFor(m.Loudness, m.Peak); }
        check(Math.Abs(Level(.9) - Level(.06)) < .003, "Loud and quiet sounds end up equally loud");
        check(LoudnessMeter.GainFor(-30, .9) * .9 <= .981, "Raising a quiet sound never clips its peaks");
    }

    private static void PushToTalk(Action<bool, string> check)
    {
        var sent = new List<(int Key, bool Down)>(); var down = new HashSet<int>();
        void Send(int key, bool pressed) { sent.Add((key, pressed)); if (pressed) down.Add(key); else down.Remove(key); }
        using var talk = new PushToTalkService(Send, down.Contains);
        talk.Update(true, 0);
        check(sent.Count == 0, "Without a talk key nothing is pressed");
        talk.Update(true, 86); talk.Update(true, 86);
        check(sent.SequenceEqual([(86, true)]) && talk.JustPressed(86), "The talk key is pressed once while sounds play");
        talk.Update(false, 86); talk.Update(true, 86);
        check(sent.Count == 1, "The talk key stays down between back-to-back sounds");
        down.Remove(86); talk.Update(true, 86);
        check(sent.Count == 2 && sent[1] == (86, true), "The talk key is pressed again if you let go during a sound");
        talk.Update(false, 86);
        Pump(() => !talk.IsHolding);
        check(sent[^1] == (86, false), "The talk key is released after the last sound");
        Thread.Sleep(200); // the release has been confirmed
        sent.Clear(); down.Add(86);
        talk.Update(true, 86); talk.Update(false, 86); talk.Release();
        check(sent.Count == 0, "A talk key you are holding yourself is never released for you");
        // The window is frozen here: nothing runs on this thread while it sleeps.
        sent.Clear(); down.Clear();
        talk.Update(true, 86); talk.Update(false, 86); Thread.Sleep(600);
        check(sent.SequenceEqual([(86, true), (86, false)]), "A busy window does not delay releasing the talk key");
        sent.Clear(); talk.Update(true, 86); Thread.Sleep(1900);
        check(sent.SequenceEqual([(86, true), (86, false)]), "The talk key is released if playback stops reporting");
        Thread.Sleep(200);
        sent.Clear(); down.Clear(); talk.Update(true, 86); down.Add(0x10); down.Add(9);
        talk.Update(false, 86); talk.ReleaseAfterShortcut(86, 9);
        check(sent.SequenceEqual([(86, true), (86, false)]), "The Stop All shortcut releases the talk key at once");
        Thread.Sleep(400);
        check(sent.Count == 2, "The release is not repeated while the shortcut is held");
        down.Remove(0x10); down.Remove(9); Thread.Sleep(600);
        check(sent.SequenceEqual([(86, true), (86, false), (86, false)]), "The release is repeated after the shortcut is let go");
        sent.Clear(); talk.ReleaseAfterShortcut(86, 9); Thread.Sleep(600);
        check(sent.SequenceEqual([(86, false)]), "Closing an overlay with the shortcut sends the release again");
        sent.Clear(); down.Add(86); talk.ReleaseAfterShortcut(86, 9); Thread.Sleep(600);
        check(sent.Count == 0, "The Stop All shortcut never releases a talk key you are holding");
        down.Clear(); talk.ReleaseAfterShortcut(86, 9); talk.Update(true, 86); Thread.Sleep(600);
        check(sent.SequenceEqual([(86, true)]), "A sound started right after Stop All keeps the talk key down");
        talk.Release(); Thread.Sleep(200);
        int lost = 2; var state = false; int ups = 0;
        using (var unreliable = new PushToTalkService((_, pressed) => { if (pressed) state = true; else { ups++; if (lost-- <= 0) state = false; } }, _ => state))
        {
            unreliable.Update(true, 86); unreliable.Release(); Thread.Sleep(500);
            check(!state && ups == 3, "A release that did not arrive is sent again");
        }
        down.Clear(); talk.Update(true, 86); talk.Dispose();
        check(sent[^1] == (86, false), "Closing SoundPad releases the talk key");
    }

    private static void Files(Action<bool, string> check)
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"tone-{Guid.NewGuid():N}.m4a");
        try
        {
            MediaFoundationApi.Startup();
            var data = Tone(.5, 1);
            var source = new RawSourceWaveStream(new MemoryStream(data.SelectMany(s => BitConverter.GetBytes((short)(s * 32767))).ToArray()), new WaveFormat(48000, 16, 2));
            MediaFoundationEncoder.EncodeToAac(source, path);
            check(Math.Abs(new CachedSound(path).Duration.TotalSeconds - 1) < .1, "M4A files can be loaded into the library");
        }
        finally { File.Delete(path); }
        check(MidiInputService.Parse(0x642490) == (36, true) && MidiInputService.Parse(0x002490) == (36, false)
            && MidiInputService.Parse(0x402485) == (36, false) && MidiInputService.Parse(0x7F07B0) is null && MidiInputService.Parse(0xF8) is null,
            "MIDI presses and releases are recognized and other messages ignored");
    }

    private static void Window(Action<bool, string> check)
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        var settings = new AppSettings { VirtualDeviceName = "CABLE Input" };
        int deckSaves = 0;
        var window = new MainWindow(settings, () => { }, () => deckSaves++);
        void Set(string name, object? value) => typeof(MainWindow).GetField(name, Private)!.SetValue(window, value);
        T Get<T>(string name) => (T)typeof(MainWindow).GetField(name, Private)!.GetValue(window)!;
        void Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, args);
        void Tick() => Call("PlaybackMonitor_Tick", null, EventArgs.Empty);
        bool Active(SoundItem item) => window.IsActivePlayback(item.Id);

        var opened = new List<OverlapPlaybackChecks.SilentOutput>();
        Set("_createOutput", (Func<int, int, int, IWavePlayer>)((_, _, _) => { var o = new OverlapPlaybackChecks.SilentOutput(); opened.Add(o); return o; }));
        var keys = new List<bool>(); bool keyDown = false;
        Set("_createPushToTalk", (Func<PushToTalkService>)(() => new PushToTalkService((_, down) => { keys.Add(down); keyDown = down; }, _ => keyDown)));

        var loud = new SoundItem { DisplayName = "Loud" };
        var ramp = new SoundItem { DisplayName = "Ramp" };
        var hold = new SoundItem { DisplayName = "Hold", PlayMode = PlayMode.Hold };
        var deck = new Deck { Sounds = [loud, ramp, hold] };
        Set("_activeDeck", deck); Set("_decks", new List<Deck> { deck });
        var cache = Get<Dictionary<Guid, CachedSound>>("_cachedSounds");
        cache[loud.Id] = new CachedSound(Tone(.9, 1));
        cache[ramp.Id] = new CachedSound(Enumerable.Range(0, 96_000).Select(i => i / 2 / 48000f).ToArray());
        cache[hold.Id] = new CachedSound(Tone(.5, 1));
        try
        {
            window.ApplyDeviceChange([new AudioDevice(-1, "Default Output Device"), new AudioDevice(1, "CABLE Input")], []);
            var monitor = opened[0]; var cable = opened[1];

            // Now playing
            window.PlayLibraryItem(ramp);
            var sources = ((IEnumerable<CachedSoundSampleProvider>)typeof(MainWindow).GetMethod("SourcesOf", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [Get<object>("_nowPlaying")])!).ToList();
            check(sources.Count == 2 && sources[0].Length == 96_000, "Now playing follows the newest sound on both outputs");
            monitor.Read(1000); cable.Read(600);
            Call("NowPlayingPause_Click", null, null);
            check(monitor.Read(500).All(s => s == 0) && sources[0].Position == 1000 && Active(ramp), "Pausing keeps the sound and its position");
            Tick();
            check(Get<object?>("_playbackMonitor") is null, "Nothing runs in the background while everything is paused");
            Call("NowPlayingPause_Click", null, null);
            check(Math.Abs(monitor.Read(2)[0] - 500 / 48000f) < 1e-4 && Math.Abs(cable.Read(2)[0] - 500 / 48000f) < 1e-4
                && Get<object?>("_playbackMonitor") is not null, "Resuming continues both outputs from the same place");
            var slider = (Slider)window.FindName("NowPlayingSlider");
            // Real routed events, so a slider that swallows clicks on its bar is noticed.
            void Mouse(RoutedEvent type) => slider.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = type });
            void Press() => Mouse(UIElement.PreviewMouseLeftButtonDownEvent);
            void Let() => Mouse(UIElement.PreviewMouseLeftButtonUpEvent);
            slider.Maximum = 96_000; Press(); slider.Value = 48_000;
            check(monitor.Read(200).All(s => s == 0) && cable.Read(200).All(s => s == 0), "The sound pauses while its position is being chosen");
            Tick();
            check(slider.Value == 48_000 && Active(ramp), "The chosen position is not moved back while the mouse is down");
            Let();
            check(Math.Abs(monitor.Read(2)[0] - .5f) < 1e-4 && Math.Abs(cable.Read(2)[0] - .5f) < 1e-4, "The sound continues from the chosen position on both outputs");
            Call("NowPlayingPause_Click", null, null);
            Press(); slider.Value = 24_000; Let(); Tick();
            check(monitor.Read(200).All(s => s == 0) && sources.All(s => s.Position == 24_000), "Choosing a position while paused stays paused there");
            Call("NowPlayingPause_Click", null, null);
            check(Math.Abs(monitor.Read(2)[0] - .25f) < 1e-4, "Resuming then plays from the chosen position");
            // Several mouse events can arrive before the handle is redrawn.
            var content = (FrameworkElement)window.Content;
            ((FrameworkElement)window.FindName("NowPlayingPanel")).Visibility = Visibility.Visible;
            content.Measure(new Size(1100, 700)); content.Arrange(new Rect(0, 0, 1100, 700)); content.UpdateLayout();
            Press(); slider.Value = 0; content.UpdateLayout();
            var landed = new List<double>();
            foreach (double part in new[] { .75, .75, .75, .25, .5 }) { Call("MoveSeekTo", slider.ActualWidth * part); landed.Add(slider.Value / slider.Maximum); }
            check(slider.ActualWidth > 100 && landed.Zip(new[] { .75, .75, .75, .25, .5 }).All(p => Math.Abs(p.First - p.Second) < .03),
                "Clicking the timeline lands where the mouse is, even before a redraw");
            content.UpdateLayout();
            var track = (System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track", slider);
            double handleCenter = track.Thumb.TranslatePoint(new Point(track.Thumb.ActualWidth / 2, 0), slider).X;
            check(Math.Abs(handleCenter - slider.ActualWidth * .5) < 1.5, "The handle is drawn under the mouse");
            Let();
            Press(); slider.Value = 60_000; window.PlayLibraryItem(loud); Let();
            check(!sources[0].Paused && sources[0].Position == 60_000, "A sound started during a drag does not leave the first one paused");
            window.StopSoundById(loud.Id);
            monitor.Read(96_000); cable.Read(96_000); Tick();
            check(!Active(ramp) && Get<object?>("_nowPlaying") is null, "Now playing clears when the sound ends");
            ramp.TrimStartSeconds = .25; ramp.TrimEndSeconds = .75;
            window.PlayLibraryItem(ramp);
            slider.Maximum = 48_000; Press(); slider.Value = 24_000; Let();
            check(Math.Abs(monitor.Read(2)[0] - .5f) < 1e-4, "Seeking a trimmed sound stays inside the trim");
            window.StopAllSounds();

            // Push-to-talk
            window.PlayLibraryItem(ramp);
            check(keys.Count == 0 && Get<object?>("_pushToTalk") is null, "Push-to-talk does nothing while it is off");
            window.StopAllSounds();
            settings.PushToTalkEnabled = true; settings.PushToTalkKey = 86;
            window.PlayLibraryItem(ramp);
            check(keys.SequenceEqual([true]), "Playing a sound holds the talk key");
            Call("NowPlayingPause_Click", null, null);
            Pump(() => keys.Count == 2);
            check(keys.SequenceEqual([true, false]), "Pausing the sound releases the talk key");
            Call("NowPlayingPause_Click", null, null);
            window.ApplyDeviceChange([new AudioDevice(-1, "Default Output Device")], []);
            Pump(() => keys.Count == 4);
            check(keys.SequenceEqual([true, false, true, false]), "Losing the virtual output releases the talk key");
            window.StopAllSounds();
            window.ApplyDeviceChange([new AudioDevice(-1, "Default Output Device"), new AudioDevice(1, "CABLE Input")], []);
            var tail = new SoundItem { DisplayName = "Silent ending" };
            deck.Sounds.Add(tail); cache[tail.Id] = new CachedSound([.. Tone(.5, .5), .. new float[96_000 * 3]]);
            keys.Clear();
            window.PlayLibraryItem(tail);
            opened[^1].Read(40_000); Tick(); Thread.Sleep(400);
            check(keys.SequenceEqual([true]), "The talk key stays down while the sound can be heard");
            opened[^1].Read(20_000); Tick();
            Pump(() => keys.Count == 2);
            check(keys.SequenceEqual([true, false]) && Active(tail), "Silence at the end of a sound does not hold the talk key");
            window.StopAllSounds(); deck.Sounds.Remove(tail); settings.PushToTalkEnabled = false;

            // Even loudness
            float before = Peak(loud);
            Call("QueueLoudnessScan");
            check(loud.LoudnessDb is null, "Nothing is measured while Even loudness is off");
            settings.EvenLoudness = true; deckSaves = 0;
            Call("QueueLoudnessScan");
            Pump(() => !Get<bool>("_loudnessScanning"));
            check(deck.Sounds.All(s => s.LoudnessDb is not null) && deckSaves == 1, "Every sound is measured once and saved once");
            check(before > .89f && Peak(loud) < .2f, "Even loudness lowers a loud sound");
            Call("ForgetLoudness", loud);
            check(loud.LoudnessDb is null, "Editing a sound measures it again");
            settings.EvenLoudness = false;
            check(Peak(loud) > .89f, "Turning Even loudness off restores the original level");

            // Random
            Set("_visibleSounds", new List<SoundItem> { loud, ramp });
            var picks = new List<Guid>();
            for (int i = 0; i < 6; i++) { Call("PlayRandomSound"); picks.Add(Get<Guid>("_lastRandomSound")); window.StopAllSounds(); }
            check(picks.Zip(picks.Skip(1)).All(p => p.First != p.Second) && !picks.Contains(hold.Id), "Random plays only shown sounds and never repeats one immediately");

            // MIDI
            Set("_midiLearnItem", hold); ramp.MidiNote = 36;
            Call("OnMidiPad", 36, true);
            check(hold.MidiNote == 36 && ramp.MidiNote is null && !Active(hold), "Assigning a pad moves it from its previous sound");
            Call("OnMidiPad", 36, false); Call("OnMidiPad", 36, true); Call("HoldTimer_Tick", null, EventArgs.Empty);
            check(Active(hold), "Hold to play works while a pad is held");
            Call("OnMidiPad", 36, false); Call("HoldTimer_Tick", null, EventArgs.Empty);
            check(!Active(hold), "Releasing the pad stops the sound");
            settings.SoundboardLocked = true; Call("OnMidiPad", 36, true);
            check(!Active(hold), "The soundboard lock also covers MIDI pads");
            settings.SoundboardLocked = false;

            float Peak(SoundItem item)
            {
                window.PlayLibraryItem(item);
                float peak = monitor.Read(9600).Max();
                window.StopAllSounds();
                return peak;
            }
        }
        finally { Call("StopAllSounds"); Get<PushToTalkService?>("_pushToTalk")?.Dispose(); window.Close(); }
    }

    private static void Pump(Func<bool> done)
    {
        var limit = DateTime.Now.AddSeconds(5);
        while (!done() && DateTime.Now < limit)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }
    }
}
