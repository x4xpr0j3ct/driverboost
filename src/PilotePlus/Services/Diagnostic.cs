using System.Text;
using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>
/// Analyse sans interface qui n'installe rien : PilotePlus.exe --diagnostic rapport.txt
/// L'option --self-test modifie le PC (services, pilote, composant XNA) : elle est réservée aux machines de test.
/// </summary>
internal static class Diagnostic
{
    public static async Task RunAsync(string path, bool selfTest)
    {
        var text = new StringBuilder();
        var failures = 0;
        void Line(string s) => text.AppendLine(s);
        async Task Step(string name, Func<Task> action)
        {
            Line($"\n== {name}");
            try { await action(); }
            catch (Exception e) { failures++; Line("ECHEC " + e); }
        }

        Line($"PilotePlus {AppInfo.Version} — {Environment.OSVersion}");
        using var platform = new WindowsPlatform();
        ScanResult? scan = null;
        await Step("Analyse", async () =>
        {
            scan = await platform.ScanAsync(new ScanOptions(), new Progress<string>(), CancellationToken.None);
            Line($"Périphériques : {scan.Devices.Count}, avec pilote : {scan.Devices.Count(d => d.DriverVersion is not null)}, en erreur : {scan.Devices.Count(d => d.HasProblem)}");
            foreach (var w in scan.Warnings) Line("Avertissement : " + w);
            foreach (var m in scan.Drivers) Line($"{m.Rank} | {m.Device?.Name} | {m.Offer.Title} | {m.Offer.Version} | {m.Offer.Date}");
            foreach (var x in scan.Extras) Line($"{x.Kind} | {x.Name} | {x.Current} -> {x.Available} | conseillé : {x.Recommended}");
            Line($"{scan.Machine}");
            Line("Composants présents : " + string.Join(", ", scan.InstalledComponents.Select(c => c.Id)));
            Line("Composants absents : " + string.Join(", ", scan.MissingComponents.Select(c => c.Id)));
        });
        await Step("Matériel", async () =>
        {
            foreach (var s in await platform.GetHardwareAsync()) Line($"{s.TitleKey}: {string.Join(" ; ", s.Rows.Select(r => r.Value))}");
            Line((await platform.GetLiveStatsAsync()).ToString());
        });
        await Step("Boost", async () =>
        {
            foreach (var s in await platform.GetBoostServicesAsync()) Line(s.Name);
            Line($"{(await platform.GetRunningAppsAsync()).Count} applications");
        });
        await Step("Outils", async () =>
        {
            foreach (var g in await platform.Tools.GetGhostDevicesAsync()) Line($"débranché : {g.Name} ({g.ClassName})");
            foreach (var d in platform.Tools.GetDisplays()) Line(d.ToString());
            foreach (var c in await platform.Tools.AnalyzeCleanupAsync()) Line($"{c.Key} : {c.Files} fichiers, {c.Bytes} octets");
        });
        if (selfTest) await SelfTestAsync(platform, scan!, Step, Line);
        Line($"\n{failures} échec(s)");
        await File.WriteAllTextAsync(path, text.ToString());
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    private static async Task SelfTestAsync(WindowsPlatform platform, ScanResult scan, Func<string, Func<Task>, Task> step, Action<string> line)
    {
        static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        var none = new Progress<InstallStep>();

        foreach (var c in scan.Catalog.Components.Where(c => c.WingetId is null))
            await step("Téléchargement " + c.Id, async () =>
            {
                var file = await Downloader.GetFileAsync(c.Url!, CancellationToken.None);
                try
                {
                    line($"{Path.GetFileName(file)}, {new FileInfo(file).Length} octets, signé par {Downloader.Signer(file)}");
                    Check(Downloader.Verify(file, c.Publisher!, null), "signature refusée");
                    // Un seul octet modifié doit suffire à faire refuser le fichier.
                    await using (var f = new FileStream(file, FileMode.Open)) { f.Position = f.Length / 2; var b = f.ReadByte(); f.Position--; f.WriteByte((byte)(b ^ 0xFF)); }
                    Check(!Downloader.Verify(file, c.Publisher!, null), "fichier modifié accepté");
                }
                finally { Downloader.Discard(file); }
            });

        await step("Installation d'un composant", async () =>
        {
            var xna = scan.Catalog.Components.Single(c => c.Id == "xna40");
            var result = await platform.InstallComponentAsync(xna, none, CancellationToken.None);
            line(result.ToString());
            Check(result.Success, "échec");
            Check(Catalog.IsInstalled(xna, DeviceScanner.GetInstalledPrograms(), _ => false), "composant non détecté après installation");
        });

        await step("Sauvegarde et restauration d'un pilote", async () =>
        {
            var device = scan.Devices.FirstOrDefault(d => d is { IsThirdPartyDriver: true, HasProblem: false, HardwareIds.Count: > 0 } && d.ClassName != "Net");
            line(device is null ? "aucun pilote tiers sur ce PC" : $"{device.Name} {device.DriverVersion} {device.InfName}");
            if (device is null) return;
            await BackupService.BackupAsync(device);
            var backup = BackupService.GetAll()[0];
            line($"{backup.InfPath} : {Directory.GetFiles(backup.Folder, "*", SearchOption.AllDirectories).Length} fichiers");
            var result = await platform.RestoreAsync(backup);
            line(result.ToString());
            await platform.DeleteBackupAsync(backup);
            Check(result.Success, "restauration refusée");
        });

        await step("Boost", async () =>
        {
            var name = (await platform.GetBoostServicesAsync()).FirstOrDefault()?.Name;
            line(name ?? "aucun service facultatif actif");
            if (name is null) return;
            line("non modifiés : " + string.Join(", ", await platform.StartBoostAsync([name], [], true)));
            Check(platform.IsBoostActive && (await platform.GetBoostServicesAsync()).All(s => s.Name != name), "service toujours actif");
            Check((await platform.StopBoostAsync()).Count == 0, "remise en place incomplète");
            Check(!platform.IsBoostActive && (await platform.GetBoostServicesAsync()).Any(s => s.Name == name), "service non relancé");
        });

        foreach (var id in scan.Catalog.Components.Select(c => c.WingetId).OfType<string>().Concat((scan.Catalog.Brands ?? []).Select(b => b.WingetId)))
            await step("winget " + id, async () => Check(await WingetClient.ExistsAsync(id), "paquet introuvable"));

        await step("Installation avec winget", async () =>
        {
            var openal = scan.Catalog.Components.Single(c => c.Id == "openal");
            var result = await platform.InstallComponentAsync(openal, none, CancellationToken.None);
            line(result.ToString());
            Check(result.Success, "échec");
            Check(!(await platform.Tools.GetMissingComponentsAsync()).Any(c => c.Id == "openal"), "composant non détecté après installation");
        });

        foreach (var name in new[] { "GeForce RTX 3060", "GeForce RTX 4070 Laptop GPU", "GeForce RTX 5080" })
            await step("NVIDIA " + name, async () =>
            {
                var latest = await NvidiaSource.GetLatestAsync(name, CancellationToken.None);
                line(latest?.ToString() ?? File.ReadLines(AppPaths.LogFile).Last());
                Check(latest is not null, "aucun pilote trouvé");
                Check(NvidiaVersion.ToWindows(latest!.Value.Version, "32.0.15.7700") is not null, "version illisible");
                if (name != "GeForce RTX 3060") return;
                var file = await Downloader.GetFileAsync(latest.Value.Url, CancellationToken.None);
                try
                {
                    line($"{new FileInfo(file).Length} octets, signé par {Downloader.Signer(file)}");
                    Check(Downloader.Verify(file, "NVIDIA Corporation", null), "signature refusée");
                }
                finally { Downloader.Discard(file); }
            });

        await step("Pages des fabricants", async () =>
        {
            // Pour information : certains sites refusent les robots alors que la page s'ouvre dans un navigateur.
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), DefaultRequestHeaders = { { "User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)" } } };
            foreach (var m in scan.Catalog.Makers ?? [])
                try { using var r = await http.GetAsync(m.Url, HttpCompletionOption.ResponseHeadersRead); line($"{m.Name} : {(int)r.StatusCode} {r.RequestMessage?.RequestUri}"); }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { line($"{m.Name} : {e.Message}"); }
        });

