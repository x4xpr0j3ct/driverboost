using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Mises à jour de logiciels avec winget, le gestionnaire de paquets officiel de Microsoft.</summary>
internal static class WingetClient
{
    private static readonly string[] Quiet = ["--accept-source-agreements", "--disable-interactivity"];

    /// <summary>
    /// Cherche winget dans Program Files. Le raccourci du dossier de l'utilisateur est évité : n'importe quel programme
    /// pourrait le remplacer, et PilotePlus le lancerait alors avec les droits administrateur.
    /// </summary>
    private static string? Find()
    {
        try
        {
            return new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"))
                .EnumerateDirectories("Microsoft.DesktopAppInstaller_*_x64__8wekyb3d8bbwe")
                .OrderByDescending(d => Version.TryParse(d.Name.Split('_')[1], out var v) ? v : new Version(0, 0))
                .Select(d => Path.Combine(d.FullName, "winget.exe")).FirstOrDefault(File.Exists);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Recherche de winget", e); return null; }
    }

    public static async Task<IReadOnlyList<ExtraUpdate>> GetUpgradesAsync(CancellationToken ct)
    {
        var exe = Find() ?? throw new FileNotFoundException("winget");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var (_, output) = await Shell.RunAsync(exe, ["upgrade", "--source", "winget", .. Quiet], timeout.Token);
        return [.. WingetTable.Parse(output).Select(u => new ExtraUpdate(u.Id, ExtraKind.App, u.Name, u.Current, u.Available, true))];
    }

    public static async Task<InstallResult> InstallAsync(string id, bool upgrade)
    {
        if (!WingetTable.IsValidId(id)) return InstallResult.Fail(id);
        if (Find() is not { } exe) return InstallResult.Fail(Loc.T("err.winget"));
        var (code, output) = await Shell.RunAsync(exe,
            [upgrade ? "upgrade" : "install", "--id", id, "--exact", "--source", "winget", "--silent", "--accept-package-agreements", .. Quiet]);
        switch ((uint)code)
        {
            case 0: return new InstallResult(true);
            case 0x8A150109 or 0x8A15010A: return new InstallResult(true, true); // redémarrage nécessaire
            case 0x8A15002B: return new InstallResult(true);                     // déjà à jour
            case 0x8A150102 or 0x8A150066 or 0x8A150101: return InstallResult.Fail(Loc.T("err.inuse"));
            default:
                Log.Error($"winget {id} : {output}");
                return InstallResult.Fail($"winget 0x{(uint)code:X8}");
        }
    }

    /// <summary>Vrai si le paquet existe dans le dépôt winget.</summary>
    public static async Task<bool> ExistsAsync(string id) =>
        Find() is { } exe && (await Shell.RunAsync(exe, ["show", "--id", id, "--exact", "--source", "winget", .. Quiet])).ExitCode == 0;
}
