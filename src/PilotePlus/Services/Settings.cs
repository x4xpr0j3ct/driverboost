using System.Text.Json;

namespace PilotePlus.Services;

public sealed record IgnoredDriver(string Key, string Name);

public sealed class Settings
{
    public string Theme { get; set; } = "auto";
    public string Language { get; set; } = "auto";
    public bool CreateRestorePoint { get; set; } = true;
    public bool BackupDrivers { get; set; } = true;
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
