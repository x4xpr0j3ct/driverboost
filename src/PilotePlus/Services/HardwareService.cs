using System.Globalization;
using System.Management;
using LibreHardwareMonitor.Hardware;

namespace PilotePlus.Services;

internal sealed class HardwareService : IDisposable
{
    private readonly Lock _gate = new();
    private Computer? _computer;
    private bool _disposed;

    public IReadOnlyList<HardwareSection> GetSections() =>
    [
        Section("info.system", "windows",
            First("Win32_OperatingSystem", o => [("info.os", $"{o["Caption"]} ({o["Version"]})"), ("info.arch", Str(o["OSArchitecture"]))]),
            First("Win32_ComputerSystem", o => [("info.model", $"{o["Manufacturer"]} {o["Model"]}"), ("info.pcname", Str(o["Name"]))])),
        Section("info.cpu", "chip",
            Each("Win32_Processor", o => [("info.name", Str(o["Name"])), ("info.cores", $"{o["NumberOfCores"]} / {o["NumberOfLogicalProcessors"]}"), ("info.freq", $"{(Num(o["MaxClockSpeed"]) / 1000).ToString("0.00", Loc.Culture)} GHz")])),
        Section("info.gpu", "display",
            Each("Win32_VideoController", o => [("info.name", Str(o["Name"])), ("info.driver", Str(o["DriverVersion"])),
                ("info.resolution", o["CurrentHorizontalResolution"] is null ? "" : $"{o["CurrentHorizontalResolution"]} × {o["CurrentVerticalResolution"]} @ {o["CurrentRefreshRate"]} Hz")])),
        Section("info.memory", "memory",
            First("Win32_ComputerSystem", o => [("info.total", Gb(o["TotalPhysicalMemory"]))]),
            Each("Win32_PhysicalMemory", o => [("info.module", $"{Str(o["Manufacturer"])} {Gb(o["Capacity"])} {(o["Speed"] is null ? "" : $"{o["Speed"]} MT/s")}".Trim())])),
        Section("info.board", "board",
            First("Win32_BaseBoard", o => [("info.name", $"{o["Manufacturer"]} {o["Product"]}")]),
            First("Win32_BIOS", o => [("info.bios", $"{o["SMBIOSBIOSVersion"]} ({Date(o["ReleaseDate"] as string)})")])),
        Section("info.storage", "storage",
            Each("Win32_DiskDrive", o => [("info.disk", $"{Str(o["Model"])} — {Gb(o["Size"])}")])),
    ];

    public LiveStats GetLive()
    {
        lock (_gate)
        {
            double? cpu = null, cpuTemp = null, gpu = null, gpuTemp = null;
            if (!_disposed)
            {
                try
                {
                    if (_computer is null)
                    {
                        _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
                        _computer.Open();
                    }
                    foreach (var h in _computer.Hardware)
                    {
                        h.Update();
                        double? Read(SensorType type, params string[] names) => names
                            .Select(n => h.Sensors.FirstOrDefault(s => s.SensorType == type && s.Name.Contains(n, StringComparison.OrdinalIgnoreCase))?.Value)
                            .FirstOrDefault(v => v is > 0 || (v is 0 && type == SensorType.Load));
                        if (h.HardwareType == HardwareType.Cpu)
                        {
                            cpu ??= Read(SensorType.Load, "Total");
                            cpuTemp ??= Read(SensorType.Temperature, "Package", "Tctl", "Core");
                        }
                        else
                        {
                            gpu ??= Read(SensorType.Load, "GPU Core", "D3D 3D");
                            gpuTemp ??= Read(SensorType.Temperature, "GPU Core", "GPU");
                        }
                    }
                }
                catch (Exception e) { Log.Error("Capteurs", e); } // une sonde défaillante ne doit pas priver des autres mesures
            }

            var m = new Native.MemoryStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MemoryStatus>() };
            Native.GlobalMemoryStatusEx(ref m);
            const double gb = 1 << 30;
            return new LiveStats(cpu, cpuTemp, gpu, gpuTemp, (m.TotalPhys - m.AvailPhys) / gb, m.TotalPhys / gb);
        }
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; _computer?.Close(); _computer = null; }
    }

    private static HardwareSection Section(string title, string icon, params IEnumerable<(string, string)>[] rows) =>
        new(title, icon, [.. rows.SelectMany(r => r).Where(r => !string.IsNullOrWhiteSpace(r.Item2))]);

    private static List<(string, string)> First(string cls, Func<ManagementObject, (string, string)[]> read) => Read(cls, read, 1);
    private static List<(string, string)> Each(string cls, Func<ManagementObject, (string, string)[]> read) => Read(cls, read, int.MaxValue);

    private static List<(string, string)> Read(string cls, Func<ManagementObject, (string, string)[]> read, int max)
    {
        var rows = new List<(string, string)>();
        try
        {
            foreach (var o in DeviceScanner.Query("SELECT * FROM " + cls).Take(max))
                using (o) rows.AddRange(read(o));
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException) { Log.Error(cls, e); }
        return rows;
    }

    private static string Str(object? v) => v?.ToString()?.Trim() ?? "";
    private static double Num(object? v) => v is null ? 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);
    private static string Gb(object? bytes) => bytes is null ? "" : $"{(Num(bytes) / (1 << 30)).ToString("0.#", Loc.Culture)} {Loc.T("unit.gb")}";
    private static string Date(string? cim) =>
        cim is { Length: >= 8 } && DateOnly.TryParseExact(cim[..8], "yyyyMMdd", out var d) ? d.ToString("yyyy-MM-dd") : "—";
}
