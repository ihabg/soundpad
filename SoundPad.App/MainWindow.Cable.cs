using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using NAudio.Wave;
using SoundPad.App.Audio;
using SoundPad.App.Services;

namespace SoundPad.App;

// The virtual microphone: status, setup, repair and test.
public partial class MainWindow
{
    // Replaced by checks that must not touch the real driver.
    private CableSetupService _cable = new();
    private bool _cableBusy;
    private WaveInEvent? _cableListener;

    private void RestoreCable()
    {
        bool finished = _cable.FinishAfterRestart();
        SelectCableWhenReady();
        RefreshRoutingWizard();
        if (finished && CableFound)
            StatusText.Text = "Virtual microphone ready. In Discord or your game, choose CABLE Output as the microphone.";
    }

    private bool CableFound =>
        VirtualComboBox.ItemsSource is IEnumerable<AudioDevice> outputs && outputs.Any(d => CableSetupService.IsCableOutput(d.Name))
        && MicComboBox.ItemsSource is IEnumerable<MicDevice> mics && mics.Any(d => CableSetupService.IsCableInput(d.Name));

    // Right after a setup, use the cable without asking. Never replaces an output the user chose.
    private void SelectCableWhenReady()
    {
        if (!_cable.State.SelectWhenReady) return;
        if (VirtualComboBox.ItemsSource is not IEnumerable<AudioDevice> outputs) return;
        var cable = outputs.FirstOrDefault(d => CableSetupService.IsCableOutput(d.Name));
        if (cable is null) return;
        bool nothingChosen = string.IsNullOrEmpty(_settings.VirtualDeviceName) || _settings.VirtualDeviceName == AudioDevice.None.Name;
        _cable.CableSelected();
        if (nothingChosen) VirtualComboBox.SelectedItem = cable;
    }

    private void RefreshCableUI()
    {
        var  status    = _cable.GetStatus(CableFound);
        bool otherCable = status == CableStatus.Missing && FindBestVirtualCableDevice() is not null;
        (string text, string? button) = _cableBusy ? ("Setting up… Windows may ask for permission, and whether to install VB-Audio software.", null) : status switch
        {
            CableStatus.Ready         => ("Ready. Choose CABLE Output as the microphone in Discord or your game.", null),
            CableStatus.RestartNeeded => ("Almost done. Restart Windows to finish the setup.", null),
            CableStatus.Broken        => ("The virtual microphone is not working. It may be turned off in Windows sound settings, or need a repair.", "Repair"),
            _ when otherCable         => ("Using another virtual cable. You can also set up SoundPad's own.", "Set Up"),
            _                         => ("Not set up yet. Discord and games cannot hear SoundPad without it.", "Set Up"),
        };
        CableStatusText.Text       = text;
        CableStatusDot.Foreground  = (Brush)Application.Current.Resources[
            status == CableStatus.Ready || otherCable ? "SystemFillColorSuccessBrush" : "SystemFillColorCautionBrush"];
        CableSetupButton.Content    = button ?? "";
        CableSetupButton.Visibility = button is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void SetUpCable_Click(object sender, RoutedEventArgs e) => await SetUpCableAsync();

    internal async Task SetUpCableAsync()
    {
        if (_cableBusy) return;
        bool repair = _cable.GetStatus(CableFound) == CableStatus.Broken && _cable.FindUninstaller() is not null;
        if (repair) StatusText.Text = "In the VB-CABLE window, choose Remove Driver. Then restart Windows and click Set Up here.";
        _cableBusy = true;
        RefreshCableUI();
        try
        {
            var result = await _cable.SetUpAsync();
            StatusText.Text = result switch
            {
                CableSetupResult.Ready         => "The virtual microphone is ready.",
                CableSetupResult.RestartNeeded => repair
                    ? "The old virtual microphone was removed. Restart Windows, then click Set Up."
                    : "Virtual microphone installed. Restart Windows to finish.",
                CableSetupResult.Cancelled     => repair
                    ? "The old virtual microphone was not removed."
                    : "Virtual microphone setup was cancelled. Nothing was changed.",
                _                              => "Windows did not install the virtual microphone. Restart your PC and try again.",
            };
        }
        catch (Exception ex)
        {
            AppLogger.Error("Cable", "Setup failed", ex);
            StatusText.Text = $"Could not set up the virtual microphone: {ex.Message}";
        }
        finally
        {
            _cableBusy = false;
            RefreshCableUI();
        }
    }

    private void OpenCableWebsite_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://www.vb-cable.com") { UseShellExecute = true }); }
        catch { }
    }

    // Listens at the other end of the cable while the test tone plays, the way Discord would.
    private void ListenToCableTest()
    {
        StopCableListener();
        if (VirtualComboBox.SelectedItem is not AudioDevice output || !CableSetupService.IsCableOutput(output.Name)) return;
        var input = MicDevice.GetAll().FirstOrDefault(d => CableSetupService.IsCableInput(d.Name));
        if (input is null) return;
        try
        {
            var listener = new WaveInEvent { DeviceNumber = input.Number, WaveFormat = new WaveFormat(48000, 16, 1), BufferMilliseconds = 50 };
            _cableListener = listener;
            int loudest = 0;
            long end = Environment.TickCount64 + 1800;
            listener.DataAvailable += (_, args) =>
            {
                for (int i = 0; i + 1 < args.BytesRecorded; i += 2)
                    loudest = Math.Max(loudest, Math.Abs((int)BitConverter.ToInt16(args.Buffer, i)));
                if (loudest > 300 || Environment.TickCount64 > end) Dispatcher.BeginInvoke(() =>
                {
                    if (_cableListener != listener) return;
                    StopCableListener();
                    ShowCableTestResult(loudest > 300);
                });
            };
            listener.StartRecording();
        }
        catch (Exception ex)
        {
            StopCableListener();
            AppLogger.Error("Cable", "Could not listen to the virtual microphone", ex);
        }
    }

    private void ShowCableTestResult(bool heard) => StatusText.Text = heard
        ? "The virtual microphone works. Choose CABLE Output as the microphone in Discord or your game."
        : "No sound came through the virtual microphone. Check What others hear, and microphone access in Windows privacy settings.";

    private void StopCableListener()
    {
        var listener = _cableListener;
        _cableListener = null;
        listener?.Dispose();
    }
}
