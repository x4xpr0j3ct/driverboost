namespace PilotePlus.Core;

/// <summary>Périphérique présent sur le PC, avec son pilote actuel.</summary>
public sealed record Device(
    string DeviceId,
    string Name,
    string ClassName,
    string Manufacturer,
    string? DriverVersion,
    DateOnly? DriverDate,
    string? InfName,
    IReadOnlyList<string> HardwareIds,
    int ErrorCode = 0)
{
    /// <summary>Code 22 = désactivé volontairement par l'utilisateur : ce n'est pas une panne.</summary>
    public bool HasProblem => ErrorCode is not (0 or 22);

    /// <summary>Les pilotes ajoutés à Windows s'appellent oemNN.inf ; les autres sont fournis avec Windows.</summary>
    public bool IsThirdPartyDriver => InfName?.StartsWith("oem", StringComparison.OrdinalIgnoreCase) == true;
}

public enum OfferSource { WindowsUpdate, Catalog }

/// <summary>Pilote proposé par une source en ligne.</summary>
public sealed record DriverOffer(
    string Id,
    OfferSource Source,
    string Title,
    string ClassName,
    string Provider,
    string? Version,
    DateOnly? Date,
    IReadOnlyList<string> HardwareIds,
    long SizeBytes = 0,
    CatalogDriver? Entry = null);

public enum OfferRank
{
    /// <summary>Le périphérique n'a aucun pilote qui fonctionne.</summary>
    Missing,
    Newer,
    /// <summary>Impossible à comparer (extension, micrologiciel, périphérique inconnu).</summary>
    Unknown,
    /// <summary>La source propose une version plus ancienne que celle installée.</summary>
    Older,
}

public sealed record DriverMatch(Device? Device, DriverOffer Offer, OfferRank Rank);
