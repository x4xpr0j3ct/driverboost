using System.Runtime.InteropServices;
using System.Text.Json;
using PilotePlus.Core;

namespace PilotePlus.Services;

public sealed class WindowsPlatform : IPlatform
{
    private readonly WindowsUpdateSource _windowsUpdate = new();
    private readonly HardwareService _hardware = new();

    public bool IsDemo => false;
    public ITools Tools { get; } = new WindowsTools();

    public async Task<ScanResult> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct)
    {
        var warnings = new List<string>();

        progress.Report("scan.devices");
        var devices = await Task.Run(DeviceScanner.GetDevices, ct);
        var machine = await Task.Run(ReadMachine, ct);
        ct.ThrowIfCancellationRequested();

        progress.Report("scan.catalog");
        var catalog = await LoadCatalogAsync(warnings, ct);
        machine = machine with { Support = machine.Model.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ? null : catalog.FindMaker(machine.Maker) };

        progress.Report("scan.components");
        var installed = await Task.Run(DeviceScanner.GetInstalledPrograms, ct);
        var components = options.Components ? await Task.Run(() => SplitComponents(catalog), ct) : Array.Empty<CatalogComponent>().ToLookup(_ => true);

        progress.Report("scan.online");
        _windowsUpdate.Clear();
        // Chaque source peut échouer sans priver des autres. Windows Update ne s'interrompt pas : on cesse de l'attendre.
        var windowsUpdate = SearchWindowsUpdateAsync();
        var nvidia = Try("warn.nvidia", () => NvidiaSource.FindAsync(devices, ct));
        var apps = options.Apps ? Try("warn.winget", () => WingetClient.GetUpgradesAsync(ct)) : Task.FromResult<IReadOnlyList<ExtraUpdate>?>(null);
        await Task.WhenAll(windowsUpdate, nvidia, apps);
        ct.ThrowIfCancellationRequested();

        var (drivers, software) = await windowsUpdate;
        drivers ??= [];
        List<ExtraUpdate> extras = [.. software ?? [], .. await apps ?? []];
        if (options.Apps)
        {
            extras.AddRange(catalog.FindMissingBrands(devices, installed).Select(b => new ExtraUpdate(b.WingetId, ExtraKind.Brand, b.Name, null, null, false)));
            extras.Add(new ExtraUpdate("store", ExtraKind.Store, Loc.T("extra.store"), null, null, false));
        }

        var offers = drivers.Concat(options.WhqlOnly ? [] : catalog.ToOffers());
        if (await nvidia is { } gpu) offers = offers.Append(gpu);
        var matches = DriverMatcher.Match(devices, offers);
        Log.Info($"Analyse : {devices.Count} périphériques, {drivers.Count} offres Windows Update, {matches.Count} correspondances, {extras.Count} autres");
        return new ScanResult(devices, matches, [.. components[false]], [.. components[true]], extras, machine, catalog, warnings);

        async Task<(IReadOnlyList<DriverOffer>?, IReadOnlyList<ExtraUpdate>?)> SearchWindowsUpdateAsync()
        {
            var found = await Try("warn.wu", () => Task.Run(_windowsUpdate.SearchDrivers, ct).WaitAsync(ct));
            // Inutile d'attendre une seconde fois un service qui ne répond pas.
            return (found, options.Windows && found is not null ? await Try("warn.windows", () => Task.Run(_windowsUpdate.SearchWindows, ct).WaitAsync(ct)) : null);
        }

        async Task<T?> Try<T>(string warning, Func<Task<T>> source)
        {
            try { return await source(); }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                Log.Error(warning, e);
                lock (warnings) warnings.Add(warning);
                return default;
            }
        }
    }

    private static MachineInfo ReadMachine()
    {
        string Read(string cls, string property) =>
            DeviceScanner.Query($"SELECT {property} FROM {cls}").Select(o => { using (o) return o[property]?.ToString()?.Trim(); }).FirstOrDefault() ?? "";
        var (maker, model) = (Read("Win32_ComputerSystem", "Manufacturer"), Read("Win32_ComputerSystem", "Model"));
        // Un PC assemblé n'a pas de modèle à lui : c'est la carte mère qui compte.
        if (maker.Length == 0 || new[] { "System manufacturer", "To Be Filled", "Default string", "O.E.M" }.Any(x => (maker + model).Contains(x, StringComparison.OrdinalIgnoreCase)))
            (maker, model) = (Read("Win32_BaseBoard", "Manufacturer"), Read("Win32_BaseBoard", "Product"));
        var date = Read("Win32_BIOS", "ReleaseDate");
        return new MachineInfo(maker, model, Read("Win32_BIOS", "SMBIOSBIOSVersion"),
            date.Length >= 8 && DateOnly.TryParseExact(date[..8], "yyyyMMdd", out var d) ? d : null, null);
    }

    /// <summary>Composants du catalogue, selon qu'ils sont installés (true) ou non (false).</summary>
    internal static ILookup<bool, CatalogComponent> SplitComponents(Catalog catalog)
    {
        var installed = DeviceScanner.GetInstalledPrograms();
        return catalog.Components.ToLookup(c => Catalog.IsInstalled(c, installed, f => File.Exists(Shell.System32(Path.GetFileName(f)))));
    }

    internal static async Task<Catalog> LoadCatalogAsync(List<string> warnings, CancellationToken ct)
    {
        try { return Catalog.Parse(await Downloader.GetTextAsync(AppInfo.CatalogUrl, ct)); }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            Log.Error("Catalogue en ligne indisponible, copie intégrée utilisée", e);
            warnings.Add("warn.catalog");
        }
        using var reader = new StreamReader(typeof(WindowsPlatform).Assembly.GetManifestResourceStream("catalog.json")!);
        return Catalog.Parse(await reader.ReadToEndAsync(ct));
    }

    public Task<bool> CreateRestorePointAsync(string description) => Task.Run(() => BackupService.CreateRestorePoint(description));

    public Task<InstallResult> InstallDriverAsync(DriverMatch match, bool backup, IProgress<InstallStep> progress, CancellationToken ct) => Guard(async () =>
    {
        if (backup && match.Device is { } device)
        {
            progress.Report(InstallStep.Backup);
            try { await BackupService.BackupAsync(device); }
            catch (Exception e)
            {
                // Pas de copie, pas d'installation : on ne pourrait plus revenir en arrière.
                Log.Error($"Sauvegarde de {device.Name}", e);
                return InstallResult.Fail(Loc.T("err.backup"));
            }
        }
        if (match.Offer.Entry is { } entry)
            return await RunInstallerAsync(entry.Url, entry.Publisher, entry.Sha256, entry.SilentArgs, progress, ct);
        return await Task.Run(() => _windowsUpdate.Install(match.Offer.Id, progress), ct);
    }, match.Offer.Title);

    public Task<InstallResult> InstallComponentAsync(CatalogComponent c, IProgress<InstallStep> progress, CancellationToken ct) => Guard(() =>
    {
        if (c.WingetId is null) return RunInstallerAsync(c.Url!, c.Publisher!, null, c.SilentArgs, progress, ct);
        progress.Report(InstallStep.Install);
        return WingetClient.InstallAsync(c.WingetId, upgrade: false);
    }, c.Name);

    public Task<InstallResult> InstallExtraAsync(ExtraUpdate update, IProgress<InstallStep> progress) => Guard(async () =>
    {
        progress.Report(InstallStep.Install);
        return update.Kind switch
        {
            ExtraKind.Windows => await Task.Run(() => _windowsUpdate.Install(update.Id, progress)),
            ExtraKind.Store => await Task.Run(StoreApps.StartUpdate) ? new InstallResult(true) : InstallResult.Fail(Loc.T("err.store")),
            _ => await WingetClient.InstallAsync(update.Id, update.Kind == ExtraKind.App),
        };
    }, update.Name);

    private static async Task<InstallResult> RunInstallerAsync(
        string url, string publisher, string? sha256, string args, IProgress<InstallStep> progress, CancellationToken ct)
    {
        progress.Report(InstallStep.Download);
        var file = await Downloader.GetFileAsync(url, ct);
        try
        {
            progress.Report(InstallStep.Verify);
            if (!await Task.Run(() => Downloader.Verify(file, publisher, sha256), ct))
                return InstallResult.Fail(Loc.T("err.signature"));

            progress.Report(InstallStep.Install);
            var parts = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var (code, _) = file.EndsWith(".msi", StringComparison.Ordinal)
                ? await Shell.RunAsync(Shell.System32("msiexec.exe"), ["/i", file, "/qn", "/norestart", .. parts])
                : await Shell.RunAsync(file, parts);
            return code switch
            {
                0 or 1638 => new InstallResult(true),              // 1638 : version plus récente déjà présente
                1641 or 3010 => new InstallResult(true, true),     // redémarrage demandé
                _ => InstallResult.Fail($"{Loc.T("err.exit")} {code}"),
            };
        }
        finally { Downloader.Discard(file); }
    }

    private static async Task<InstallResult> Guard(Func<Task<InstallResult>> action, string what)
    {
        try
        {
            var result = await action();
            Log.Info($"Installation de {what} : {(result.Success ? "réussie" : result.Error)}");
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            Log.Error($"Installation de {what}", e);
            return InstallResult.Fail(e is COMException c ? $"Windows Update 0x{c.HResult:X8}" : e.Message);
        }
    }

    public Task<IReadOnlyList<DriverBackup>> GetBackupsAsync() => Task.Run(BackupService.GetAll);
    public Task<InstallResult> RestoreAsync(DriverBackup backup) => Guard(() => Task.Run(() => BackupService.Restore(backup)), backup.DeviceName);
    public Task DeleteBackupAsync(DriverBackup backup) => Task.Run(() => Directory.Delete(backup.Folder, true));

    public bool IsBoostActive => BoostManager.IsActive;
    public Task<IReadOnlyList<BoostService>> GetBoostServicesAsync() => Task.Run(BoostManager.GetServices);
    public Task<IReadOnlyList<RunningApp>> GetRunningAppsAsync() => Task.Run(BoostManager.GetApps);
    public Task<IReadOnlyList<string>> StartBoostAsync(IReadOnlyList<string> services, IReadOnlyList<int> processIds, bool highPerformance) =>
        BoostManager.StartAsync(services, processIds, highPerformance);
    public Task<IReadOnlyList<string>> StopBoostAsync() => BoostManager.StopAsync();

    public Task<IReadOnlyList<HardwareSection>> GetHardwareAsync() => Task.Run(_hardware.GetSections);
    public Task<LiveStats> GetLiveStatsAsync() => Task.Run(_hardware.GetLive);

    public async Task<string?> CheckAppUpdateAsync()
    {
        try
        {
            using var json = JsonDocument.Parse(await Downloader.GetTextAsync(AppInfo.LatestReleaseApi));
            var latest = json.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v');
            return DriverVersion.Compare(latest, AppInfo.Version) > 0 ? latest : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or OperationCanceledException)
        {
            Log.Error("Recherche d'une nouvelle version", e);
            return null;
        }
    }

    public void Reboot() => System.Diagnostics.Process.Start(Shell.System32("shutdown.exe"), "/r /t 5")?.Dispose();

    public void Dispose() => _hardware.Dispose();
}
