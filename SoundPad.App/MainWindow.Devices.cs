using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
using SoundPad.App.Audio;
using SoundPad.App.Services;

namespace SoundPad.App;

public partial class MainWindow
{
    private const string DisconnectedNote = "SoundPad will switch back when it returns.";
    private const int MaxDeviceRetries = 3;

    // Replaced by checks that must not open real devices.
    private Func<int, int, int, IWavePlayer> _createOutput = AudioPlaybackEngine.CreateOutput;

    private DeviceChangeWatcher? _deviceWatcher;
    private DispatcherTimer?     _deviceChangeTimer;
    private DispatcherTimer?     _volumeSaveTimer;
    private int                  _deviceRetries;
    private bool                 _deviceFollowUp;
    private string?              _activeMicName;

    // ---- Master volumes

    private void RestoreMasterVolumes()
    {
        MonitorVolumeSlider.Value = Math.Clamp(_settings.MonitorVolume, 0, 100);
        VirtualVolumeSlider.Value = Math.Clamp(_settings.VirtualVolume, 0, 100);
        ApplyMasterVolumes();
    }

    private void ApplyMasterVolumes()
    {
        if (_monitorEngine is not null)
            _monitorEngine.SoundVolume = ConvertUiVolumeToGain(Math.Clamp(_settings.MonitorVolume, 0, 100) / 100f);
        if (_virtualEngine is not null)
            _virtualEngine.SoundVolume = ConvertUiVolumeToGain(Math.Clamp(_settings.VirtualVolume, 0, 100) / 100f);
    }

