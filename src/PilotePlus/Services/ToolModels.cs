using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Résultat d'une étape de réparation, déjà traduit.</summary>
public sealed record ToolLine(string Text, bool Ok);
public sealed record ToolReport(IReadOnlyList<ToolLine> Lines, bool RebootRequired = false);

/// <summary>Périphérique débranché dont Windows garde la trace.</summary>
public sealed record GhostDevice(string InstanceId, string Name, string ClassName);
public sealed record DisplayState(string Device, string Name, int Width, int Height, int BestWidth, int BestHeight, int BestFrequency)
{
    public bool IsWrong => Width != BestWidth || Height != BestHeight;
}
public sealed record CleanupItem(string Key, long Bytes, int Files);

/// <summary>Outils de réparation. Chacun est lancé par l'utilisateur, jamais tout seul.</summary>
public interface ITools
{
    Task<ToolReport> FixSoundAsync();
    Task<ToolReport> FixNetworkAsync();
    Task<IReadOnlyList<Device>> GetDevicesAsync();
    Task<ToolReport> FixDevicesAsync(IReadOnlyList<Device> devices);
    Task<IReadOnlyList<GhostDevice>> GetGhostDevicesAsync();
    Task<ToolReport> RemoveGhostDevicesAsync(IReadOnlyList<GhostDevice> devices);
    Task<ToolReport> RemoveDriversAsync(IReadOnlyList<Device> devices);
    Task<IReadOnlyList<CatalogComponent>> GetMissingComponentsAsync();
    Task<ToolReport> InstallFromFolderAsync(string folder);
    Task<ToolReport> ExportDriversAsync(string folder);

    IReadOnlyList<DisplayState> GetDisplays();
    /// <summary>Essaie la meilleure définition sans l'enregistrer.</summary>
    bool TryBestResolution(DisplayState display);
    void KeepResolution(DisplayState display);
    void RevertResolution();

    Task<IReadOnlyList<CleanupItem>> AnalyzeCleanupAsync();
    /// <returns>Nombre d'octets libérés.</returns>
    Task<long> CleanAsync(IReadOnlyList<string> keys);
    void OpenScreenRecorder();

    /// <summary>Faux pour la version portable : une tâche administrateur ne doit pas pointer vers un dossier modifiable par tous.</summary>
    bool CanSchedule { get; }
    Task<bool> SetScheduleAsync(string frequency, DayOfWeek day, int hour);
}
