using System.Runtime.InteropServices;

namespace PilotePlus.Services;

/// <summary>Lit et change la définition des écrans.</summary>
internal static class Displays
{
    private const int UpdateRegistry = 1, Current = -1;
    private const uint AttachedToDesktop = 1, FieldWidth = 0x80000, FieldHeight = 0x100000, FieldFrequency = 0x400000;

    public static IReadOnlyList<DisplayState> GetAll()
    {
        var list = new List<DisplayState>();
        var adapter = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref adapter, 0); i++)
        {
            if ((adapter.State & AttachedToDesktop) == 0) continue;
            var now = NewMode();
            if (!EnumDisplaySettings(adapter.Name, Current, ref now)) continue;

            var best = now;
            var mode = NewMode();
            for (var n = 0; EnumDisplaySettings(adapter.Name, n, ref mode); n++)
            {
                if (mode.Bits < 32) continue;
                var gain = ((long)mode.Width * mode.Height).CompareTo((long)best.Width * best.Height);
                if (gain > 0 || (gain == 0 && mode.Width == best.Width && mode.Frequency > best.Frequency)) best = mode;
            }
            var monitor = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            var name = EnumDisplayDevices(adapter.Name, 0, ref monitor, 0) ? monitor.Description : adapter.Description;
            list.Add(new DisplayState(adapter.Name, name, now.Width, now.Height, best.Width, best.Height, best.Frequency));
        }
        return list;
    }

    public static bool Apply(DisplayState display, bool save)
    {
        var mode = NewMode();
        if (!EnumDisplaySettings(display.Device, Current, ref mode)) return false;
        (mode.Width, mode.Height, mode.Frequency) = (display.BestWidth, display.BestHeight, display.BestFrequency);
        mode.Fields = FieldWidth | FieldHeight | FieldFrequency;
        return ChangeDisplaySettingsEx(display.Device, ref mode, IntPtr.Zero, save ? UpdateRegistry : 0, IntPtr.Zero) == 0;
    }

    /// <summary>Revient aux réglages enregistrés par Windows.</summary>
    public static void Revert() => _ = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);

    private static DevMode NewMode() => new() { Size = (ushort)Marshal.SizeOf<DevMode>() };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int PositionX, PositionY;
        public uint Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TrueType, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint Bits;
        public int Width, Height;
        public uint Flags;
        public int Frequency;
        public uint IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

#pragma warning disable SYSLIB1054 // Ces structures contiennent des chaînes de taille fixe, que LibraryImport ne gère pas.
    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice result, uint flags);

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string device, int index, ref DevMode mode);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string device, ref DevMode mode, IntPtr window, int flags, IntPtr param);

    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string? device, IntPtr mode, IntPtr window, int flags, IntPtr param);
#pragma warning restore SYSLIB1054
}
