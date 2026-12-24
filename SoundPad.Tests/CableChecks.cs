using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SoundPad.App;
using SoundPad.App.Audio;
using SoundPad.App.Models;
using SoundPad.App.Services;

// Virtual microphone setup, without touching drivers, the registry or real devices.
internal static class CableChecks
{
    private sealed class FakeDefaults : IDefaultDevices
    {
        internal int Restored;
        internal IReadOnlyDictionary<string, string>? Previous;
        public Dictionary<string, string> Read() => new() { ["Render/Console"] = "headset" };
        public void RestoreFromCable(IReadOnlyDictionary<string, string> previous) { Restored++; Previous = new Dictionary<string, string>(previous); }
    }

    private sealed class Pc
    {
        internal bool Driver, Endpoints, Uninstaller, Accept = true, Works = true;
        internal DateTime Boot = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        internal readonly List<(string File, string Arguments, bool FilesReady)> Runs = [];
        internal readonly FakeDefaults Defaults = new();
        internal readonly string Folder = Path.Combine(Path.GetTempPath(), "SoundPadCable-" + Guid.NewGuid().ToString("N"));

        internal CableSetupService Service() => new()
        {
            StatePath = Path.Combine(Folder, "cable-setup.json"),
            DriverFound = () => Driver, EndpointsFound = () => Endpoints, FindUninstaller = () => Uninstaller ? @"C:\fake\setup.exe" : null,
            BootTime = () => Boot, Defaults = Defaults,
            RunElevated = (file, arguments) =>
            {
                Runs.Add((file, arguments, File.Exists(file) && File.Exists(Path.Combine(Path.GetDirectoryName(file)!, "vbMmeCable64_win10.inf"))));
                if (Accept && Works) (Driver, Uninstaller) = arguments == "-i -h" ? (true, true) : (Driver, false);
                return Task.FromResult(Accept);
            },
        };
    }

    internal static void Run(Action<bool, string> check)
    {
        var pc = new Pc();
        try
        {
            var service = pc.Service();
            check(service.GetStatus() == CableStatus.Missing, "A PC without a cable is recognized");

            pc.Accept = false;
            check(service.SetUpAsync().Result == CableSetupResult.Cancelled && service.GetStatus() == CableStatus.Missing && !File.Exists(service.StatePath),
                "Declining permission changes nothing");

            pc.Accept = true;
            check(service.SetUpAsync().Result == CableSetupResult.RestartNeeded, "Setup asks for a restart");
            var run = pc.Runs[^1];
            check(run.Arguments == "-i -h" && run.FilesReady && Path.GetFileName(run.File) == "VBCABLE_Setup_x64.exe", "Setup runs the complete VB-CABLE package silently");
            check(!Directory.Exists(Path.GetDirectoryName(run.File)), "Temporary setup files are removed");
            check(pc.Defaults.Restored == 1 && pc.Defaults.Previous!["Render/Console"] == "headset", "The default audio devices are kept after setup");
            check(service.SetUpAsync().Result == CableSetupResult.RestartNeeded && pc.Runs.Count == 2, "Setup does not run again before the restart");
            pc.Endpoints = true;
            check(pc.Service().GetStatus() == CableStatus.RestartNeeded && !pc.Service().FinishAfterRestart(), "Reopening SoundPad still asks for the restart");

            pc.Boot = pc.Boot.AddHours(1);
            service = pc.Service();
            check(service.FinishAfterRestart() && service.GetStatus() == CableStatus.Ready && pc.Defaults.Restored == 2, "The setup finishes after the restart");
            check(!pc.Service().FinishAfterRestart() && pc.Defaults.Restored == 2, "Later starts leave the default audio devices alone");
            check(service.SetUpAsync().Result == CableSetupResult.Ready && pc.Runs.Count == 2, "A working cable is never installed again");

            pc.Endpoints = false;
            check(service.GetStatus() == CableStatus.Broken, "A cable that stopped working is recognized");
            check(service.SetUpAsync().Result == CableSetupResult.RestartNeeded && pc.Runs[^1] is { File: @"C:\fake\setup.exe", Arguments: "" }, "Repair opens VB-Audio's own window to remove the old driver");
            pc.Boot = pc.Boot.AddHours(1); service = pc.Service();
            check(!service.FinishAfterRestart(), "Removing the old driver is not reported as ready");
            check(service.SetUpAsync().Result == CableSetupResult.RestartNeeded && pc.Runs[^1].Arguments == "-i -h", "A repair installs the driver again after the restart");

            var blocked = new Pc { Works = false };
            check(blocked.Service().SetUpAsync().Result == CableSetupResult.Failed && blocked.Service().GetStatus() == CableStatus.Missing, "A driver that Windows did not install is reported");

            Directory.CreateDirectory(pc.Folder);
            string damaged = Path.Combine(pc.Folder, "damaged.zip");
            var bytes = File.ReadAllBytes(service.PackagePath); bytes[5000] ^= 1; File.WriteAllBytes(damaged, bytes);
            var bad = new Pc(); var badService = bad.Service(); badService.PackagePath = damaged;
            bool refused = false;
            try { badService.SetUpAsync().Wait(); } catch (AggregateException ex) when (ex.InnerException is InvalidDataException) { refused = true; }
            check(refused && bad.Runs.Count == 0, "A changed package is never run");
            check(CableSetupService.ExitCode(CableSetupResult.RestartNeeded) == 3010 && CableSetupService.ExitCode(CableSetupResult.Ready) == 0
                && File.ReadAllText(service.StatePath).Contains("\"InstalledBySoundPad\":true"), "The installer can read the setup result");
            check(CableSetupService.IsCableOutput("CABLE Input (VB-Audio Virtual C") && !CableSetupService.IsCableOutput("CABLE-A Input (VB-Audio Cable A)"), "Only SoundPad's own cable is matched");
        }
        finally { if (Directory.Exists(pc.Folder)) Directory.Delete(pc.Folder, true); }
        Window(check);
    }

