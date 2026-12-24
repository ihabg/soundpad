using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace SoundPad.App.Services;

// Holds the user's talk key while sounds are sent to others.
internal sealed class PushToTalkService : IDisposable
{
    // Keeps talking until the end of a sound has left the audio buffers, and avoids
    // releasing the key between two sounds.
    private static readonly TimeSpan ReleaseDelay = TimeSpan.FromMilliseconds(300);

    private readonly Action<int, bool> _send;
    private readonly Func<int, bool> _isDown;
    private readonly DispatcherTimer _releaseTimer;
    private int  _pressedKey; // 0 while SoundPad holds nothing
    private long _pressedAt;

    public PushToTalkService() : this(SendKey, key => (GetAsyncKeyState(key) & 0x8000) != 0) { }

    internal PushToTalkService(Action<int, bool> send, Func<int, bool> isDown)
    {
        _send = send;
        _isDown = isDown;
        _releaseTimer = new DispatcherTimer { Interval = ReleaseDelay };
        _releaseTimer.Tick += (_, _) => Release();
        // Never leave the key stuck down if SoundPad stops unexpectedly.
        AppDomain.CurrentDomain.ProcessExit += OnProcessEnding;
        AppDomain.CurrentDomain.UnhandledException += OnProcessEnding;
    }

    internal bool IsHolding => _pressedKey != 0;

    // True right after pressing the key, when Windows can report it as a shortcut.
    internal bool JustPressed(uint key) => _pressedKey == key && Environment.TickCount64 - _pressedAt < 150;

    // Called when playback changes and regularly while it lasts. key 0 means disabled.
    public void Update(bool talking, int key)
    {
        if (!talking || key == 0)
        {
            if (_pressedKey != 0 && !_releaseTimer.IsEnabled) _releaseTimer.Start();
            return;
        }
        _releaseTimer.Stop();
        if (_pressedKey != 0 && _pressedKey != key) Release();
        // Already down: the user is holding it, or SoundPad is. If the user lets go
        // while a sound is still playing, the next update presses it again.
        if (_isDown(key)) return;
        _pressedKey = key;
        _pressedAt  = Environment.TickCount64;
        _send(key, true);
    }

    public void Release()
    {
        _releaseTimer.Stop();
        int key = Interlocked.Exchange(ref _pressedKey, 0);
        if (key != 0) _send(key, false);
    }

    private void OnProcessEnding(object? sender, EventArgs e)
    {
        int key = Interlocked.Exchange(ref _pressedKey, 0);
        if (key != 0) _send(key, false);
    }

    public void Dispose()
    {
        Release();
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
