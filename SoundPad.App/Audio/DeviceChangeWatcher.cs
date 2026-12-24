using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace SoundPad.App.Audio;

// Windows calls this when audio devices are plugged in, unplugged, enabled or
// disabled, so SoundPad never has to poll for device changes.
internal sealed class DeviceChangeWatcher : IMMNotificationClient, IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly Action _changed;
    private bool _disposed;

    // The callback runs on a Windows audio thread and must return quickly.
    public DeviceChangeWatcher(Action changed)
    {
        _changed = changed;
        _enumerator.RegisterEndpointNotificationCallback(this);
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Notify();
    public void OnDeviceAdded(string pwstrDeviceId) => Notify();
    public void OnDeviceRemoved(string deviceId) => Notify();
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => Notify();
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    private void Notify()
    {
        if (!_disposed) _changed();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
        _enumerator.Dispose();
    }
}
