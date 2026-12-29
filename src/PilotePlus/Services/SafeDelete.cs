using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PilotePlus.Services;

/// <summary>
/// Efface des fichiers dans un dossier ouvert à tous (Temp). PilotePlus étant administrateur, un lien placé là
/// pourrait lui faire effacer un fichier ailleurs : on vérifie donc l'emplacement réel du fichier ouvert, puis on efface
/// ce fichier précis, et non un chemin qui aurait pu changer entre-temps.
/// </summary>
internal static partial class SafeDelete
{
    private const uint Delete = 0x00010000, ReadAttributes = 0x80, ShareAll = 7, OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;

    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
    };

    /// <summary>Fichiers non modifiés depuis 24 h : les plus récents servent peut-être encore.</summary>
    public static IEnumerable<FileInfo> OldFiles(string root) => !Directory.Exists(root) ? [] :
        new DirectoryInfo(root).EnumerateFiles("*", Options).Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1) && f.CreationTimeUtc < DateTime.UtcNow.AddDays(-1));

    public static long CleanFolder(string root)
    {
        if (!Directory.Exists(root)) return 0;
        string realRoot;
        using (var handle = Open(root, ReadAttributes))
        {
            if (handle.IsInvalid) return 0;
            realRoot = RealPath(handle).TrimEnd('\\') + "\\";
        }

        long freed = 0;
        foreach (var file in OldFiles(root).ToList())
        {
            var size = file.Length;
            if (DeleteInside(file.FullName, realRoot)) freed += size;
        }
        // Du plus profond au moins profond ; Windows refuse d'effacer un dossier qui n'est pas vide.
        foreach (var folder in new DirectoryInfo(root).EnumerateDirectories("*", Options)
                     .Where(d => d.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)).OrderByDescending(d => d.FullName.Length).ToList())
            DeleteInside(folder.FullName, realRoot);
        return freed;
    }

    private static bool DeleteInside(string path, string realRoot)
    {
        using var handle = Open(path, Delete | ReadAttributes);
        if (handle.IsInvalid) return false; // fichier en cours d'utilisation
        if (!RealPath(handle).StartsWith(realRoot, StringComparison.OrdinalIgnoreCase)) return false;
        byte delete = 1;
        return SetFileInformationByHandle(handle, 4 /* FileDispositionInfo */, in delete, 1);
    }

    private static SafeFileHandle Open(string path, uint access) =>
        CreateFile(@"\\?\" + path.TrimEnd('\\'), access, ShareAll, IntPtr.Zero, OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero);

    private static string RealPath(SafeFileHandle handle)
    {
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length) throw new Win32Exception(Marshal.GetLastPInvokeError());
        return new string(buffer, 0, (int)length);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint size, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int kind, in byte info, uint size);
}
