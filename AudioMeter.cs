using System.Runtime.InteropServices;

namespace LeagueFrame;

// Windows endpoint peak meter: no recording, microphone access or audio files.
internal sealed class AudioMeter : IDisposable
{
    private IAudioMeter? meter;
    private DateTime reconnect;
    internal float Read()
    {
        try
        {
            if (DateTime.UtcNow >= reconnect)
            {
                Dispose();
                reconnect = DateTime.UtcNow.AddSeconds(5);
                var enumerator = (IDeviceEnumerator)new DeviceEnumerator();
                IDevice? device = null;
                try
                {
                    Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
                    var iid = typeof(IAudioMeter).GUID;
                    Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, 0, out var obj));
                    meter = (IAudioMeter)obj;
                }
                finally
                {
                    if (device != null) Marshal.ReleaseComObject(device);
                    Marshal.ReleaseComObject(enumerator);
                }
            }
            if (meter != null && meter.GetPeakValue(out float peak) >= 0) return peak;
        }
        catch (COMException) { Dispose(); }
        return 0;
    }
    public void Dispose() { if (meter != null) Marshal.ReleaseComObject(meter); meter = null; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, nint activation, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeter
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}
