using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Pilotes signés proposés par Windows Update, via l'API WUA de Windows.</summary>
internal sealed class WindowsUpdateSource
{
    // Objets COM gardés entre la recherche et l'installation.
    private readonly Dictionary<string, dynamic> _updates = [];

    private static dynamic Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true)!)!;

    public IReadOnlyList<DriverOffer> Search()
    {
        _updates.Clear();
        dynamic session = Create("Microsoft.Update.Session");
        session.ClientApplicationID = "PilotePlus";
        dynamic searcher = session.CreateUpdateSearcher();
        searcher.ServerSelection = 2; // Windows Update public
        dynamic updates = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'").Updates;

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
