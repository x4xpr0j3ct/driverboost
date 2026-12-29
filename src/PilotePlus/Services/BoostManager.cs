using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PilotePlus.Services;

/// <summary>Met en pause des services facultatifs pendant le jeu, puis les relance.</summary>
internal static partial class BoostManager
{
    // Liste fermée : aucun de ces services n'est nécessaire à la sécurité, au réseau ou au son.
    private static readonly string[] Allowed = ["SysMain", "WSearch", "DiagTrack", "MapsBroker", "Spooler", "Fax"];
    private const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    private sealed record State(string[] StoppedServices, string? PowerPlan);

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase)]
    private static partial Regex GuidPattern();

    // L'état est sur le disque : on peut tout remettre en place même après un plantage.
    public static bool IsActive => File.Exists(AppPaths.BoostState);

    public static IReadOnlyList<BoostService> GetServices()
    {
        var all = ServiceController.GetServices();
        try
        {
            return [.. all.Where(s => Allowed.Contains(s.ServiceName, StringComparer.OrdinalIgnoreCase) && s.Status == ServiceControllerStatus.Running)
                .Select(s => new BoostService(s.ServiceName, s.DisplayName, true))
                .OrderBy(s => Array.FindIndex(Allowed, a => a.Equals(s.Name, StringComparison.OrdinalIgnoreCase)))];
        }
        finally { foreach (var s in all) s.Dispose(); }
    }

    public static IReadOnlyList<RunningApp> GetApps()
    {
        var apps = new List<RunningApp>();
        using var self = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (p.Id == self.Id || p.SessionId != self.SessionId || p.MainWindowHandle == IntPtr.Zero || p.MainWindowTitle.Length == 0) continue;
                    if (p.ProcessName.ToLowerInvariant() is "explorer" or "applicationframehost" or "textinputhost" or "systemsettings" or "shellexperiencehost") continue;
                    apps.Add(new RunningApp(p.Id, p.ProcessName, p.MainWindowTitle, p.WorkingSet64));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { /* processus fermé entre-temps ou protégé */ }
            }
        return [.. apps.OrderByDescending(a => a.MemoryBytes)];
    }

    public static async Task<IReadOnlyList<string>> StartAsync(IReadOnlyList<string> services, IReadOnlyList<int> processIds, bool highPerformance)
    {
        var failed = new List<string>();
        string? plan = null;
        if (highPerformance)
        {
            var (_, output) = await Shell.RunAsync(Shell.System32("powercfg.exe"), ["/getactivescheme"]);
            plan = GuidPattern().Match(output) is { Success: true } m ? m.Value : null;
        }

        var targets = services.Where(s => Allowed.Contains(s, StringComparer.OrdinalIgnoreCase)).ToArray();
        // Écrit avant d'agir : si le programme s'arrête en route, rien n'est oublié.
        await File.WriteAllTextAsync(AppPaths.BoostState, JsonSerializer.Serialize(new State(targets, plan)));

        if (plan is not null)
        {
            var (code, _) = await Shell.RunAsync(Shell.System32("powercfg.exe"), ["/setactive", HighPerformance]);
            if (code != 0) failed.Add(Loc.T("boost.power")); // absent de certains portables
        }
        foreach (var name in targets)
            if (!await Task.Run(() => SetRunning(name, false))) failed.Add(name);
        foreach (var id in processIds)
        {
            try
            {
                using var p = Process.GetProcessById(id);
                // Fermeture normale : l'application peut proposer d'enregistrer le travail en cours.
                if (!p.CloseMainWindow()) failed.Add(p.ProcessName);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { /* déjà fermée */ }
        }
        return failed;
    }

    public static async Task<IReadOnlyList<string>> StopAsync()
    {
        if (!IsActive) return [];
        var failed = new List<string>();
        State? state = null;
        try { state = JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(AppPaths.BoostState)); }
        catch (JsonException e) { Log.Error("État du boost illisible", e); }

        if (state?.PowerPlan is { } plan && Guid.TryParse(plan, out var guid))
        {
            var (code, _) = await Shell.RunAsync(Shell.System32("powercfg.exe"), ["/setactive", guid.ToString()]);
            if (code != 0) failed.Add(Loc.T("boost.power"));
        }
        foreach (var name in (state?.StoppedServices ?? Allowed).Where(s => Allowed.Contains(s, StringComparer.OrdinalIgnoreCase)))
            if (!await Task.Run(() => SetRunning(name, true))) failed.Add(name);
        File.Delete(AppPaths.BoostState);
        return failed;
    }

    private static bool SetRunning(string name, bool run)
    {
        try
        {
            using var s = new ServiceController(name);
            var wanted = run ? ServiceControllerStatus.Running : ServiceControllerStatus.Stopped;
            if (s.Status == wanted) return true;
            if (run) s.Start(); else s.Stop();
            s.WaitForStatus(wanted, TimeSpan.FromSeconds(15));
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException)
        {
            Log.Error($"Service {name}", e);
            return false;
        }
    }
}
