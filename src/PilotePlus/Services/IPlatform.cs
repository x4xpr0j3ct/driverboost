using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Ce que l'utilisateur veut inclure dans l'analyse.</summary>
public sealed record ScanOptions(bool Components = true, bool Apps = true, bool Windows = true, bool WhqlOnly = false);

public enum ExtraKind { App, Brand, Windows, Store }

/// <summary>Mise à jour qui n'est pas un pilote : logiciel, correctif Windows, Microsoft Store.</summary>
public sealed record ExtraUpdate(string Id, ExtraKind Kind, string Name, string? Current, string? Available, bool Recommended);

/// <summary>Modèle du PC et version du BIOS, avec la page d'assistance du fabricant si elle est connue.</summary>
public sealed record MachineInfo(string Maker, string Model, string BiosVersion, DateOnly? BiosDate, CatalogMaker? Support);

/// <param name="Warnings">Clés de traduction des sources qui n'ont pas répondu.</param>
public sealed record ScanResult(
    IReadOnlyList<Device> Devices,
    IReadOnlyList<DriverMatch> Drivers,
    IReadOnlyList<CatalogComponent> MissingComponents,
    IReadOnlyList<CatalogComponent> InstalledComponents,
    IReadOnlyList<ExtraUpdate> Extras,
    MachineInfo? Machine,
    Catalog Catalog,
    IReadOnlyList<string> Warnings);

public enum InstallStep { Backup, Download, Verify, Install }

public sealed record InstallResult(bool Success, bool RebootRequired = false, string? Error = null)
{
    public static InstallResult Fail(string error) => new(false, false, error);
}

/// <summary>Copie d'un ancien pilote, gardée pour pouvoir revenir en arrière.</summary>
public sealed record DriverBackup(
    string Folder, DateTime Created, string DeviceName, string ClassName,
    string? Version, DateOnly? Date, string[] HardwareIds, string InfPath);

public sealed record BoostService(string Name, string DisplayName, bool IsRunning);
public sealed record RunningApp(int ProcessId, string Name, string Title, long MemoryBytes);
public sealed record HardwareSection(string TitleKey, string Icon, IReadOnlyList<(string LabelKey, string Value)> Rows);
public sealed record LiveStats(double? CpuLoad, double? CpuTemp, double? GpuLoad, double? GpuTemp, double MemoryUsedGb, double MemoryTotalGb);

/// <summary>Tout ce qui touche à Windows. Le mode démonstration en fournit une version factice.</summary>
public interface IPlatform : IDisposable
{
    bool IsDemo { get; }
    ITools Tools { get; }
    Task<ScanResult> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct);

    Task<bool> CreateRestorePointAsync(string description);
    Task<InstallResult> InstallDriverAsync(DriverMatch match, bool backup, IProgress<InstallStep> progress, CancellationToken ct);
    Task<InstallResult> InstallComponentAsync(CatalogComponent component, IProgress<InstallStep> progress, CancellationToken ct);
    Task<InstallResult> InstallExtraAsync(ExtraUpdate update, IProgress<InstallStep> progress);

    Task<IReadOnlyList<DriverBackup>> GetBackupsAsync();
    Task<InstallResult> RestoreAsync(DriverBackup backup);
    Task DeleteBackupAsync(DriverBackup backup);

    bool IsBoostActive { get; }
    Task<IReadOnlyList<BoostService>> GetBoostServicesAsync();
    Task<IReadOnlyList<RunningApp>> GetRunningAppsAsync();
    /// <returns>Noms des éléments qui n'ont pas pu être arrêtés.</returns>
    Task<IReadOnlyList<string>> StartBoostAsync(IReadOnlyList<string> services, IReadOnlyList<int> processIds, bool highPerformance);
    Task<IReadOnlyList<string>> StopBoostAsync();

    Task<IReadOnlyList<HardwareSection>> GetHardwareAsync();
    Task<LiveStats> GetLiveStatsAsync();

    /// <returns>Numéro de la nouvelle version, ou null si le programme est à jour.</returns>
    Task<string?> CheckAppUpdateAsync();
    void Reboot();
}
