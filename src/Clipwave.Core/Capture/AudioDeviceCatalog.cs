using ScreenRecorderLib;

namespace Clipwave.Core.Capture;

public sealed record AudioDeviceInfo(string Id, string Name);

/// <summary>
/// Lists input devices through the same ScreenRecorderLib API the capture engine
/// uses, so a stored id always resolves later. Never throws: without a device the
/// list is empty and the UI simply offers the system default.
/// </summary>
public static class AudioDeviceCatalog
{
    public static IReadOnlyList<AudioDeviceInfo> ListMicrophones()
    {
        try
        {
            return Recorder.GetSystemAudioCaptureDevices()
                .Where(device => !string.IsNullOrWhiteSpace(device.DeviceName))
                .Select(device => new AudioDeviceInfo(
                    device.DeviceName,
                    string.IsNullOrWhiteSpace(device.FriendlyName) ? device.DeviceName : device.FriendlyName))
                .ToList();
        }
        catch
        {
            return Array.Empty<AudioDeviceInfo>();
        }
    }
}
