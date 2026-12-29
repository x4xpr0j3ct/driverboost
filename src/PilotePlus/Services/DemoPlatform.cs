using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Données fictives pour montrer l'interface sans toucher au PC (option --demo).</summary>
public sealed class DemoPlatform(int delay = 700) : IPlatform
{
    private readonly List<DriverBackup> _backups =
    [
        new("demo1", new DateTime(2026, 12, 12, 18, 40, 0), "NVIDIA GeForce RTX 3060", "Display", "32.0.15.6614", new(2024, 11, 29), [@"PCI\VEN_10DE"], ""),
        new("demo2", new DateTime(2026, 11, 3, 9, 15, 0), "Realtek(R) Audio", "MEDIA", "6.0.9549.1", new(2023, 7, 18), [@"HDAUDIO\VEN_10EC"], ""),
    ];

    public bool IsDemo => true;
    public bool IsBoostActive { get; private set; }

    private static Device Dev(string name, string cls, string? version, string? date, string hw, int error = 0) =>
        new(name, name, cls, "", version, date is null ? null : DateOnly.Parse(date), "oem1.inf", [hw], error);

    private static DriverOffer Offer(string title, string cls, string version, string date, string hw) =>
        new(title, OfferSource.WindowsUpdate, title, cls, "", version, DateOnly.Parse(date), [hw], 42_000_000);