    private static void Window(Action<bool, string> check)
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        var speakers = new AudioDevice(-1, "Default Output Device");
        var cable = new AudioDevice(1, "CABLE Input (VB-Audio Virtual C");
        var cableMic = new MicDevice(3, "CABLE Output (VB-Audio Virtual ");
        void With(string? chosen, Action<Pc, MainWindow, AppSettings, Action> body)
        {
            var pc = new Pc { Driver = true, Uninstaller = true };
            var settings = new AppSettings { VirtualDeviceName = chosen };
            var window = new MainWindow(settings, () => { }, () => { });
            void Set(string name, object value) => typeof(MainWindow).GetField(name, Private)!.SetValue(window, value);
            Set("_createOutput", (Func<int, int, int, NAudio.Wave.IWavePlayer>)((_, _, _) => new OverlapPlaybackChecks.SilentOutput()));
            var service = pc.Service();
            Set("_cable", service);
            service.State.SelectWhenReady = service.State.InstalledBySoundPad = true;
            service.State.PendingBootUtc = pc.Boot;
            try { body(pc, window, settings, () => typeof(MainWindow).GetMethod("RestoreCable", Private)!.Invoke(window, null)); }
            finally
            {
                window.StopAllSounds();
                if (Directory.Exists(pc.Folder)) Directory.Delete(pc.Folder, true);
            }
        }
        string Text(MainWindow w, string name) => ((TextBlock)w.FindName(name)).Text;
        Visibility Button(MainWindow w) => ((Button)w.FindName("CableSetupButton")).Visibility;

        With(null, (pc, window, settings, restore) =>
        {
            window.ApplyDeviceChange([speakers], []);
            check(Text(window, "CableStatusText").Contains("Restart Windows") && Button(window) == Visibility.Collapsed, "Settings ask for the restart");
            pc.Boot = pc.Boot.AddHours(1); restore();
            check(Text(window, "CableStatusText").Contains("not working") && Button(window) == Visibility.Visible, "Settings offer a repair if the cable is missing after the restart");
            window.ApplyDeviceChange([speakers, cable], [cableMic]);
            check(settings.VirtualDeviceName == cable.Name && Text(window, "CableStatusText").StartsWith("Ready"), "The new cable is selected by itself");
            ((ComboBox)window.FindName("VirtualComboBox")).SelectedIndex = 0;
            window.ApplyDeviceChange([speakers, cable], [cableMic]);
            check(settings.VirtualDeviceName == "None", "The cable is only selected once");
        });
        With("Voicemeeter Input", (_, window, settings, _) =>
        {
            window.ApplyDeviceChange([speakers, cable, new AudioDevice(2, "Voicemeeter Input")], [cableMic]);
            check(settings.VirtualDeviceName == "Voicemeeter Input", "Setup never replaces an output you chose");
        });
    }
}
