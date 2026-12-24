using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using SoundPad.App.Audio;

namespace SoundPad.App.Services;

internal enum CableStatus { Missing, RestartNeeded, Ready, Broken }

internal enum CableSetupResult { Ready, RestartNeeded, Cancelled, Failed }

// Remembered between starts, because Windows has to restart after the driver is installed.
internal sealed class CableSetupState
{
    public bool      InstalledBySoundPad { get; set; }
    public DateTime? PendingBootUtc      { get; set; } // Windows session in which setup ran
    public bool      SelectWhenReady     { get; set; }
    public Dictionary<string, string> PreviousDefaults { get; set; } = new();
}

// Sets up the virtual microphone with the unmodified VB-CABLE package by VB-Audio that comes
// with SoundPad. Runs only when asked; nothing here stays active in the background.
internal sealed class CableSetupService
{
    internal const string OutputName = "CABLE Input";   // SoundPad plays here
    internal const string InputName  = "CABLE Output";  // Discord and games listen here
    internal const string PackageHash = "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90";
    private  const string SetupExe   = "VBCABLE_Setup_x64.exe";
    private static readonly TimeSpan SetupTimeout = TimeSpan.FromMinutes(5);

    // Replaced by checks that must not touch drivers, the registry or real devices.
    internal string           PackagePath    = Path.Combine(AppContext.BaseDirectory, "ThirdParty", "VB-CABLE", "VBCABLE_Driver_Pack46.zip");
    internal string           StatePath      = Path.Combine(AppPaths.AppDataDir, "cable-setup.json");
    internal Func<bool>       DriverFound    = IsDriverRegistered;
    internal Func<string?>    FindUninstaller = GetUninstaller;
    internal Func<DateTime>   BootTime       = () => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
    internal Func<bool>       EndpointsFound = () =>
        AudioDevice.GetAll().Any(d => IsCableOutput(d.Name)) && MicDevice.GetAll().Any(d => IsCableInput(d.Name));
    internal Func<string, string, Task<bool>> RunElevated = RunElevatedAsync; // false when the user declines
    internal IDefaultDevices  Defaults       = new WindowsDefaultDevices();

    private CableSetupState? _state;
    internal CableSetupState State => _state ??= LoadState();

    internal static bool IsCableOutput(string name) => name.StartsWith(OutputName, StringComparison.OrdinalIgnoreCase);
    internal static bool IsCableInput(string name)  => name.StartsWith(InputName,  StringComparison.OrdinalIgnoreCase);

    internal bool RestartPending => State.PendingBootUtc is { } boot && (BootTime() - boot).Duration() < TimeSpan.FromMinutes(2);

    internal CableStatus GetStatus() => GetStatus(EndpointsFound());

    internal CableStatus GetStatus(bool endpointsFound)
        => RestartPending  ? CableStatus.RestartNeeded
         : endpointsFound  ? CableStatus.Ready
         : DriverFound()   ? CableStatus.Broken
         : CableStatus.Missing;

    // Installs the cable, or opens VB-Audio's own window when an earlier installation has to be
    // removed first.
    internal async Task<CableSetupResult> SetUpAsync()
    {
        var status = GetStatus();
        if (status == CableStatus.Ready)         return CableSetupResult.Ready;
        if (status == CableStatus.RestartNeeded) return CableSetupResult.RestartNeeded;

        var defaults = Defaults.Read();
        if (status == CableStatus.Broken && FindUninstaller() is { } uninstaller)
        {
            if (!await RunElevated(uninstaller, "")) return CableSetupResult.Cancelled;
            // Only a removal needs a restart; closing the window without one changes nothing.
            if (FindUninstaller() is not null) return CableSetupResult.Cancelled;
            Remember(installed: false, defaults);
            return CableSetupResult.RestartNeeded;
        }

        string folder = Path.Combine(Path.GetTempPath(), "SoundPad-VBCABLE-" + Guid.NewGuid().ToString("N"));
        var    locks  = new List<FileStream>();
        try
        {
            ExtractPackage(folder);
            // Keep the files from being replaced while Windows asks for permission.
            foreach (string file in Directory.GetFiles(folder))
                locks.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read));