    private void MonitorVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MonitorVolumeLabel is null) return;
        _settings.MonitorVolume = (int)Math.Round(e.NewValue);
        MonitorVolumeLabel.Text = $"{_settings.MonitorVolume}%";
        MasterVolumeChanged();
    }

    private void VirtualVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VirtualVolumeLabel is null) return;
        _settings.VirtualVolume = (int)Math.Round(e.NewValue);
        VirtualVolumeLabel.Text = $"{_settings.VirtualVolume}%";
        MasterVolumeChanged();
    }

    private void MasterVolumeChanged()
    {
        ApplyMasterVolumes();
        if (IsLoaded) SaveSettingsSoon();
    }

    private void SaveSettingsSoon()
    {
        // Dragging a slider reports many values; save once it settles.
        if (_volumeSaveTimer is null)
        {
            _volumeSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _volumeSaveTimer.Tick += (_, _) => { _volumeSaveTimer.Stop(); SaveSettings(); };
        }
        _volumeSaveTimer.Stop();
        _volumeSaveTimer.Start();
    }

    // ---- Device changes

    private void StartDeviceWatcher()
    {
        try { _deviceWatcher = new DeviceChangeWatcher(QueueDeviceRefresh); }
        catch (Exception ex) { AppLogger.Error("Devices", "Device change notifications are unavailable", ex); }
    }

    private void StopDeviceWatcher()
    {
        _deviceChangeTimer?.Stop();
        _deviceWatcher?.Dispose();
        _deviceWatcher = null;
    }

    // Safe to call from audio threads.
    private void QueueDeviceRefresh() => Dispatcher.BeginInvoke(() =>
    {
        _deviceRetries  = 0;
        _deviceFollowUp = true;
        RestartDeviceTimer(TimeSpan.FromMilliseconds(700));
    });

    // One plug or unplug causes several notifications; wait until they settle.
    private void RestartDeviceTimer(TimeSpan delay)
    {
        if (_isExiting) return;
        if (_deviceChangeTimer is null)
        {
            _deviceChangeTimer = new DispatcherTimer();
            _deviceChangeTimer.Tick += (_, _) =>
            {
                _deviceChangeTimer.Stop();
                RefreshDevices();
            };
        }
        _deviceChangeTimer.Stop();
        _deviceChangeTimer.Interval = delay;
        _deviceChangeTimer.Start();
    }

    private void RefreshDevices()
    {
        try
        {
            bool ok = ApplyDeviceChange(AudioDevice.GetAll(), MicDevice.GetAll());
            // A driver can stall without reporting an error, which only shows after a moment.
            if (ok ? _deviceFollowUp : _deviceRetries++ < MaxDeviceRetries)
                RestartDeviceTimer(TimeSpan.FromSeconds(2.5));
            if (ok) _deviceFollowUp = false;
        }
        catch (Exception ex) { AppLogger.Error("Devices", "Device refresh failed", ex); }
    }

    // Moves each output to the user's chosen device, or to a fallback while that device is
    // missing. The saved choice is never changed here. Returns false if a device would not open.
    internal bool ApplyDeviceChange(List<AudioDevice> outputs, List<MicDevice> mics)
    {
        string? message = null;
        bool ok = RefreshMonitorOutput(outputs, ref message);
        ok &= RefreshVirtualOutput([AudioDevice.None, .. outputs], ref message);
        ok &= RefreshMicrophone(mics, ref message);
        SelectCableWhenReady();
        RefreshRoutingWizard();
        if (message is not null)
        {
            StatusText.Text = message;
            AppLogger.Info("Devices", message);
        }
        return ok;
    }

    private bool RefreshMonitorOutput(List<AudioDevice> outputs, ref string? message)
    {
        var    current = MonitorComboBox.SelectedItem as AudioDevice;
        string wanted  = _settings.MonitorDeviceName ?? current?.Name ?? outputs[0].Name;
        int    index   = outputs.FindIndex(d => d.Name == wanted);
        bool   missing = index < 0;
        var    target  = outputs[missing ? 0 : index];

        MonitorComboBox.SelectionChanged -= MonitorComboBox_SelectionChanged;
        MonitorComboBox.ItemsSource       = outputs;
        MonitorComboBox.SelectedItem      = target;
        MonitorComboBox.SelectionChanged += MonitorComboBox_SelectionChanged;

        bool moved = current?.Name != target.Name;
        if (!moved && _monitorEngine is { HasFailed: false }) return true;

        if (_monitorEngine is null) CreateMonitorEngine(target.Number);
        else SwitchEngine(_monitorEngine, target);
        if (_monitorEngine is not { HasFailed: false }) return false;

        if (missing)    message = $"{wanted} disconnected — using {target.Name}. {DisconnectedNote}";
        else if (moved) message = $"Monitor reconnected: {target.Name}";
        return true;
    }

    private bool RefreshVirtualOutput(List<AudioDevice> outputs, ref string? message)
    {
        var    current = VirtualComboBox.SelectedItem as AudioDevice;
        string wanted  = _settings.VirtualDeviceName ?? current?.Name ?? AudioDevice.None.Name;
        int    index   = outputs.FindIndex(d => d.Name == wanted);
        bool   missing = index < 0;
        // Never fall back to another device here: that could play the microphone out loud.
        var    target  = outputs[missing ? 0 : index];

        VirtualComboBox.SelectionChanged -= VirtualComboBox_SelectionChanged;
        VirtualComboBox.ItemsSource       = outputs;
        VirtualComboBox.SelectedItem      = target;
        VirtualComboBox.SelectionChanged += VirtualComboBox_SelectionChanged;

        bool moved = current?.Name != target.Name;
        if (target.IsNone)
        {
            if (_virtualEngine is null) return true;
            StopMicPassthrough();
            StopVirtualTestTone();
            ReleaseVirtualHandles();
            _virtualEngine.Dispose();
            _virtualEngine = null;
            if (missing) message = $"{wanted} disconnected — virtual output is off. {DisconnectedNote}";
            return true;
        }

        if (!moved && _virtualEngine is { HasFailed: false }) return true;
        if (_virtualEngine is null) CreateVirtualEngine(target.Number);
        else SwitchEngine(_virtualEngine, target);
        if (_virtualEngine is not { HasFailed: false }) return false;
        if (moved) message = $"Virtual output reconnected: {target.Name}";
        return true;
    }

    private bool RefreshMicrophone(List<MicDevice> mics, ref string? message)
    {
        var     current = MicComboBox.SelectedItem as MicDevice;
        string? wanted  = _settings.MicDeviceName ?? _activeMicName ?? current?.Name;
        // Keep a working microphone, but never start passing a different one by itself.
        var     target  = mics.FirstOrDefault(m => m.Name == wanted)
                       ?? mics.FirstOrDefault(m => m.Name == current?.Name);

        MicComboBox.SelectionChanged -= MicComboBox_SelectionChanged;
        MicComboBox.ItemsSource       = mics;
        MicComboBox.SelectedItem      = target;
        MicComboBox.SelectionChanged += MicComboBox_SelectionChanged;

        if (MicPassthroughCheckBox.IsChecked != true) return true;
        if (target is null || _virtualEngine is null)
        {
            bool wasPassing = _micPassthrough is not null;
            StopMicPassthrough();
            if (target is null && wasPassing) message = $"{wanted} disconnected — microphone is off. {DisconnectedNote}";
            return true;
        }
        if (_micPassthrough is { HasFailed: false } && _activeMicName == target.Name) return true;
        return StartMicPassthrough(keepEnabled: true);
    }

    private void SwitchEngine(AudioPlaybackEngine engine, AudioDevice device)
    {
        var (latency, buffers) = GetPresetParams();
        try { engine.SwitchOutput(() => _createOutput(device.Number, latency, buffers)); }
        catch (Exception ex) { AppLogger.Error("Devices", $"Could not switch to {device.Name}", ex); }
    }

    // Sounds keep playing on the monitor and must still be able to finish.
    private void ReleaseVirtualHandles()
    {
        foreach (var playback in _activePlaybacks.Values.SelectMany(p => p))
            playback.VirtualHandle = null;
        UpdatePushToTalk();
    }
}
