using System.Security.AccessControl;
using System.Security.Principal;

namespace PilotePlus.Services;

public static class AppPaths
{
    public static string Data { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PilotePlus");
    public static string Backups { get; } = Path.Combine(Data, "Backups");
    public static string Downloads { get; } = Path.Combine(Data, "Downloads");
    public static string BoostState { get; } = Path.Combine(Data, "boost.json");
    public static string LogFile { get; } = Path.Combine(Data, "PilotePlus.log");
    public static string Settings { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PilotePlus", "settings.json");

    /// <summary>
    /// Réserve l'écriture aux administrateurs. Sans cela, un programme sans privilèges pourrait
    /// remplacer un fichier téléchargé entre sa vérification et son lancement.
    /// </summary>
    public static void Prepare()
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var security = new DirectorySecurity();
        security.SetOwner(admins);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        void Allow(IdentityReference who, FileSystemRights rights) => security.AddAccessRule(new FileSystemAccessRule(
            who, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        Allow(admins, FileSystemRights.FullControl);
        Allow(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl);
        Allow(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute);

        foreach (var path in new[] { Data, Backups, Downloads })
        {
            var dir = new DirectoryInfo(path);
            // Un lien posé à l'avance détournerait nos fichiers ailleurs.
            if (dir.Exists && dir.LinkTarget is not null) dir.Delete();
            dir.Create();
            dir.SetAccessControl(security);
        }
    }
}

public static class Log
{
    private static readonly Lock Gate = new();

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(string message, Exception? e = null) => Write("ERROR", e is null ? message : $"{message} : {e}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var file = new FileInfo(AppPaths.LogFile);
                if (file is { Exists: true, Length: > 2_000_000 }) file.MoveTo(AppPaths.LogFile + ".old", true);
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* le journal ne doit jamais bloquer le programme */ }
    }
}
