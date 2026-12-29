using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Outils de réparation, bâtis sur les commandes officielles de Windows (pnputil, netsh, ipconfig).</summary>
public sealed partial class WindowsTools : ITools
{
    public const string TaskName = "PilotePlus";
    private static readonly string PnpUtil = Shell.System32("pnputil.exe");

    private sealed class Report
    {
        private readonly List<ToolLine> _lines = [];
        public bool Reboot { get; set; }
        public void Add(string text, bool ok) => _lines.Add(new ToolLine(text, ok));
        public ToolReport Done() => new(_lines, Reboot);

        /// <summary>Lance pnputil. Code 3010 : réussi, redémarrage nécessaire.</summary>
        public async Task<bool> PnpAsync(params string[] args)
        {
            var (code, output) = await Shell.RunAsync(PnpUtil, args);
            if (code is 3010 or 1641) Reboot = true;
            if (code is 0 or 3010 or 1641) return true;
            Log.Error($"pnputil : {output}");
            return false;
        }
    }

    // ----- Son -----

    public Task<ToolReport> FixSoundAsync() => Task.Run(async () =>
    {
        var report = new Report();
        foreach (var name in new[] { "AudioEndpointBuilder", "Audiosrv" })
            await Shell.RunAsync(Shell.System32("sc.exe"), ["config", name, "start=", "auto"]);
        report.Add(Loc.T("fix.sound.services"), Restart("AudioEndpointBuilder") && Start("Audiosrv"));

        var devices = DeviceScanner.GetDevices().Where(d => d.ClassName.Equals("MEDIA", StringComparison.OrdinalIgnoreCase)).ToList();
        if (devices.Count == 0) report.Add(Loc.T("fix.sound.nocard"), false);
        foreach (var d in devices) report.Add(Loc.T("fix.restarted", d.Name), await report.PnpAsync("/restart-device", d.DeviceId));

        await Task.Delay(1500); // la sortie audio réapparaît après un court instant
        var changed = Volume.Unmute();
        report.Add(Loc.T(changed switch { null => "fix.sound.nooutput", true => "fix.sound.unmuted", false => "fix.sound.volumeok" }), changed is not null);
        return report.Done();
    });

    private static bool Restart(string name)
    {
        try
        {
            using var s = new ServiceController(name);
            if (s.Status != ServiceControllerStatus.Stopped)
            {
                s.Stop(stopDependentServices: true);
                s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
            }
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException) { Log.Error(name, e); }
        return Start(name);
    }

    private static bool Start(string name)
    {
        try
        {
            using var s = new ServiceController(name);
            if (s.Status == ServiceControllerStatus.Running) return true;
            s.Start();
            s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException) { Log.Error(name, e); return false; }
    }

    // ----- Réseau -----

