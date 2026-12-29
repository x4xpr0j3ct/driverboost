using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using PilotePlus.Core;

namespace PilotePlus.Services;

internal static class BackupService
{
    private const string InfoFile = "backup.json";

    /// <summary>Copie le pilote actuel. Lève une exception si la copie échoue.</summary>
    public static async Task BackupAsync(Device device)
    {
        if (device.InfName is not { Length: > 0 } inf || device.HardwareIds.Count == 0) return; // aucun pilote à sauver

        var folder = Path.Combine(AppPaths.Backups, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        Directory.CreateDirectory(folder);
        try
        {
            string infPath;
            if (device.IsThirdPartyDriver)
            {
                var (code, output) = await Shell.RunAsync(Shell.System32("pnputil.exe"), ["/export-driver", inf, folder]);
                infPath = Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories).FirstOrDefault()
                    ?? throw new IOException($"pnputil {code} : {output}");
            }
            else
            {
                // Pilote fourni avec Windows : il reste sur le disque, il suffit de noter son emplacement.
                infPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", inf);
            }
            var backup = new DriverBackup(folder, DateTime.Now, device.Name, device.ClassName,
                device.DriverVersion, device.DriverDate, [.. device.HardwareIds], infPath);
            await File.WriteAllTextAsync(Path.Combine(folder, InfoFile), JsonSerializer.Serialize(backup));
        }
        catch { Directory.Delete(folder, true); throw; }
    }

    public static IReadOnlyList<DriverBackup> GetAll()
    {
        var list = new List<DriverBackup>();
        foreach (var folder in Directory.EnumerateDirectories(AppPaths.Backups))
        {
            try
            {
                if (JsonSerializer.Deserialize<DriverBackup>(File.ReadAllText(Path.Combine(folder, InfoFile))) is { } b)
                    list.Add(b with { Folder = folder });
            }
            catch (Exception e) when (e is IOException or JsonException) { Log.Error($"Sauvegarde illisible {folder}", e); }
        }
        return [.. list.OrderByDescending(b => b.Created)];
    }

    /// <summary>Remet l'ancien pilote, même si Windows le juge moins récent.</summary>
    public static InstallResult Restore(DriverBackup backup)
    {
        if (!File.Exists(backup.InfPath)) return InstallResult.Fail(backup.InfPath);
        var error = 0;
        foreach (var id in backup.HardwareIds)
        {
            if (Native.UpdateDriverForPlugAndPlayDevices(IntPtr.Zero, id, backup.InfPath, Native.InstallFlagForce, out var reboot))
                return new InstallResult(true, reboot);
            error = Marshal.GetLastPInvokeError();
        }
        return InstallResult.Fail($"0x{error:X8} {new Win32Exception(error).Message}");
    }

    /// <summary>Crée un point de restauration Windows et vérifie qu'il existe vraiment.</summary>
    public static bool CreateRestorePoint(string description)
    {
        const string keyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
        const string limit = "SystemRestorePointCreationFrequency";
        try
        {
            var before = LastRestorePoint();
            using var key = Registry.LocalMachine.CreateSubKey(keyPath);
            var previous = key.GetValue(limit);
            // Windows ignore sans le dire toute demande faite moins de 24 h après la précédente.
            key.SetValue(limit, 0, RegistryValueKind.DWord);
            try
            {
                using var restore = new ManagementClass(@"root\default", "SystemRestore", null);
                using var args = restore.GetMethodParameters("CreateRestorePoint");
                args["Description"] = description;
                args["RestorePointType"] = 10; // installation d'un pilote
                args["EventType"] = 100;       // début d'une modification
                using var result = restore.InvokeMethod("CreateRestorePoint", args, null);
                var code = Convert.ToUInt32(result["ReturnValue"]);
                if (code != 0) Log.Error($"Point de restauration refusé : {code}");
                return code == 0 && LastRestorePoint() > before;
            }
            finally
            {
                if (previous is null) key.DeleteValue(limit, false);
                else key.SetValue(limit, previous, RegistryValueKind.DWord);
            }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Point de restauration", e);
            return false;
        }
    }

    private static uint LastRestorePoint() =>
        DeviceScanner.Query("SELECT SequenceNumber FROM SystemRestore", @"root\default")
            .Select(o => { using (o) return Convert.ToUInt32(o["SequenceNumber"]); })
            .DefaultIfEmpty(0u).Max();
}
