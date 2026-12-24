using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;
using SoundPad.App.Models;
using WinForms = System.Windows.Forms;

namespace SoundPad.App;

public partial class MainWindow
{
    private const int LeftMouseKey  = 0x01;
    private const int RightMouseKey = 0x02;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    // Replaced by checks that simulate holding a key.
    private Func<int, bool> _isKeyDown = key => (GetAsyncKeyState(key) & 0x8000) != 0;

    // Sounds playing only while a key or mouse button stays down, with that key.
    private readonly Dictionary<Guid, int> _heldSounds = new();
    private DispatcherTimer? _holdTimer;

    // Looping, held and toggled sounds whose effects are still rendering. Removing an
    // entry cancels the playback that would otherwise start when the render finishes.
    private readonly Dictionary<Guid, object> _pendingPlays = new();

    // Single entry point for hotkeys, rows, pads and Mini Mode. heldKey is the hotkey's
    // virtual key or MidiKeyBase plus a MIDI note, or 0 when the sound was pressed with the mouse.
    internal void TriggerSound(SoundItem item, int heldKey = 0)
    {
        bool active = _activePlaybacks.ContainsKey(item.Id) || _pendingPlays.ContainsKey(item.Id);
        switch (item.PlayMode)
        {
            case PlayMode.Loop:
            case PlayMode.Toggle:
                if (active) { StopSoundById(item.Id); return; }
                PlayLibraryItem(item);
                break;

            case PlayMode.Hold:
                if (_heldSounds.ContainsKey(item.Id)) return;
                StopSoundById(item.Id);
                PlayLibraryItem(item);
                BeginHold(item.Id, heldKey != 0 ? heldKey
                    : WinForms.SystemInformation.MouseButtonsSwapped ? RightMouseKey : LeftMouseKey);
                break;

            default:
                if (heldKey == 0 && active && InterruptPreviousSounds) StopSoundById(item.Id);
                else PlayLibraryItem(item);
                break;
        }
    }

    // True when the Play button of an active sound stops it instead of layering a copy.
    private bool PressStops(SoundItem item) => InterruptPreviousSounds || item.PlayMode != PlayMode.Once;

    private void BeginHold(Guid soundId, int key)
    {
        _heldSounds[soundId] = key;
        // Global hotkeys report only the press, so watch for the release. The timer
        // exists only while something is held.
        if (_holdTimer is null)
        {
            _holdTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(20) };
            _holdTimer.Tick += HoldTimer_Tick;
        }
        _holdTimer.Start();
    }

    private void HoldTimer_Tick(object? sender, EventArgs e)
    {
        foreach (var (id, key) in _heldSounds.ToList())
            if (!(key >= MidiKeyBase ? _midiDown.Contains(key - MidiKeyBase) : _isKeyDown(key))) StopSoundById(id);
        if (_heldSounds.Count == 0) _holdTimer?.Stop();
    }

    // Forgets a sound's hold and any render it is waiting for.
    private void CancelPendingPlay(Guid soundId)
    {
        _heldSounds.Remove(soundId);
        _pendingPlays.Remove(soundId);
    }

    private void CancelAllPendingPlays()
    {
        _heldSounds.Clear();
        _pendingPlays.Clear();
        _holdTimer?.Stop();
    }

    private void SetPlayMode(SoundItem item, PlayMode mode)
    {
        if (item.PlayMode == mode) return;
        StopSoundById(item.Id);
        item.PlayMode = mode;
        TrySaveDecks();
        if (item.Hotkey is not null) ReregisterAllHotkeysAndReport("play-mode");
        FilterSoundsPanel();
        StatusText.Text = $"{item.DisplayName}: {PlayModes.Label(mode)}";
    }

    private MenuItem BuildPlayModeMenu(SoundItem item)
    {
        var menu = new MenuItem { Header = "Play Mode" };
        foreach (var (mode, label) in PlayModes.All)
        {
            var option = new MenuItem { Header = label, IsChecked = item.PlayMode == mode };
            option.Click += (_, _) => SetPlayMode(item, mode);
            menu.Items.Add(option);
        }
        return menu;
    }
}