            // Parts of a removed driver can still be registered; only something new counts.
            bool leftover = DriverFound();
            if (!await RunElevated(Path.Combine(folder, SetupExe), "-i -h")) return CableSetupResult.Cancelled;
            // The setup program does not report failures, so look at the result instead.
            if (!await WaitUntilAsync(() => FindUninstaller() is not null || EndpointsFound() || (!leftover && DriverFound()))) return CableSetupResult.Failed;

            Remember(installed: true, defaults);
            RestoreDefaults();
            return CableSetupResult.RestartNeeded;
        }
        finally
        {
            foreach (var file in locks) file.Dispose();
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    // Called when SoundPad starts. Returns true when a setup has just been completed by a restart.
    internal bool FinishAfterRestart()
    {
        if (State.PendingBootUtc is null || RestartPending) return false;
        RestoreDefaults();
        State.PendingBootUtc = null;
        State.PreviousDefaults.Clear();
        SaveState();
        return State.InstalledBySoundPad;
    }

    internal void CableSelected()
    {
        if (!State.SelectWhenReady) return;
        State.SelectWhenReady = false;
        SaveState();
    }

    // Windows can make a new audio device the default one, which would silence the headphones
    // or replace the microphone in other apps.
    private void RestoreDefaults()
    {
        try { Defaults.RestoreFromCable(State.PreviousDefaults); }
        catch (Exception ex) { AppLogger.Error("Cable", "Could not restore the default audio devices", ex); }
    }

    private void Remember(bool installed, Dictionary<string, string> defaults)
    {
        State.InstalledBySoundPad = installed;
        State.SelectWhenReady     = installed;
        State.PendingBootUtc      = BootTime();
        State.PreviousDefaults    = defaults;
        SaveState();
    }

    internal void ExtractPackage(string folder)
    {
        using var stream = new FileStream(PackagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(SHA256.HashData(stream)) != PackageHash)
            throw new InvalidDataException("The VB-CABLE package is damaged. Reinstall SoundPad.");
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        zip.ExtractToDirectory(folder);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 20; i++)
        {
            if (condition()) return true;
            await Task.Delay(250);
        }
        return false;
    }

    private static async Task<bool> RunElevatedAsync(string file, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(file)!,
            });
            if (process is null) return false;
            using var timeout = new CancellationTokenSource(SetupTimeout);
            await process.WaitForExitAsync(timeout.Token);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // declined
        catch (OperationCanceledException) { return true; } // still open; the result is checked next
    }

    private static bool IsDriverRegistered()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VBAudioVACMME");
        return key is not null;
    }

    private static string? GetUninstaller()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key  = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VB:VBCABLE {87459874-1236-4469}");
            if (key?.GetValue("UninstallString") is string path && File.Exists(path.Trim('"'))) return path.Trim('"');
        }
        return null;
    }

    private CableSetupState LoadState()
    {
        try { return File.Exists(StatePath) ? JsonSerializer.Deserialize<CableSetupState>(File.ReadAllText(StatePath)) ?? new() : new(); }
        catch { return new(); }
    }

    private void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(State));
        }
        catch (Exception ex) { AppLogger.Error("Cable", "Could not save the setup state", ex); }
    }

    // Used by the installer: SoundPad.App.exe --setup-cable
    internal static int RunFromInstaller()
    {
        try
        {
            var result = Task.Run(() => new CableSetupService().SetUpAsync()).GetAwaiter().GetResult();
            AppLogger.Info("Cable", $"Setup from installer: {result}");
            return ExitCode(result);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Cable", "Setup from installer failed", ex);
            return ExitCode(CableSetupResult.Failed);
        }
    }

    internal static int ExitCode(CableSetupResult result) => result switch
    {
        CableSetupResult.Ready         => 0,
        CableSetupResult.RestartNeeded => 3010,
        CableSetupResult.Cancelled     => 1602,
        _                              => 1603,
    };
}
