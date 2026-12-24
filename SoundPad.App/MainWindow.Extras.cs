using System.Windows;
using System.Windows.Controls;
using SoundPad.App.Audio;
using SoundPad.App.Dialogs;
using SoundPad.App.Models;
using SoundPad.App.Services;

namespace SoundPad.App;

// Random sound and MIDI controllers.
public partial class MainWindow
{
    private const int MidiKeyBase = 0x10000; // above every Windows virtual key

    private readonly HashSet<int> _midiDown = new();
    private List<SoundItem>   _visibleSounds = [];
    private Guid              _lastRandomSound;
    private MidiInputService? _midi;
    private SoundItem?        _midiLearnItem;
    private bool              _restoringMidi;

    // ---- Random sound

    private void RandomSound_Click(object sender, RoutedEventArgs e) => PlayRandomSound();

    // Chooses from the sounds the current category, tag and search show.
    private void PlayRandomSound()
    {
        var choices = _visibleSounds.Where(s => _cachedSounds.ContainsKey(s.Id)
            && !(s.PlayMode == PlayMode.Loop && _activePlaybacks.ContainsKey(s.Id))).ToList();
        if (choices.Count > 1) choices.RemoveAll(s => s.Id == _lastRandomSound);
        if (choices.Count == 0)
        {
            StatusText.Text = "No sounds to choose from in this view.";
            return;
        }
        var item = choices[Random.Shared.Next(choices.Count)];
        _lastRandomSound = item.Id;
        PlayLibraryItem(item);
    }

    private void RefreshRandomHotkeyDisplay()
    {
        RandomHotkeyText.Text = _settings.RandomSoundHotkey?.DisplayText ?? "No hotkey";
        ClearRandomHotkeyButton.IsEnabled = _settings.RandomSoundHotkey is not null;
    }

