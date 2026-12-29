using System.Diagnostics;
using System.Text;

namespace PilotePlus.Services;

public static class Shell
{
    public static string System32(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    /// <summary>Lance un programme sans fenêtre et attend la fin.</summary>
    public static async Task<(int ExitCode, string Output)> RunAsync(string exe, IEnumerable<string> args, CancellationToken ct = default)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info) ?? throw new InvalidOperationException(exe);
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { p.Kill(entireProcessTree: true); throw; }
        var output = (await stdout + await stderr).Trim();
        Log.Info($"{Path.GetFileName(exe)} {string.Join(' ', info.ArgumentList)} -> {p.ExitCode}");
        return (p.ExitCode, output);
    }

    /// <summary>Ouvre une page web officielle dans le navigateur.</summary>
    public static void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps) OpenUnelevated(u.AbsoluteUri);
    }

    /// <summary>
    /// Passe par l'Explorateur : le navigateur ou l'éditeur s'ouvre ainsi avec les droits normaux
    /// de l'utilisateur, et non avec les droits administrateur de PilotePlus.
    /// </summary>
    public static void OpenUnelevated(string target)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { target } })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { Log.Error("Ouverture de " + target, e); }
    }
}
