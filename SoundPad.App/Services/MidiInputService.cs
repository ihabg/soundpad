using NAudio.Midi;

namespace SoundPad.App.Services;

// Listens to one MIDI controller. The driver calls back only when something is pressed.
internal sealed class MidiInputService : IDisposable
{
    private readonly MidiIn _input;

    public static List<string> GetDevices()
        => Enumerable.Range(0, MidiIn.NumberOfDevices).Select(i => MidiIn.DeviceInfo(i).ProductName).ToList();

    // pad reports (note, isDown) on a driver thread.
    public MidiInputService(int device, Action<int, bool> pad)
    {
        _input = new MidiIn(device);
        try
        {
            _input.MessageReceived += (_, e) =>
            {
                if (Parse(e.RawMessage) is { } message) pad(message.Note, message.Down);
            };
            _input.Start();
        }
        catch { Dispose(); throw; }
    }

    // Note number and state of a note message, or null for anything else.
    internal static (int Note, bool Down)? Parse(int rawMessage)
    {
        int command = rawMessage & 0xF0, note = (rawMessage >> 8) & 0x7F, velocity = (rawMessage >> 16) & 0x7F;
        return command switch
        {
            0x90 => (note, velocity > 0), // many controllers send velocity 0 on release
            0x80 => (note, false),
            _    => null
        };
    }

    public void Dispose()
    {
        // Closing a controller that was unplugged can report a driver error.
        try { _input.Stop(); } catch { }
        try { _input.Dispose(); } catch { }
    }
}