    private void SetRandomHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_hotkeyService is null) { StatusText.Text = "Global shortcuts are unavailable in this session."; return; }
        var dialog = new HotkeyCaptureDialog(this, "Random sound", _settings.RandomSoundHotkey);
        if (dialog.ShowDialog() != true) return;
        if (dialog.WasCleared) { ClearRandomHotkey_Click(sender, e); return; }
        if (dialog.ResultBinding is not { } binding) return;

        if (!SameHotkey(binding, _settings.RandomSoundHotkey) && FindHotkeyOwner(binding, null) is { } owner)
        {
            StatusText.Text = $"{binding.DisplayText} is already assigned to {owner}. Choose another shortcut.";
            return;
        }
        var previous = _settings.RandomSoundHotkey;
        _settings.RandomSoundHotkey = binding;
        if (ReregisterAllHotkeysAndReport("random-set").RandomSoundFailed)
        {
            _settings.RandomSoundHotkey = previous;
            ReregisterAllHotkeysAndReport("random-rollback");
            StatusText.Text = $"Windows could not register {binding.DisplayText}. Choose another shortcut.";
            return;
        }
        SaveSettings();
        RefreshRandomHotkeyDisplay();
        StatusText.Text = $"Random sound shortcut: {binding.DisplayText}";
    }

    private void ClearRandomHotkey_Click(object sender, RoutedEventArgs e)
    {
        _settings.RandomSoundHotkey = null;
        ReregisterAllHotkeysAndReport("random-clear");
        SaveSettings();
        RefreshRandomHotkeyDisplay();
    }

    private static bool SameHotkey(HotkeyBinding? a, HotkeyBinding? b)
        => a is not null && b is not null && a.Key == b.Key && (a.Modifiers & 0xF) == (b.Modifiers & 0xF);

    // ---- MIDI

    private void RestoreMidi()
    {
        _restoringMidi = true;
        MidiSwitch.IsChecked = _settings.MidiEnabled;
        _restoringMidi = false;
        if (_settings.MidiEnabled) StartMidi();
        else RefreshMidiUI();
    }

    private void MidiSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (_restoringMidi) return;
        _settings.MidiEnabled = MidiSwitch.IsChecked == true;
        SaveSettings();
        if (_settings.MidiEnabled) StartMidi();
        else { StopMidi(); RefreshMidiUI(); }
    }

    // Opening the list looks for controllers that were plugged in later.
    private void MidiDeviceBox_DropDownOpened(object? sender, EventArgs e) => FillMidiDevices();

    private void MidiDeviceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_restoringMidi || MidiDeviceBox.SelectedItem is not string name) return;
        _settings.MidiDeviceName = name;
        SaveSettings();
        StartMidi();
    }

    private List<string> FillMidiDevices()
    {
        var devices = MidiInputService.GetDevices();
        _restoringMidi = true;
        MidiDeviceBox.ItemsSource  = devices;
        MidiDeviceBox.SelectedItem = devices.Contains(_settings.MidiDeviceName ?? "") ? _settings.MidiDeviceName : null;
        _restoringMidi = false;
        return devices;
    }

    private void StartMidi()
    {
        StopMidi();
        try
        {
            var devices = FillMidiDevices();
            int index = _settings.MidiDeviceName is null ? (devices.Count > 0 ? 0 : -1) : devices.IndexOf(_settings.MidiDeviceName);
            if (index >= 0)
            {
                _midi = new MidiInputService(index, (note, down) => Dispatcher.BeginInvoke(() => OnMidiPad(note, down)));
                _settings.MidiDeviceName = devices[index];
                FillMidiDevices();
            }
            RefreshMidiUI();
        }
        catch (Exception ex)
        {
            AppLogger.Error("MIDI", "Could not open the controller", ex);
            RefreshMidiUI();
            MidiStatusText.Text = "Could not open the controller. Another app may be using it.";
        }
    }

    private void StopMidi()
    {
        _midi?.Dispose();
        _midi = null;
        _midiDown.Clear();
        _midiLearnItem = null;
    }

    private void RefreshMidiUI()
    {
        MidiDeviceBox.IsEnabled = _settings.MidiEnabled;
        MidiStatusText.Text = !_settings.MidiEnabled ? "Off. Nothing is opened or checked while this is off."
            : _midi is not null ? "Connected. Right-click a sound and choose MIDI Pad to assign it."
            : _settings.MidiDeviceName is { } name ? $"{name} is not connected. Plug it in, then choose it from the list."
            : "No MIDI controller found. Plug one in, then open the list.";
    }

    private void OnMidiPad(int note, bool down)
    {
        if (!down) { _midiDown.Remove(note); return; }
        _midiDown.Add(note);
        if (_midiLearnItem is { } learning)
        {
            _midiLearnItem = null;
            foreach (var other in _library.Where(s => s.MidiNote == note)) other.MidiNote = null;
            learning.MidiNote = note;
            TrySaveDecks();
            FilterSoundsPanel();
            StatusText.Text = $"{learning.DisplayName} is assigned to MIDI pad {note}";
            return;
        }
        if (_settings.SoundboardLocked) return;
        if (_library.FirstOrDefault(s => s.MidiNote == note) is { } item) TriggerSound(item, MidiKeyBase + note);
    }

    private MenuItem BuildMidiMenu(SoundItem item)
    {
        var menu = new MenuItem { Header = item.MidiNote is { } note ? $"MIDI Pad ({note})" : "MIDI Pad" };
        var assign = new MenuItem { Header = "Assign…" };
        assign.Click += (_, _) =>
        {
            if (_midi is null)
            {
                StatusText.Text = "Turn on MIDI in Settings and connect a controller first.";
                return;
            }
            _midiLearnItem = item;
            StatusText.Text = $"Press a pad or key on your controller for {item.DisplayName}…";
        };
        var clear = new MenuItem { Header = "Clear", IsEnabled = item.MidiNote is not null };
        clear.Click += (_, _) =>
        {
            item.MidiNote = null;
            TrySaveDecks();
            FilterSoundsPanel();
        };
        menu.Items.Add(assign);
        menu.Items.Add(clear);
        return menu;
    }
}
