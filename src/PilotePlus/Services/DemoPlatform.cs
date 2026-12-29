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
    public ITools Tools { get; } = new DemoTools();
    public bool IsBoostActive { get; private set; }

    private static Device Dev(string name, string cls, string? version, string? date, string hw, int error = 0) =>
        new(name, name, cls, "", version, date is null ? null : DateOnly.Parse(date), "oem1.inf", [hw], error);

    private static DriverOffer Offer(string title, string cls, string version, string date, string hw) =>
        new(title, OfferSource.WindowsUpdate, title, cls, "", version, DateOnly.Parse(date), [hw], 42_000_000);

    public async Task<ScanResult> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct)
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
            Dev("Alienware AW2725D", "Monitor", "1.0.0.0", "2026-10-07", @"MONITOR\DELA1F2"),
            Dev("Concentrateur USB générique", "USB", "10.0.26100.1", "2026-12-04", @"USB\ROOT_HUB30"),
            Dev("Logitech G502", "Mouse", "2024.1.0.3", "2024-02-01", @"HID\VID_046D&PID_C08B"),
        ];
        DriverOffer[] offers =
        [
            Offer("Intel - Net - 12.19.2.65", "Net", "12.19.2.65", "2025-11-16", @"PCI\VEN_8086&DEV_15BB"),
            Offer("NVIDIA - Display - 32.0.15.8180", "Display", "32.0.15.8180", "2026-10-07", @"PCI\VEN_10DE&DEV_2504"),
            Offer("INTEL - System - 10.1.18.2", "System", "10.1.18.2", "2024-03-12", @"PCI\VEN_8086&DEV_A323"),
            Offer("Realtek - Extension - 10.0.22621.12", "Extension", "10.0.22621.12", "2024-01-09", @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256"),
        ];
        return new ScanResult(devices, DriverMatcher.Match(devices, offers), [.. catalog.Components.Where((_, i) => i is 4 or 6 or 8 or 12 or 13 or 15)],
            [.. catalog.Components.Where((_, i) => i is 5 or 7 or 9 or 10 or 11 or 14)],
            [
                new("VideoLAN.VLC", ExtraKind.App, "VLC media player", "3.0.18", "3.0.21", true),
                new("Mozilla.Firefox", ExtraKind.App, "Mozilla Firefox", "145.0", "146.0.1", true),
                new("kb1", ExtraKind.Windows, "2026-12 Mise à jour cumulative pour Windows 11 (KB0000000)", null, "09/12/2026", true),
                new("Logitech.GHUB", ExtraKind.Brand, "Logitech G HUB", null, null, false),
                new("store", ExtraKind.Store, Loc.T("extra.store"), null, null, false),
            ],
            new MachineInfo("ASUSTeK COMPUTER INC.", "PRIME B360-PLUS", "3202", new(2023, 7, 10), catalog.FindMaker("ASUS")), catalog, []);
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

    public Task<InstallResult> InstallExtraAsync(ExtraUpdate update, IProgress<InstallStep> progress) =>
        InstallAsync(progress, false, update.Kind == ExtraKind.Windows, InstallStep.Download, InstallStep.Install);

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

public sealed class DemoTools : ITools
{
    private static Task<ToolReport> Report(params (string Text, bool Ok)[] lines) =>
        Task.FromResult(new ToolReport([.. lines.Select(l => new ToolLine(l.Text, l.Ok))]));

    public Task<ToolReport> FixSoundAsync() => Report((Loc.T("fix.sound.services"), true), (Loc.T("fix.restarted", "Realtek(R) Audio"), true), (Loc.T("fix.sound.unmuted"), true));
    public Task<ToolReport> FixNetworkAsync() => Report((Loc.T("fix.net.dhcp"), true), (Loc.T("fix.net.dns"), true), (Loc.T("fix.net.winsock"), true));
    public Task<IReadOnlyList<Device>> GetDevicesAsync() => Task.FromResult<IReadOnlyList<Device>>(
    [
        new("a", "Périphérique USB inconnu", "USB", "", null, null, null, [], 43),
        new("b", "Realtek(R) Audio", "MEDIA", "", "6.0.9700.1", new(2024, 7, 2), "oem4.inf", []),
        new("c", "NVIDIA GeForce RTX 3060", "Display", "", "32.0.15.7700", new(2025, 8, 20), "oem9.inf", []),
    ]);
    public Task<ToolReport> FixDevicesAsync(IReadOnlyList<Device> devices) => Report([.. devices.Select(d => (Loc.T("fix.dev.ok", d.Name), true))]);
    public Task<IReadOnlyList<GhostDevice>> GetGhostDevicesAsync() => Task.FromResult<IReadOnlyList<GhostDevice>>(
        [new("1", "Clé USB SanDisk", "DiskDrive"), new("2", "Manette Xbox", "HIDClass"), new("3", "Écran Plug-and-Play générique", "Monitor")]);
    public Task<ToolReport> RemoveGhostDevicesAsync(IReadOnlyList<GhostDevice> devices) => Report([.. devices.Select(d => (d.Name, true))]);
    public Task<ToolReport> RemoveDriversAsync(IReadOnlyList<Device> devices) => Report([.. devices.Select(d => (Loc.T("fix.driver.removed", d.Name), true))]);
    public Task<IReadOnlyList<CatalogComponent>> GetMissingComponentsAsync() => Task.FromResult<IReadOnlyList<CatalogComponent>>(
        [new("x", "Microsoft Visual C++ 2010 Redistributable (x86)", "10.0.40219"), new("y", "DirectX 9.0c End-User Runtime", "9.29.1974")]);
    public Task<ToolReport> InstallFromFolderAsync(string folder) => Report((@"Audio\hdxrt.inf", true));
    public Task<ToolReport> ExportDriversAsync(string folder) => Report((Loc.T("off.exported", 42, folder), true));
    public IReadOnlyList<DisplayState> GetDisplays() => [new("1", "Écran de démonstration", 1920, 1080, 2560, 1440, 144)];
    public bool TryBestResolution(DisplayState display) => true;
    public void KeepResolution(DisplayState display) { }
    public void RevertResolution() { }
    public Task<IReadOnlyList<CleanupItem>> AnalyzeCleanupAsync() => Task.FromResult<IReadOnlyList<CleanupItem>>(
        [new("temp", 1_840_000_000, 3120), new("wintemp", 312_000_000, 540), new("reports", 48_000_000, 22), new("bin", 5_200_000_000, 87)]);
    public Task<long> CleanAsync(IReadOnlyList<string> keys) => Task.FromResult(2_200_000_000L);
    public void OpenScreenRecorder() { }
    public bool CanSchedule => true;
    public Task<bool> SetScheduleAsync(string frequency, DayOfWeek day, int hour) => Task.FromResult(true);
}
