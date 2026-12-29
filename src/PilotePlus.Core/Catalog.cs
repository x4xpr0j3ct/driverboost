using System.Text.Json;
using System.Text.RegularExpressions;

namespace PilotePlus.Core;

public sealed record CatalogVendor(string Name, string[] Match, string Url);

/// <summary>Composant nécessaire à certains jeux (Visual C++, DirectX, XNA).</summary>
public sealed record CatalogComponent(
    string Id, string Name, string Version, string Url, string Publisher,
    string SilentArgs = "", string? DetectName = null, string? DetectFile = null, bool X64Only = false);

/// <summary>Pilote publié par un fabricant, sous forme d'installateur signé.</summary>
public sealed record CatalogDriver(
    string Id, string Name, string ClassName, string Provider, string Version, DateOnly Date,
    string[] HardwareIds, string Url, string Publisher, string Sha256, string SilentArgs = "");

public sealed record Catalog(
    int Schema, DateOnly Updated,
    CatalogVendor[] Vendors, CatalogComponent[] Components, CatalogDriver[] Drivers)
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
        };
    }

    private static bool IsValid(CatalogComponent c) =>
        c is { Id.Length: > 0, Name.Length: > 0, Version: not null }
        && (c.DetectName is not null || c.DetectFile is not null)
        && DownloadPolicy.IsAllowed(c.Url, c.Publisher, c.SilentArgs);

    private static bool IsValid(CatalogDriver d) =>
        d is { Id.Length: > 0, Name.Length: > 0, HardwareIds.Length: > 0, Sha256.Length: 64, Version: not null, ClassName: not null, Provider: not null }
        && DownloadPolicy.IsAllowed(d.Url, d.Publisher, d.SilentArgs);

    public IEnumerable<DriverOffer> ToOffers() => Drivers.Select(d => new DriverOffer(
        d.Id, OfferSource.Catalog, d.Name, d.ClassName, d.Provider, d.Version, d.Date, d.HardwareIds, 0, d));

    /// <summary>Page officielle du fabricant pour ce périphérique, si elle est connue.</summary>
    public CatalogVendor? FindVendor(Device device) => Vendors.FirstOrDefault(v =>
        v.Match.Any(m => device.HardwareIds.Any(id => id.StartsWith(m, StringComparison.OrdinalIgnoreCase))));

    public static bool IsInstalled(CatalogComponent c, IEnumerable<string> installedPrograms, Func<string, bool> systemFileExists)
    {
        if (c.DetectFile is { } file) return systemFileExists(file);
        try
        {
            var regex = new Regex(c.DetectName!, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            return installedPrograms.Any(regex.IsMatch);
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { return false; }
    }
}
