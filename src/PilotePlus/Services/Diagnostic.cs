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
            scan = await platform.ScanAsync(new Progress<string>(), CancellationToken.None);
            Line($"Périphériques : {scan.Devices.Count}, avec pilote : {scan.Devices.Count(d => d.DriverVersion is not null)}, en erreur : {scan.Devices.Count(d => d.HasProblem)}");
            foreach (var w in scan.Warnings) Line("Avertissement : " + w);
            foreach (var m in scan.Drivers) Line($"{m.Rank} | {m.Device?.Name} | {m.Offer.Title} | {m.Offer.Version} | {m.Offer.Date}");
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
        if (selfTest) await SelfTestAsync(platform, scan!, Step, Line);
        Line($"\n{failures} échec(s)");
        await File.WriteAllTextAsync(path, text.ToString());
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    private static async Task SelfTestAsync(WindowsPlatform platform, ScanResult scan, Func<string, Func<Task>, Task> step, Action<string> line)
    {
        static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        var none = new Progress<InstallStep>();

        foreach (var c in scan.Catalog.Components)
            await step("Téléchargement " + c.Id, async () =>
            {
                var file = await Downloader.GetFileAsync(c.Url, CancellationToken.None);
                try
                {
                    line($"{Path.GetFileName(file)}, {new FileInfo(file).Length} octets, signé par {Downloader.Signer(file)}");
                    Check(Downloader.Verify(file, c.Publisher, null), "signature refusée");
                    // Un seul octet modifié doit suffire à faire refuser le fichier.
                    await using (var f = new FileStream(file, FileMode.Open)) { f.Position = f.Length / 2; var b = f.ReadByte(); f.Position--; f.WriteByte((byte)(b ^ 0xFF)); }
                    Check(!Downloader.Verify(file, c.Publisher, null), "fichier modifié accepté");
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

        await step("Point de restauration", async () => line($"créé : {await platform.CreateRestorePointAsync("PilotePlus test")}"));
    }
}
