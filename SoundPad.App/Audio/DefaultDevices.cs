using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using SoundPad.App.Services;

namespace SoundPad.App.Audio;

internal interface IDefaultDevices
{
    Dictionary<string, string> Read();
    // Puts back a default device that was replaced by the virtual cable. Any other choice stays.
    void RestoreFromCable(IReadOnlyDictionary<string, string> previous);
}

internal sealed class WindowsDefaultDevices : IDefaultDevices
{
    private static readonly Role[] Roles = [Role.Console, Role.Multimedia, Role.Communications];

    public Dictionary<string, string> Read()
    {
        var result = new Dictionary<string, string>();
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                foreach (var role in Roles)
                {
                    if (!devices.HasDefaultAudioEndpoint(flow, role)) continue;
                    using var device = devices.GetDefaultAudioEndpoint(flow, role);
                    result[$"{flow}/{role}"] = device.ID;
                }
        }
        catch (Exception ex) { AppLogger.Error("Cable", "Could not read the default audio devices", ex); }
        return result;
    }

    public void RestoreFromCable(IReadOnlyDictionary<string, string> previous)
    {
        using var devices = new MMDeviceEnumerator();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
            foreach (var role in Roles)
            {
                if (!previous.TryGetValue($"{flow}/{role}", out string? id) || !devices.HasDefaultAudioEndpoint(flow, role)) continue;
                using var current = devices.GetDefaultAudioEndpoint(flow, role);
                bool isCable = CableSetupService.IsCableOutput(current.FriendlyName) || CableSetupService.IsCableInput(current.FriendlyName);
                if (!isCable || current.ID == id) continue;
                using var before = devices.GetDevice(id);
                if (before.State == DeviceState.Active) SetDefault(id, role);
            }
    }

    internal static void SetDefault(string id, Role role)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try { Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, (int)role)); }
        finally { Marshal.ReleaseComObject(policy); }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient { }

    // Windows has no public way to choose the default device. Only the last method is used;
    // the others keep its position in the interface.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
