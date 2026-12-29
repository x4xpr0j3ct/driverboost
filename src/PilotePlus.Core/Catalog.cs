using System.Text.Json;
using System.Text.RegularExpressions;

namespace PilotePlus.Core;

public sealed record CatalogVendor(string Name, string[] Match, string Url);

/// <summary>Logiciel officiel d'une marque de souris, claviers ou casques. C'est lui qui met à jour l'appareil.</summary>
public sealed record CatalogBrand(string Name, string[] Match, string WingetId, string DetectName);

/// <summary>Page d'assistance d'un fabricant de PC ou de cartes mères.</summary>
public sealed record CatalogMaker(string Name, string[] Match, string Url);

/// <summary>Composant nécessaire à certains jeux (Visual C++, DirectX, XNA).</summary>
public sealed record CatalogComponent(
    string Id, string Name, string Version, string? Url = null, string? Publisher = null,
    string SilentArgs = "", string? DetectName = null, string? DetectFile = null, string? WingetId = null);

/// <summary>Pilote publié par un fabricant, sous forme d'installateur signé.</summary>
public sealed record CatalogDriver(
    string Id, string Name, string ClassName, string Provider, string Version, DateOnly Date,
    string[] HardwareIds, string Url, string Publisher, string? Sha256, string SilentArgs = "");

public sealed record Catalog(
    int Schema, DateOnly Updated,
    CatalogVendor[] Vendors, CatalogComponent[] Components, CatalogDriver[] Drivers,
    CatalogBrand[]? Brands = null, CatalogMaker[]? Makers = null)
{
    public const int SupportedSchema = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Lit un catalogue et écarte les entrées qui ne respectent pas les règles de sécurité.</summary>
    public static Catalog Parse(string json)
    {
        var c = JsonSerializer.Deserialize<Catalog>(json, Options) ?? throw new JsonException("Catalogue vide.");
        if (c.Schema != SupportedSchema) throw new JsonException($"Version de catalogue non prise en charge : {c.Schema}.");
        return c with
        {
            Vendors = [.. (c.Vendors ?? []).Where(v => v is { Match: not null, Name: not null } && DownloadPolicy.IsAllowedUrl(v.Url))],
            Components = [.. (c.Components ?? []).Where(IsValid)],
            Drivers = [.. (c.Drivers ?? []).Where(IsValid)],
            Brands = [.. (c.Brands ?? []).Where(b => b is { Name: not null, Match: not null, DetectName: not null } && WingetTable.IsValidId(b.WingetId))],
            Makers = [.. (c.Makers ?? []).Where(m => m is { Name: not null, Match: not null } && DownloadPolicy.IsAllowedUrl(m.Url))],
        };
    }

    private static bool IsValid(CatalogComponent c) =>
        c is { Id.Length: > 0, Name.Length: > 0, Version: not null }
        && (c.DetectName is not null || c.DetectFile is not null)
        && (c.WingetId is not null ? WingetTable.IsValidId(c.WingetId) : DownloadPolicy.IsAllowed(c.Url, c.Publisher, c.SilentArgs));

    private static bool IsValid(CatalogDriver d) =>
        d is { Id.Length: > 0, Name.Length: > 0, HardwareIds.Length: > 0, Sha256.Length: 64, Version: not null, ClassName: not null, Provider: not null }
        && DownloadPolicy.IsAllowed(d.Url, d.Publisher, d.SilentArgs);

    public IEnumerable<DriverOffer> ToOffers() => Drivers.Select(d => new DriverOffer(
        d.Id, OfferSource.Catalog, d.Name, d.ClassName, d.Provider, d.Version, d.Date, d.HardwareIds, 0, d));

    /// <summary>Page officielle du fabricant pour ce périphérique, si elle est connue.</summary>
    public CatalogVendor? FindVendor(Device device) => Vendors.FirstOrDefault(v =>
        v.Match.Any(m => device.HardwareIds.Any(id => id.StartsWith(m, StringComparison.OrdinalIgnoreCase))));

    public CatalogMaker? FindMaker(string manufacturer) => Makers?.FirstOrDefault(m =>
        m.Match.Any(x => manufacturer.Contains(x, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Logiciels de marque utiles à ce PC et pas encore installés.</summary>
    public IEnumerable<CatalogBrand> FindMissingBrands(IEnumerable<Device> devices, IReadOnlyCollection<string> installedPrograms)
    {
        var ids = devices.SelectMany(d => d.HardwareIds).ToList();
        return (Brands ?? []).Where(b => b.Match.Any(m => ids.Any(id => id.Contains(m, StringComparison.OrdinalIgnoreCase)))
                                         && !IsInstalled(b.DetectName, installedPrograms));
    }

    public static bool IsInstalled(CatalogComponent c, IEnumerable<string> installedPrograms, Func<string, bool> systemFileExists)
    {
        return c.DetectFile is { } file ? systemFileExists(file) : IsInstalled(c.DetectName!, installedPrograms);
    }

    private static bool IsInstalled(string detectName, IEnumerable<string> installedPrograms)
    {
        try
        {
            var regex = new Regex(detectName, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            return installedPrograms.Any(regex.IsMatch);
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { return false; }
    }
}
