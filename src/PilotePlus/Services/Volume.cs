using System.Runtime.InteropServices;

namespace PilotePlus.Services;

/// <summary>Volume principal de la sortie audio par défaut (Core Audio).</summary>
internal static class Volume
{
    /// <summary>Rétablit le son s'il est coupé ou à zéro. Renvoie null s'il n'y a pas de sortie audio.</summary>
    public static bool? Unmute()
    {
        try
        {
            var devices = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
            if (devices.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return null;
            var id = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(in id, 1, IntPtr.Zero, out var endpoint));
            var volume = (IAudioEndpointVolume)endpoint;
            var context = Guid.Empty;
            Marshal.ThrowExceptionForHR(volume.GetMute(out var muted));
            Marshal.ThrowExceptionForHR(volume.GetMasterVolumeLevelScalar(out var level));
            if (muted) Marshal.ThrowExceptionForHR(volume.SetMute(false, in context));
            if (level < 0.05f) Marshal.ThrowExceptionForHR(volume.SetMasterVolumeLevelScalar(0.3f, in context));
            return muted || level < 0.05f;
        }
        catch (COMException e) { Log.Error("Volume", e); return null; }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float level, in Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, in Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, in Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, in Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, in Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
