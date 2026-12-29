using System.Text.Json;

namespace PilotePlus.Services;

public sealed record IgnoredDriver(string Key, string Name);

public sealed class Settings
{
    public string Theme { get; set; } = "auto";
    public string Language { get; set; } = "auto";
    public bool CreateRestorePoint { get; set; } = true;
    public bool BackupDrivers { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool TrayExplained { get; set; }
    public bool RememberWindow { get; set; }
    public double[]? WindowBounds { get; set; }
    /// <summary>De 0 (opaque) à 40 %.</summary>
    public int Transparency { get; set; }
    public bool ScanAtLaunch { get; set; }
    public bool ScanComponents { get; set; } = true;
    public bool ScanApps { get; set; } = true;
    public bool ScanWindows { get; set; } = true;
    public bool WatchDevices { get; set; } = true;
    public bool StabilityFirst { get; set; }
    public bool WhqlOnly { get; set; }
    public bool SilentFullScreen { get; set; } = true;
    public List<string> SilentPrograms { get; set; } = [];
    /// <summary>never, daily, weekly ou monthly</summary>
    public string Schedule { get; set; } = "never";
    public DayOfWeek ScheduleDay { get; set; } = DayOfWeek.Saturday;
    public int ScheduleHour { get; set; } = 12;
    public bool BoostHighPerformance { get; set; } = true;
    /// <summary>Services que l'utilisateur garde actifs pendant le boost.</summary>
    public List<string> BoostKeep { get; set; } = ["Spooler"];
    public DateTime? LastScan { get; set; }
    public List<IgnoredDriver> Ignored { get; set; } = [];

    /// <summary>En démonstration, rien n'est lu ni écrit sur le disque.</summary>
    public static bool Persist { get; set; } = true;

    public static Settings Load()
    {
        try
        {
            if (Persist && File.Exists(AppPaths.Settings))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppPaths.Settings)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Error("Réglages illisibles", e); }
        return new();
    }

    public void Save()
    {
        if (!Persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.Settings)!);
            File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Enregistrement des réglages", e); }
    }
}