    public Task<ToolReport> FixNetworkAsync() => Task.Run(async () =>
    {
        var report = new Report();
        report.Add(Loc.T("fix.net.dhcp"), Start("Dhcp") & Start("Dnscache"));
        report.Add(Loc.T("fix.net.dns"), (await Shell.RunAsync(Shell.System32("ipconfig.exe"), ["/flushdns"])).ExitCode == 0);
        var winsock = (await Shell.RunAsync(Shell.System32("netsh.exe"), ["winsock", "reset"])).ExitCode == 0;
        report.Add(Loc.T("fix.net.winsock"), winsock);
        report.Reboot = winsock; // la remise à zéro ne prend effet qu'au redémarrage

        // Les cartes virtuelles (VPN, machines virtuelles) sont laissées de côté.
        var cards = DeviceScanner.GetDevices().Where(d => d.ClassName.Equals("Net", StringComparison.OrdinalIgnoreCase)
            && (d.DeviceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || d.DeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)));
        foreach (var d in cards) report.Add(Loc.T("fix.restarted", d.Name), await report.PnpAsync("/restart-device", d.DeviceId));
        return report.Done();
    });

    // ----- Périphériques -----

    public Task<IReadOnlyList<Device>> GetDevicesAsync() => Task.Run(DeviceScanner.GetDevices);

    public Task<ToolReport> FixDevicesAsync(IReadOnlyList<Device> devices) => Task.Run(async () =>
    {
        var report = new Report();
        foreach (var d in devices) await report.PnpAsync("/restart-device", d.DeviceId);
        await Task.Delay(3000);

        var still = Broken(devices);
        foreach (var d in still) await report.PnpAsync("/remove-device", d.DeviceId);
        if (still.Count > 0)
        {
            // Windows détecte à nouveau le matériel et réinstalle son pilote.
            await report.PnpAsync("/scan-devices");
            await Task.Delay(8000);
            still = Broken(devices);
        }
        var left = still.Select(d => d.DeviceId).ToHashSet();
        foreach (var d in devices)
            report.Add(Loc.T(left.Contains(d.DeviceId) ? "fix.dev.failed" : "fix.dev.ok", d.Name), !left.Contains(d.DeviceId));
        return report.Done();

        static List<Device> Broken(IReadOnlyList<Device> wanted)
        {
            var ids = wanted.Select(d => d.DeviceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return [.. DeviceScanner.GetDevices().Where(d => d.HasProblem && ids.Contains(d.DeviceId))];
        }
    });

    public Task<IReadOnlyList<GhostDevice>> GetGhostDevicesAsync() => Task.Run(GhostDevices.GetAll);

    public Task<ToolReport> RemoveGhostDevicesAsync(IReadOnlyList<GhostDevice> devices) => Task.Run(async () =>
    {
        var report = new Report();
        // Rebranché depuis l'affichage de la liste : on n'y touche plus.
        var ghosts = GhostDevices.GetAll().Select(g => g.InstanceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices.Where(d => ghosts.Contains(d.InstanceId)))
            report.Add(d.Name, await report.PnpAsync("/remove-device", d.InstanceId));
        return report.Done();
    });

    // ----- Pilotes -----

    public Task<ToolReport> RemoveDriversAsync(IReadOnlyList<Device> devices) => Task.Run(async () =>
    {
        var report = new Report();
        foreach (var group in devices.Where(d => d.IsThirdPartyDriver).GroupBy(d => d.InfName!, StringComparer.OrdinalIgnoreCase))
        {
            var name = string.Join(", ", group.Select(d => d.Name).Distinct());
            try { foreach (var d in group) await BackupService.BackupAsync(d); }
            catch (Exception e)
            {
                Log.Error($"Sauvegarde de {name}", e);
                report.Add($"{name} : {Loc.T("err.backup")}", false);
                continue;
            }
            report.Add(Loc.T("fix.driver.removed", name), await report.PnpAsync("/delete-driver", group.Key, "/uninstall"));
        }
        await report.PnpAsync("/scan-devices");
        return report.Done();
    });

    public Task<IReadOnlyList<CatalogComponent>> GetMissingComponentsAsync() => Task.Run<IReadOnlyList<CatalogComponent>>(async () =>
    {
        var catalog = await WindowsPlatform.LoadCatalogAsync([], CancellationToken.None);
        return [.. WindowsPlatform.SplitComponents(catalog)[false]];
    });

    public Task<ToolReport> InstallFromFolderAsync(string folder) => Task.Run(async () =>
    {
        var report = new Report();
        var files = Directory.EnumerateFiles(folder, "*.inf", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Take(2000).ToList();
        if (files.Count == 0) report.Add(Loc.T("off.none"), false);
        foreach (var inf in files)
        {
            // Windows vérifie la signature et n'installe le pilote que si un périphérique lui correspond.
            var (code, output) = await Shell.RunAsync(PnpUtil, ["/add-driver", inf, "/install"]);
            if (code is 3010 or 1641) report.Reboot = true;
            var ok = code is 0 or 259 or 3010 or 1641; // 259 : déjà présent, ou aucun périphérique concerné
            if (!ok) Log.Error($"{inf} : {output}");
            report.Add(Path.GetRelativePath(folder, inf) + (code == 259 ? $" : {Loc.T("off.nothing")}" : ""), ok);
        }
        return report.Done();
    });

    public Task<ToolReport> ExportDriversAsync(string folder) => Task.Run(async () =>
    {
        var report = new Report();
        var target = Path.Combine(folder, $"Pilotes {Environment.MachineName} {DateTime.Now:yyyy-MM-dd HHmm}");
        Directory.CreateDirectory(target);
        await report.PnpAsync("/export-driver", "*", target);
        var count = Directory.EnumerateFiles(target, "*.inf", SearchOption.AllDirectories).Count();
        report.Add(Loc.T("off.exported", count, target), count > 0);
        return report.Done();
    });

    // ----- Écran -----

    public IReadOnlyList<DisplayState> GetDisplays() => Displays.GetAll();
    public bool TryBestResolution(DisplayState display) => Displays.Apply(display, save: false);
    public void KeepResolution(DisplayState display) => Displays.Apply(display, save: true);
    public void RevertResolution() => Displays.Revert();

    // ----- Nettoyage -----

    private static IReadOnlyDictionary<string, string[]> CleanupFolders { get; } = new Dictionary<string, string[]>
    {
        ["temp"] = [Path.GetTempPath()],
        ["wintemp"] = [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")],
        ["reports"] =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER\ReportArchive"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER\ReportQueue"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"),
        ],
    };

    public Task<IReadOnlyList<CleanupItem>> AnalyzeCleanupAsync() => Task.Run<IReadOnlyList<CleanupItem>>(() =>
    {
        var items = new List<CleanupItem>();
        foreach (var (key, folders) in CleanupFolders)
        {
            long bytes = 0;
            var files = 0;
            foreach (var f in folders.SelectMany(SafeDelete.OldFiles)) { bytes += f.Length; files++; }
            items.Add(new CleanupItem(key, bytes, files));
        }
        var bin = new RecycleBinInfo { Size = Marshal.SizeOf<RecycleBinInfo>() };
        if (SHQueryRecycleBin(null, ref bin) == 0) items.Add(new CleanupItem("bin", bin.Bytes, (int)Math.Min(bin.Items, int.MaxValue)));
        return items;
    });

    public Task<long> CleanAsync(IReadOnlyList<string> keys) => Task.Run(async () =>
    {
        long freed = 0;
        foreach (var key in keys)
        {
            if (key == "bin")
            {
                var size = (await AnalyzeCleanupAsync()).FirstOrDefault(i => i.Key == "bin")?.Bytes ?? 0;
                if (SHEmptyRecycleBin(IntPtr.Zero, null, 7 /* sans fenêtre ni son */) == 0) freed += size;
            }
            else if (CleanupFolders.TryGetValue(key, out var folders))
                foreach (var f in folders)
                {
                    try { freed += SafeDelete.CleanFolder(f); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { Log.Error($"Nettoyage de {f}", e); }
                }
        }
        Log.Info($"Nettoyage : {freed} octets libérés");
        return freed;
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleBinInfo { public int Size; public long Bytes, Items; }

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin(string? root, ref RecycleBinInfo info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBin(IntPtr window, string? root, uint flags);

    // ----- Divers -----

    /// <summary>Ouvre l'enregistreur de Windows : Outil Capture (Windows 11) ou Xbox Game Bar (Windows 10).</summary>
    public void OpenScreenRecorder() =>
        Shell.OpenUnelevated(Environment.OSVersion.Version.Build >= 22621 ? "ms-screenclip:?type=recording" : "ms-gamebar:");

    public bool CanSchedule => AppContext.BaseDirectory.StartsWith(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\", StringComparison.OrdinalIgnoreCase);

    public async Task<bool> SetScheduleAsync(string frequency, DayOfWeek day, int hour)
    {
        var schtasks = Shell.System32("schtasks.exe");
        if (frequency == "never" || !CanSchedule)
        {
            await Shell.RunAsync(schtasks, ["/delete", "/tn", TaskName, "/f"]);
            return true;
        }
        var file = Path.Combine(AppPaths.Data, "task.xml");
        using var identity = WindowsIdentity.GetCurrent();
        await File.WriteAllTextAsync(file, ScanSchedule.ToXml(frequency, day, hour, Environment.ProcessPath!, identity.User!.Value), Encoding.Unicode);
        try
        {
            var (code, output) = await Shell.RunAsync(schtasks, ["/create", "/tn", TaskName, "/xml", file, "/f"]);
            if (code != 0) Log.Error("Planification : " + output);
            return code == 0;
        }
        finally { File.Delete(file); }
    }
}