        await step("Mise à jour de Windows", async () =>
        {
            // Defender : la plus petite mise à jour réelle, et sans redémarrage.
            var update = scan.Extras.FirstOrDefault(x => x.Kind == ExtraKind.Windows && x.Name.Contains("Defender", StringComparison.OrdinalIgnoreCase));
            line(update?.Name ?? "aucune mise à jour Defender proposée");
            if (update is null) return;
            var result = await platform.InstallExtraAsync(update, none);
            line(result.ToString());
            Check(result.Success, "échec");
        });

        await step("Nettoyage", async () =>
        {
            var old = DateTime.Now.AddDays(-3);
            string Make(string folder, string name)
            {
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, name);
                File.WriteAllText(file, "test");
                File.SetCreationTime(file, old);
                File.SetLastWriteTime(file, old);
                return file;
            }
            var temp = Path.Combine(Path.GetTempPath(), "PilotePlusTest");
            var outside = Path.Combine(AppPaths.Data, "test-lien");
            var (deleted, kept) = (Make(temp, "ancien.tmp"), Make(outside, "intouchable.txt"));
            var recent = Path.Combine(temp, "recent.tmp");
            await File.WriteAllTextAsync(recent, "test");
            // Une jonction placée dans Temp ne doit pas permettre d'effacer un fichier situé ailleurs.
            await Shell.RunAsync(Shell.System32("cmd.exe"), ["/c", "mklink", "/J", Path.Combine(temp, "lien"), outside]);
            Check(File.Exists(Path.Combine(temp, "lien", "intouchable.txt")), "jonction de test absente");
            line($"{await platform.Tools.CleanAsync(["temp", "wintemp", "reports"])} octets libérés");
            Check(!File.Exists(deleted), "ancien fichier toujours présent");
            Check(File.Exists(recent), "fichier récent effacé");
            Check(File.Exists(kept), "fichier effacé hors du dossier Temp");
            Directory.Delete(Path.Combine(temp, "lien"));
            Directory.Delete(temp, true);
            Directory.Delete(outside, true);
        });

        await step("Planificateur", async () =>
        {
            foreach (var f in new[] { "daily", "weekly", "monthly" })
                Check(await platform.Tools.SetScheduleAsync(f, DayOfWeek.Saturday, 12), f + " refusé");
            var query = await Shell.RunAsync(Shell.System32("schtasks.exe"), ["/query", "/tn", WindowsTools.TaskName, "/xml"]);
            Check(query.Output.Contains("--scheduled", StringComparison.Ordinal), "tâche absente");
            await platform.Tools.SetScheduleAsync("never", DayOfWeek.Saturday, 12);
            Check((await Shell.RunAsync(Shell.System32("schtasks.exe"), ["/query", "/tn", WindowsTools.TaskName])).ExitCode != 0, "tâche non supprimée");
        });

        await step("Appareils débranchés", async () =>
        {
            var ghosts = await platform.Tools.GetGhostDevicesAsync();
            if (ghosts.Count > 0) Show(await platform.Tools.RemoveGhostDevicesAsync(ghosts));
            line($"{ghosts.Count} avant, {(await platform.Tools.GetGhostDevicesAsync()).Count} après");
        });

        await step("Export, retrait et réinstallation d'un pilote", async () =>
        {
            var folder = Path.Combine(AppPaths.Data, "test-export");
            Directory.CreateDirectory(folder);
            var export = await platform.Tools.ExportDriversAsync(folder);
            Show(export);
            Check(export.Lines.All(l => l.Ok), "export refusé");
            string[] vital = ["Net", "SCSIAdapter", "HDC", "System", "DiskDrive", "Volume"];
            var device = scan.Devices.FirstOrDefault(d => d is { IsThirdPartyDriver: true, HasProblem: false } && !vital.Contains(d.ClassName, StringComparer.OrdinalIgnoreCase));
            line(device is null ? "aucun pilote retirable sans danger sur ce PC" : $"{device.Name} {device.InfName}");
            if (device is not null)
            {
                var removed = await platform.Tools.RemoveDriversAsync([device]);
                Show(removed);
                Check(removed.Lines.All(l => l.Ok), "retrait refusé");
                var back = await platform.Tools.InstallFromFolderAsync(folder);
                line($"{back.Lines.Count(l => l.Ok)} pilotes acceptés sur {back.Lines.Count}");
                var now = (await platform.Tools.GetDevicesAsync()).FirstOrDefault(d => d.DeviceId == device.DeviceId);
                Check(now?.DriverVersion == device.DriverVersion, "pilote non réinstallé : " + now?.DriverVersion);
            }
            Directory.Delete(folder, true);
        });

        // Un serveur n'a pas de carte son, et le Store peut manquer : ces résultats sont seulement notés.
        await step("Son", async () => Show(await platform.Tools.FixSoundAsync()));
        await step("Microsoft Store", async () => line($"demande acceptée : {await Task.Run(StoreApps.StartUpdate)}"));
        await step("Réseau", async () =>
        {
            Show(await platform.Tools.FixNetworkAsync());
            await Task.Delay(5000);
            await Downloader.GetFileAsync("https://aka.ms/vs/17/release/vc_redist.x64.exe", CancellationToken.None); // la connexion doit être revenue
        });

        void Show(ToolReport report) { foreach (var l in report.Lines) line($"{(l.Ok ? "ok" : "non")} : {l.Text}"); }

        await step("Point de restauration", async () => line($"créé : {await platform.CreateRestorePointAsync("PilotePlus test")}"));
    }
}
