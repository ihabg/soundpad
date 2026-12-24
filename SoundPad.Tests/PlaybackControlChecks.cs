using System.Reflection;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
using SoundPad.App;
using SoundPad.App.Audio;
using SoundPad.App.Models;

// Master volumes, play modes and device changes, using silent outputs and no real devices.
internal static class PlaybackControlChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        var settings = new AppSettings();
        var window = new MainWindow(settings, () => { }, () => { });
        void Set(string name, object? value) => typeof(MainWindow).GetField(name, Private)!.SetValue(window, value);
        T Get<T>(string name) => (T)typeof(MainWindow).GetField(name, Private)!.GetValue(window)!;
        void Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, args);

        var opened = new List<(int Device, OverlapPlaybackChecks.SilentOutput Output)>();
        bool failOpen = false;
        Set("_createOutput", (Func<int, int, int, IWavePlayer>)((number, _, _) =>
        {
            if (failOpen) throw new InvalidOperationException("busy");
            var output = new OverlapPlaybackChecks.SilentOutput();
            opened.Add((number, output));
            return output;
        }));

        var steady = new SoundItem { DisplayName = "Steady" };
        var ramp   = new SoundItem { DisplayName = "Ramp", PlayMode = PlayMode.Loop };
        var deck = new Deck { Sounds = [steady, ramp] };
        Set("_activeDeck", deck); Set("_decks", new List<Deck> { deck });
        var cache = Get<Dictionary<Guid, CachedSound>>("_cachedSounds");
        cache[steady.Id] = new CachedSound(Enumerable.Repeat(.4f, 9600).ToArray());
        cache[ramp.Id]   = new CachedSound(Enumerable.Range(0, 1000).Select(i => i / 2 / 1000f).ToArray());
        bool Near(float actual, float expected) => Math.Abs(actual - expected) < .0001;
        bool Active(SoundItem item) => window.IsActivePlayback(item.Id);

        AudioDevice speakers = new(-1, "Default Output Device"), headset = new(0, "Headset"), cable = new(1, "CABLE Input");
        ComboBox monitorBox = (ComboBox)window.FindName("MonitorComboBox"), virtualBox = (ComboBox)window.FindName("VirtualComboBox");
        try
        {
            settings.MonitorDeviceName = "Headset"; settings.VirtualDeviceName = "CABLE Input";
            check(window.ApplyDeviceChange([speakers, headset, cable], []) && opened.Select(o => o.Device).SequenceEqual([0, 1]),
                "Saved monitor and virtual devices are opened by name");
            var monitor = Get<AudioPlaybackEngine>("_monitorEngine"); var virtualOut = Get<AudioPlaybackEngine>("_virtualEngine");
            var headsetOutput = opened[0].Output; var cableOutput = opened[1].Output;

            // Master volumes
            window.PlayLibraryItem(steady);
            ((Slider)window.FindName("MonitorVolumeSlider")).Value = 50;
            check(Near(headsetOutput.Read(2)[0], .1f) && Near(cableOutput.Read(2)[0], .4f),
                "The monitor volume changes a playing sound without changing what others hear");
            ((Slider)window.FindName("VirtualVolumeSlider")).Value = 0;
            check(cableOutput.Read(2)[0] == 0 && Near(headsetOutput.Read(2)[0], .1f),
                "The virtual volume can mute sounds for others while you still hear them");
            var mic = new CachedSoundSampleProvider(new CachedSound(Enumerable.Repeat(.3f, 400).ToArray()));
            virtualOut.AddMixerInput(mic);
            check(Near(cableOutput.Read(2)[0], .3f), "The virtual volume does not change the microphone");
            virtualOut.RemoveMixerInput(mic);
            check(settings.MonitorVolume == 50 && settings.VirtualVolume == 0, "Master volumes are stored in the settings");
            ((Slider)window.FindName("MonitorVolumeSlider")).Value = 100; ((Slider)window.FindName("VirtualVolumeSlider")).Value = 100;

            // Device changes
            window.ApplyDeviceChange([speakers, headset, cable, new AudioDevice(2, "TV")], []);
            check(opened.Count == 2 && Active(steady), "Plugging in an unrelated device does not interrupt playback");
            window.ApplyDeviceChange([speakers, new AudioDevice(0, "CABLE Input")], []);
            check(opened.Count == 3 && opened[2].Device == -1 && headsetOutput.Disposed && ReferenceEquals(monitor, Get<AudioPlaybackEngine>("_monitorEngine")),
                "Unplugging the monitor device switches to the default output");
            check(Near(opened[2].Output.Read(2)[0], .4f) && Near(cableOutput.Read(2)[0], .4f),
                "A playing sound continues on the fallback output and for others");
            check(settings.MonitorDeviceName == "Headset", "A temporary fallback does not replace the chosen device");
            window.ApplyDeviceChange([speakers, headset, cable], []);
            check(opened[^1].Device == 0 && (monitorBox.SelectedItem as AudioDevice)?.Name == "Headset" && Near(opened[^1].Output.Read(2)[0], .4f),
                "Reconnecting the chosen device switches back to it");
            opened[^1].Output.Fail();
            check(monitor.HasFailed, "An output that stops by itself is detected");
            int before = opened.Count;
            check(window.ApplyDeviceChange([speakers, headset, cable], []) && opened.Count == before + 1 && !monitor.HasFailed,
                "A failed output is reopened on the same device");
            opened[^1].Output.Fail(); failOpen = true;
            check(!window.ApplyDeviceChange([speakers, headset, cable], []), "A device that is still busy is reported so it can be retried");
            failOpen = false;
            check(window.ApplyDeviceChange([speakers, headset, cable], []) && !monitor.HasFailed, "A retry recovers the output");
            var headsetNow = opened[^1].Output;

            window.ApplyDeviceChange([speakers, headset], []);
            check(Get<object?>("_virtualEngine") is null && ((AudioDevice)virtualBox.SelectedItem).IsNone && cableOutput.Disposed,
                "A missing virtual cable turns virtual output off instead of using the speakers");
            headsetNow.Read(9600); headsetNow.Read(10); Call("PlaybackMonitor_Tick", null, EventArgs.Empty);
            check(!Active(steady), "A sound still finishes after its virtual output disappears");
            window.ApplyDeviceChange([speakers, headset, cable], []);
            check(Get<object?>("_virtualEngine") is not null && ((AudioDevice)virtualBox.SelectedItem).Name == "CABLE Input",
                "The virtual cable is restored when it returns");
            cableOutput = opened[^1].Output;

            // Loop
            window.TriggerSound(ramp);
            var loop = headsetNow.Read(2400);
            check(Near(loop[998], .499f) && loop[1000] == 0 && Near(loop[2100], .05f), "Loop repeats without a gap");
            Call("PlaybackMonitor_Tick", null, EventArgs.Empty);
            check(Active(ramp), "A looping sound stays active past its length");
            window.TriggerSound(ramp);
            check(!Active(ramp) && headsetNow.Read(200).All(s => s == 0), "Pressing a looping sound again stops it");

            // Toggle
            steady.PlayMode = PlayMode.Toggle;
            window.TriggerSound(steady);
            check(Active(steady), "Press again to stop: the first press plays");
            window.TriggerSound(steady);
            check(!Active(steady), "Press again to stop: the second press stops");

            // Once
            steady.PlayMode = PlayMode.Once;
            window.TriggerSound(steady, 65); window.TriggerSound(steady, 65);
            check(Near(headsetNow.Read(2)[0], .8f), "Play once keeps layering repeated presses");
            window.StopAllSounds();

            // Hold
            bool down = true; int asked = 0;
            Set("_isKeyDown", (Func<int, bool>)(key => { asked = key; return down; }));
            steady.PlayMode = PlayMode.Hold;
            window.TriggerSound(steady, 65);
            Call("HoldTimer_Tick", null, EventArgs.Empty);
            check(Active(steady) && asked == 65, "Hold to play continues while the hotkey is held");
            down = false; Call("HoldTimer_Tick", null, EventArgs.Empty);
            check(!Active(steady) && !Get<DispatcherTimer>("_holdTimer").IsEnabled, "Releasing the key stops the sound and the release check");

            // Effects still rendering when the press ends
            steady.PlaybackSpeed = .5; down = true;
            window.TriggerSound(steady, 65);
            down = false; Call("HoldTimer_Tick", null, EventArgs.Empty);
            Pump(() => Get<Dictionary<Guid, CachedSound>>("_processedSounds").ContainsKey(steady.Id));
            check(!Active(steady), "Releasing before effects finish rendering does not start the sound late");
            steady.PlayMode = PlayMode.Toggle;
            window.TriggerSound(steady);
            check(Active(steady), "The finished render is reused by the next press");
            window.StopAllSounds();
        }
        finally { Call("StopAllSounds"); window.Close(); }

        static void Pump(Func<bool> done)
        {
            var limit = DateTime.Now.AddSeconds(10);
            while (!done() && DateTime.Now < limit)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(5);
            }
        }
    }
}
