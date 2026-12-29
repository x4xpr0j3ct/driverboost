using System.Text.Json;
using System.Xml.Linq;
using PilotePlus.Core;

namespace PilotePlus.Services;

/// <summary>Dernier pilote « Game Ready » publié par NVIDIA, trouvé avec le service utilisé par la page de téléchargement de son site.</summary>
internal static class NvidiaSource
{
    private const string Products = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3";
    private const string Lookup = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup" +
                                  "&languageCode=1033&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1";

    public static async Task<DriverOffer?> FindAsync(IEnumerable<Device> devices, CancellationToken ct)
    {
        var gpu = devices.FirstOrDefault(d => d.ClassName.Equals("Display", StringComparison.OrdinalIgnoreCase)
            && d.HardwareIds.Any(id => id.StartsWith(@"PCI\VEN_10DE", StringComparison.OrdinalIgnoreCase)));
        if (gpu?.DriverVersion is not { } installed || await GetLatestAsync(NvidiaVersion.ProductName(gpu.Name), ct) is not { } latest) return null;
        if (NvidiaVersion.ToWindows(latest.Version, installed) is not { } version || DriverVersion.Compare(version, installed) is not > 0) return null;

        var title = $"NVIDIA Game Ready {latest.Version}";
        var entry = new CatalogDriver("nvidia-" + latest.Version, title, "Display", "NVIDIA", version, default,
            [gpu.HardwareIds[0]], latest.Url, "NVIDIA Corporation", null, "-s -noreboot");
        return new DriverOffer(entry.Id, OfferSource.Catalog, title, "Display", "NVIDIA", version, null, entry.HardwareIds, 0, entry);
    }

    public static async Task<(string Version, string Url)?> GetLatestAsync(string product, CancellationToken ct)
    {
        var xml = XDocument.Parse(await Downloader.GetTextAsync(Products, ct));
        var match = xml.Descendants("LookupValue").FirstOrDefault(e => // La liste écrit « GeForce RTX 3060 » mais « NVIDIA GeForce RTX 5080 ».
            NvidiaVersion.ProductName((string?)e.Element("Name") ?? "").Equals(product, StringComparison.OrdinalIgnoreCase));
        if (match is null || !int.TryParse((string?)match.Attribute("ParentID"), out var series) || !int.TryParse((string?)match.Element("Value"), out var id))
        {
            var similar = xml.Descendants("Name").Select(e => e.Value).Where(n => n.Contains(product.Split(' ')[^1], StringComparison.OrdinalIgnoreCase)).Take(8);
            Log.Info($"Carte NVIDIA non reconnue : {product}. Noms proches : {string.Join(", ", similar)}");
            return null;
        }
        var os = Environment.OSVersion.Version.Build >= 22000 ? 135 : 57; // Windows 11 ou 10, en 64 bits
        using var json = JsonDocument.Parse(await Downloader.GetTextAsync($"{Lookup}&psfid={series}&pfid={id}&osID={os}", ct));
        if (!json.RootElement.TryGetProperty("IDS", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() == 0) return null;
        var info = ids[0].GetProperty("downloadInfo");
        var version = info.GetProperty("Version").GetString();
        var url = Uri.UnescapeDataString(info.GetProperty("DownloadURL").GetString() ?? "");
        return version is not null && DownloadPolicy.IsAllowedUrl(url) ? (version, url) : null;
    }
}
