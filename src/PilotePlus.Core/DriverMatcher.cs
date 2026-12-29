namespace PilotePlus.Core;

/// <summary>Associe les pilotes proposés aux périphériques du PC.</summary>
public static class DriverMatcher
{
    // Ces paquets complètent un pilote : leur version ne se compare pas à celle du pilote principal.
    private static readonly HashSet<string> SideClasses =
        new(StringComparer.OrdinalIgnoreCase) { "Extension", "SoftwareComponent", "Firmware" };

    public static IReadOnlyList<DriverMatch> Match(IEnumerable<Device> devices, IEnumerable<DriverOffer> offers)
    {
        var byId = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
        // Un périphérique en panne passe devant ses jumeaux qui fonctionnent.
        foreach (var d in devices.OrderByDescending(d => d.HasProblem))
            foreach (var id in d.HardwareIds)
                byId.TryAdd(id, d);

        var matches = new List<DriverMatch>();
        foreach (var offer in offers)
        {
            var device = offer.HardwareIds
                .Select(id => byId.GetValueOrDefault(id))
                .FirstOrDefault(d => d is not null);

            // Le catalogue couvre tous les PC : sans périphérique correspondant, il ne nous concerne pas.
            // Windows Update, lui, ne renvoie que ce qui s'applique à cette machine.
            if (device is null && offer.Source == OfferSource.Catalog) continue;
            matches.Add(new DriverMatch(device, offer, Rank(device, offer)));
        }

        return matches
            .GroupBy(m => m.Device is null
                ? "offer:" + m.Offer.Id
                : m.Device.DeviceId + "|" + (SideClasses.Contains(m.Offer.ClassName) ? m.Offer.ClassName + m.Offer.Title : ""),
                StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Aggregate((best, m) => CompareOffers(m.Offer, best.Offer) > 0 ? m : best))
            .OrderBy(m => m.Rank)
            .ThenBy(m => m.Device?.Name ?? m.Offer.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static OfferRank Rank(Device? device, DriverOffer offer)
    {
        if (device is null || SideClasses.Contains(offer.ClassName)) return OfferRank.Unknown;
        if (device.HasProblem || device.DriverVersion is null) return OfferRank.Missing;
        return Compare(offer.Date, offer.Version, device.DriverDate, device.DriverVersion) switch
        {
            null => OfferRank.Unknown,
            > 0 => OfferRank.Newer,
            _ => OfferRank.Older,
        };
    }

    /// <summary>Vrai si le pilote mérite d'être proposé d'office, faux s'il doit rester facultatif.</summary>
    /// <param name="stabilityFirst">Laisse 30 jours aux nouvelles versions pour faire leurs preuves.</param>
    public static bool IsRecommended(DriverMatch match, bool stabilityFirst, DateOnly today) => match.Rank switch
    {
        OfferRank.Missing => true, // un pilote récent vaut mieux qu'aucun pilote
        OfferRank.Newer => !stabilityFirst || match.Offer.Date is not { } date || date <= today.AddDays(-30),
        _ => false,
    };

    // Même règle que Windows : la date d'abord, la version ensuite.
    private static int? Compare(DateOnly? dateA, string? versionA, DateOnly? dateB, string? versionB)
    {
        if (dateA is { } a && dateB is { } b && a != b) return a.CompareTo(b);
        return DriverVersion.Compare(versionA, versionB);
    }

    private static int CompareOffers(DriverOffer a, DriverOffer b) =>
        Compare(a.Date, a.Version, b.Date, b.Version) ?? 0;
}
