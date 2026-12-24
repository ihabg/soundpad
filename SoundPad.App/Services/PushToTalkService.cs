using System.Runtime.InteropServices;

namespace SoundPad.App.Services;

// Holds the user's talk key while sounds are sent to others. The key is released from a
// background timer, so a busy or frozen window can never keep the microphone open.
internal sealed class PushToTalkService : IDisposable
{
    // Keeps talking until the end of a sound has left the audio buffers, and avoids
    // releasing the key between two sounds.
    private const int ReleaseDelay = 300;
    // Playback reports ten times a second. Without a report for this long, let go.
    private const int ReportTimeout = 1500;
    // A key-up that did not arrive is sent again a few times.
    private const int ReleaseCheckDelay = 100;
    private const int MaxReleaseRetries = 5;
    // Shift, Ctrl, Alt and both Windows keys.
    private static readonly int[] ModifierKeys = [0x10, 0x11, 0x12, 0x5B, 0x5C];
    private const int ShortcutCheckDelay = 50;
    private const int ShortcutSettleDelay = 200;
    private const int ShortcutTimeout = 5000;

    private readonly Action<int, bool> _send;
    private readonly Func<int, bool> _isDown;
    private readonly Timer _timer;
    private readonly object _lock = new();
    private int  _pressedKey;   // 0 while SoundPad holds nothing
    private int  _releasedKey;  // released, but not yet confirmed to be up
    private int  _retries;
    private bool _releasing;
    private bool _disposed;
    private int  _repeatKey;    // key-up to send again once the shortcut is let go
    private int  _shortcutKey;
    private bool _shortcutUp;
    private long _repeatUntil;
    private long _pressedAt;

    public PushToTalkService() : this(SendKey, key => (GetAsyncKeyState(key) & 0x8000) != 0) { }

    internal PushToTalkService(Action<int, bool> send, Func<int, bool> isDown)
    {
        _send = send;
        _isDown = isDown;
        _timer = new Timer(_ => OnTimer());
        // Never leave the key stuck down if SoundPad stops unexpectedly.
        AppDomain.CurrentDomain.ProcessExit += OnProcessEnding;
        AppDomain.CurrentDomain.UnhandledException += OnProcessEnding;
    }

    internal bool IsHolding { get { lock (_lock) return _pressedKey != 0; } }

    // True right after pressing the key, when Windows can report it as a shortcut.
    internal bool JustPressed(uint key)
    {
        lock (_lock) return _pressedKey == key && Environment.TickCount64 - _pressedAt < 150;
    }

    // Called when playback changes and regularly while it lasts. key 0 means disabled.
    public void Update(bool talking, int key)
    {
        lock (_lock)
        {
            if (_disposed) return;
            if (!talking || key == 0)
            {
                if (_pressedKey == 0 || _releasing) return;
                _releasing = true;
                _timer.Change(ReleaseDelay, Timeout.Infinite);
                return;
            }
            if (_pressedKey != 0 && _pressedKey != key) ReleaseNow();
            _releasing = false;
            _repeatKey = 0;
            // SoundPad's own key-up may still be on its way; it holds the key again from here.
            bool own = _releasedKey == key;
            _releasedKey = 0;
            _timer.Change(ReportTimeout, Timeout.Infinite);
            // Already down: the user is holding it, or SoundPad is. If the user lets go
            // while a sound is still playing, the next update presses it again.
            if (_isDown(key))
            {
                if (own) _pressedKey = key;
                return;
            }
            _pressedKey = key;
            _pressedAt  = Environment.TickCount64;
            _send(key, true);
        }
    }

    public void Release()
    {
        lock (_lock) ReleaseNow();
    }

    // Stopping with a shortcut releases at once. The same keys can also open an overlay (Shift+Tab
    // in Steam) that swallows the key-up, leaving the game talking although the key is up. So the
    // key-up is sent once more after the shortcut is let go, also when nothing was playing:
    // that is the case when the shortcut closes the overlay again.
    public void ReleaseAfterShortcut(int key, int shortcutKey)
    {
        lock (_lock)
        {
            if (_disposed || key == 0) return;
            ReleaseNow();
            _repeatKey   = key;
            _shortcutKey = shortcutKey;
            _shortcutUp  = false;
            _repeatUntil = Environment.TickCount64 + ShortcutTimeout;
            _timer.Change(ShortcutCheckDelay, Timeout.Infinite);
        }
    }

    private void RepeatRelease()
    {
        if (_repeatKey == 0) return;
        bool held = _isDown(_shortcutKey) || ModifierKeys.Any(_isDown);
        if (held && Environment.TickCount64 < _repeatUntil)
        {
            _shortcutUp = false;
            _timer.Change(ShortcutCheckDelay, Timeout.Infinite);
        }
        else if (!held && !_shortcutUp)
        {
            _shortcutUp = true;
            _timer.Change(ShortcutSettleDelay, Timeout.Infinite); // let the overlay finish closing
        }
        else
        {
            // Never release a key the user is holding.
            if (!held && !_isDown(_repeatKey)) _send(_repeatKey, false);
            _repeatKey = 0;
        }
    }

    private void OnTimer()
    {
        lock (_lock)
        {
            if (_disposed) return;
            if (_pressedKey != 0) { ReleaseNow(); return; }
            if (_releasedKey == 0) { RepeatRelease(); return; }
            if (!_isDown(_releasedKey) || ++_retries > MaxReleaseRetries) { _releasedKey = 0; RepeatRelease(); return; }
            _send(_releasedKey, false);
            _timer.Change(ReleaseCheckDelay, Timeout.Infinite);
        }
    }

    private void ReleaseNow()
    {
        _releasing = false;
        if (_pressedKey == 0) return;
        int key = _pressedKey;
        _pressedKey  = 0;
        _releasedKey = key;
        _retries     = 0;
        _send(key, false);
        if (!_disposed) _timer.Change(ReleaseCheckDelay, Timeout.Infinite);
    }

    private void OnProcessEnding(object? sender, EventArgs e) => Release();

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseNow();
            _timer.Dispose();
        }
        AppDomain.CurrentDomain.ProcessExit -= OnProcessEnding;
        AppDomain.CurrentDomain.UnhandledException -= OnProcessEnding;
    }

    private static void SendKey(int key, bool down)
    {
        var input = new Input();
        if (key is 0x04 or 0x05 or 0x06) // middle, back and forward mouse buttons
        {
            input.Type = 0;
            input.Data.Mouse.Data  = key == 0x05 ? 1u : key == 0x06 ? 2u : 0u;
            input.Data.Mouse.Flags = key == 0x04 ? (down ? 0x0020u : 0x0040u) : (down ? 0x0080u : 0x0100u);
        }
        else
        {
            uint scan = MapVirtualKey((uint)key, 4); // includes the prefix of extended keys
            input.Type = 1;
            input.Data.Keyboard.Key   = (ushort)key;
            input.Data.Keyboard.Scan  = (ushort)(scan & 0xFF);
            input.Data.Keyboard.Flags = (down ? 0u : 0x0002u) | ((scan & 0xFF00) != 0 ? 0x0001u : 0u);
        }
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public MouseData Mouse;
        [FieldOffset(0)] public KeyboardData Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData { public int X, Y; public uint Data, Flags, Time; public nint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardData { public ushort Key, Scan; public uint Flags, Time; public nint ExtraInfo; }

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