    public async Task<ScanResult> ScanAsync(IProgress<string> progress, CancellationToken ct)
    {
        foreach (var step in new[] { "scan.devices", "scan.catalog", "scan.components", "scan.online" })
        {
            progress.Report(step);
            await Task.Delay(delay, ct);
        }
        using var reader = new StreamReader(typeof(DemoPlatform).Assembly.GetManifestResourceStream("catalog.json")!);
        var catalog = Catalog.Parse(await reader.ReadToEndAsync(ct));
        Device[] devices =
        [
            Dev("Intel(R) Ethernet Connection (7) I219-LM", "Net", "12.19.1.37", "2021-11-22", @"PCI\VEN_8086&DEV_15BB"),
            Dev("NVIDIA GeForce RTX 3060", "Display", "32.0.15.7700", "2025-08-20", @"PCI\VEN_10DE&DEV_2504"),
            Dev("Contrôleur de bus SM", "", null, null, @"PCI\VEN_8086&DEV_A323", 28),
            Dev("Périphérique USB inconnu", "USB", null, null, @"USB\VID_0000&PID_0002", 43),
            Dev("Realtek(R) Audio", "MEDIA", "6.0.9700.1", "2024-07-02", @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256"),
            Dev("Intel(R) Wireless Bluetooth(R)", "Bluetooth", "23.60.0.1", "2024-06-04", @"USB\VID_8087&PID_0AAA"),
            Dev("Samsung NVMe Controller", "SCSIAdapter", "3.3.0.2003", "2020-01-15", @"PCI\VEN_144D&DEV_A808"),
            Dev("Logitech G502", "Mouse", "2024.1.0.3", "2024-02-01", @"HID\VID_046D&PID_C08B"),
        ];
        DriverOffer[] offers =
        [
            Offer("Intel - Net - 12.19.2.65", "Net", "12.19.2.65", "2025-11-16", @"PCI\VEN_8086&DEV_15BB"),
            Offer("NVIDIA - Display - 32.0.15.8180", "Display", "32.0.15.8180", "2026-10-07", @"PCI\VEN_10DE&DEV_2504"),
            Offer("INTEL - System - 10.1.18.2", "System", "10.1.18.2", "2024-03-12", @"PCI\VEN_8086&DEV_A323"),
            Offer("Realtek - Extension - 10.0.22621.12", "Extension", "10.0.22621.12", "2024-01-09", @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256"),
        ];
        return new ScanResult(devices, DriverMatcher.Match(devices, offers), [.. catalog.Components.Where((_, i) => i is 0 or 2 or 4 or 5 or 8 or 9)],
            [.. catalog.Components.Where((_, i) => i is 1 or 3 or 6 or 7)], catalog, []);
    }

    private async Task<InstallResult> InstallAsync(IProgress<InstallStep> progress, bool fails, bool reboot, params InstallStep[] steps)
    {
        foreach (var s in steps) { progress.Report(s); await Task.Delay(delay); }
        return fails ? InstallResult.Fail("Windows Update 0x80240022") : new InstallResult(true, reboot);
    }

    public async Task<bool> CreateRestorePointAsync(string description) { await Task.Delay(delay); return true; }
    public Task<InstallResult> InstallDriverAsync(DriverMatch match, bool backup, IProgress<InstallStep> progress, CancellationToken ct) =>
        InstallAsync(progress, match.Device?.ClassName == "", match.Device?.ClassName == "Display", InstallStep.Backup, InstallStep.Download, InstallStep.Install);
    public Task<InstallResult> InstallComponentAsync(CatalogComponent component, IProgress<InstallStep> progress, CancellationToken ct) =>
        InstallAsync(progress, false, false, InstallStep.Download, InstallStep.Verify, InstallStep.Install);

    public Task<IReadOnlyList<DriverBackup>> GetBackupsAsync() => Task.FromResult<IReadOnlyList<DriverBackup>>([.. _backups]);
    public async Task<InstallResult> RestoreAsync(DriverBackup backup) { await Task.Delay(delay); return new(true); }
    public Task DeleteBackupAsync(DriverBackup backup) { _backups.Remove(backup); return Task.CompletedTask; }

    public Task<IReadOnlyList<BoostService>> GetBoostServicesAsync() => Task.FromResult<IReadOnlyList<BoostService>>(
        [new("SysMain", "SysMain", true), new("WSearch", "Windows Search", true), new("DiagTrack", "Expériences des utilisateurs connectés et télémétrie", true), new("Spooler", "Spouleur d'impression", true)]);
    public Task<IReadOnlyList<RunningApp>> GetRunningAppsAsync() => Task.FromResult<IReadOnlyList<RunningApp>>(
        [new(1, "firefox", "Mozilla Firefox", 1_240_000_000), new(2, "Discord", "Discord", 412_000_000), new(3, "Spotify", "Spotify", 268_000_000)]);
    public async Task<IReadOnlyList<string>> StartBoostAsync(IReadOnlyList<string> services, IReadOnlyList<int> processIds, bool highPerformance)
    { await Task.Delay(delay); IsBoostActive = true; return []; }
    public async Task<IReadOnlyList<string>> StopBoostAsync() { await Task.Delay(delay); IsBoostActive = false; return []; }

    public Task<IReadOnlyList<HardwareSection>> GetHardwareAsync() => Task.FromResult<IReadOnlyList<HardwareSection>>(
    [
        new("info.system", "windows", [("info.os", "Microsoft Windows 11 Famille (10.0.26200)"), ("info.arch", "64 bits"), ("info.model", "PC de démonstration"), ("info.pcname", "DEMO-PC")]),
        new("info.cpu", "chip", [("info.name", "Intel(R) Core(TM) i7-8700"), ("info.cores", "6 / 12"), ("info.freq", "3,20 GHz")]),
        new("info.gpu", "display", [("info.name", "NVIDIA GeForce RTX 3060"), ("info.driver", "32.0.15.7700"), ("info.resolution", "2560 × 1440 @ 144 Hz")]),
        new("info.memory", "memory", [("info.total", "16 Go"), ("info.module", "Corsair 8 Go 3200 MT/s"), ("info.module", "Corsair 8 Go 3200 MT/s")]),
        new("info.board", "board", [("info.name", "Carte mère de démonstration"), ("info.bios", "1.40 (2023-05-10)")]),
        new("info.storage", "storage", [("info.disk", "Samsung SSD 970 EVO — 465,8 Go"), ("info.disk", "Seagate Barracuda — 1863 Go")]),
    ]);
    public Task<LiveStats> GetLiveStatsAsync() => Task.FromResult(new LiveStats(18, 47, 6, 41, 7.4, 15.9));
    public Task<string?> CheckAppUpdateAsync() => Task.FromResult<string?>(null);
    public void Reboot() { }
    public void Dispose() { }
}
