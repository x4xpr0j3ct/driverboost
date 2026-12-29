using System.Management;
using Microsoft.Win32;
using PilotePlus.Core;

namespace PilotePlus.Services;

internal static class DeviceScanner
{
    public static IReadOnlyList<Device> GetDevices()
    {
        var drivers = new Dictionary<string, (string? Version, DateOnly? Date, string? Inf, string? Class)>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in Query("SELECT DeviceID, DriverVersion, DriverDate, InfName, DeviceClass FROM Win32_PnPSignedDriver"))
            using (o)
                if (o["DeviceID"] is string id)
                    drivers[id] = (o["DriverVersion"] as string, ToDate(o["DriverDate"] as string), o["InfName"] as string, o["DeviceClass"] as string);

        var devices = new List<Device>();
        foreach (var o in Query("SELECT DeviceID, Name, PNPClass, Manufacturer, HardwareID, CompatibleID, ConfigManagerErrorCode FROM Win32_PnPEntity"))
            using (o)
            {
                if (o["DeviceID"] is not string id) continue;
                var d = drivers.GetValueOrDefault(id);
                devices.Add(new Device(
                    id, o["Name"] as string ?? id, o["PNPClass"] as string ?? d.Class ?? "",
                    o["Manufacturer"] as string ?? "", d.Version, d.Date, d.Inf,
                    [.. (o["HardwareID"] as string[] ?? []), .. (o["CompatibleID"] as string[] ?? [])],
                    Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0)));
            }
        return devices;
    }

    /// <summary>Noms des programmes installés, tels qu'ils figurent dans « Applications installées ».</summary>
    public static IReadOnlyList<string> GetInstalledPrograms()
    {
        var names = new HashSet<string>();
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var root = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var name in root?.GetSubKeyNames() ?? [])
            {
                using var key = root!.OpenSubKey(name);
                if (key?.GetValue("DisplayName") is string display) names.Add(display);
            }
        }
        return [.. names];
    }

    public static IEnumerable<ManagementObject> Query(string wql, string scope = @"root\cimv2")
    {
        using var searcher = new ManagementObjectSearcher(scope, wql);
        using var results = searcher.Get();
        foreach (var o in results.Cast<ManagementObject>()) yield return o;
    }

    private static DateOnly? ToDate(string? cim) =>
        cim is { Length: >= 8 } && DateOnly.TryParseExact(cim[..8], "yyyyMMdd", out var d) ? d : null;
}
