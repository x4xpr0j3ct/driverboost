using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Pilotes signés proposés par Windows Update, via l'API WUA de Windows.</summary>
internal sealed class WindowsUpdateSource
{
    // Objets COM gardés entre la recherche et l'installation.
    private readonly Dictionary<string, dynamic> _updates = [];

    private static dynamic Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true)!)!;

    private const string Upgrades = "3689bdc8-b205-4af4-8d4a-a63924c5e9d5";

    public void Clear() => _updates.Clear();

    private static dynamic Find(string criteria)
    {
        dynamic session = Create("Microsoft.Update.Session");
        session.ClientApplicationID = "PilotePlus";
        dynamic searcher = session.CreateUpdateSearcher();
        searcher.ServerSelection = 2; // Windows Update public
        return searcher.Search(criteria).Updates;
    }

    /// <summary>Correctifs de Windows, de Defender et des autres produits Microsoft.</summary>
    public IReadOnlyList<ExtraUpdate> SearchWindows()
    {
        dynamic updates = Find("IsInstalled=0 and IsHidden=0 and Type='Software'");
        var list = new List<ExtraUpdate>();
        for (var i = 0; i < (int)updates.Count; i++)
        {
            dynamic u = updates[i];
            if ((bool)u.InstallationBehavior.CanRequestUserInput) continue; // demanderait des réponses à l'écran
            string id = u.Identity.UpdateID;
            _updates[id] = u;
            // Les aperçus facultatifs (BrowseOnly) et les nouvelles versions de Windows sont affichés, mais pas cochés.
            var recommended = !(bool)u.BrowseOnly;
            for (var c = 0; c < (int)u.Categories.Count; c++) recommended &= (string)u.Categories.Item(c).CategoryID != Upgrades;
            list.Add(new ExtraUpdate(id, ExtraKind.Windows, (string)u.Title, null, ((DateTime)u.LastDeploymentChangeTime).ToString("d", Loc.Culture), recommended));
        }
        return list;
    }

    public IReadOnlyList<DriverOffer> SearchDrivers()
    {
        dynamic updates = Find("IsInstalled=0 and IsHidden=0 and Type='Driver'");
        var offers = new List<DriverOffer>();
        for (var i = 0; i < (int)updates.Count; i++)
        {
            dynamic u = updates[i];
            string id = u.Identity.UpdateID;
            string title = u.Title;
            _updates[id] = u;
            offers.Add(new DriverOffer(
                id, OfferSource.WindowsUpdate, title, (string?)u.DriverClass ?? "",
                (string?)u.DriverProvider ?? (string?)u.DriverManufacturer ?? "",
                DriverVersion.FromTitle(title), DateOnly.FromDateTime((DateTime)u.DriverVerDate),
                [(string?)u.DriverHardwareID ?? ""], (long)(decimal)u.MaxDownloadSize));
        }
        return offers;
    }

    public InstallResult Install(string offerId, IProgress<InstallStep> progress)
    {
        if (!_updates.TryGetValue(offerId, out var update)) return InstallResult.Fail("scan expired");
        dynamic session = Create("Microsoft.Update.Session");
        session.ClientApplicationID = "PilotePlus";
        dynamic list = Create("Microsoft.Update.UpdateColl");
        if (!(bool)update.EulaAccepted) update.AcceptEula();
        list.Add(update);

        if (!(bool)update.IsDownloaded)
        {
            progress.Report(InstallStep.Download);
            dynamic downloader = session.CreateUpdateDownloader();
            downloader.Updates = list;
            dynamic downloaded = downloader.Download();
            if ((int)downloaded.ResultCode is not (2 or 3))
                return InstallResult.Fail($"Windows Update 0x{(int)downloaded.GetUpdateResult(0).HResult:X8}");
        }

        progress.Report(InstallStep.Install);
        dynamic installer = session.CreateUpdateInstaller();
        installer.Updates = list;
        dynamic installed = installer.Install();
        return (int)installed.ResultCode is 2 or 3
            ? new InstallResult(true, (bool)installed.RebootRequired)
            : InstallResult.Fail($"Windows Update 0x{(int)installed.GetUpdateResult(0).HResult:X8}");
    }
}
