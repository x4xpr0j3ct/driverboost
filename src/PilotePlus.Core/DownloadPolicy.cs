using System.Text.RegularExpressions;

namespace PilotePlus.Core;

/// <summary>
/// Règles inscrites dans le programme, et non dans le catalogue en ligne : même un catalogue
/// falsifié ne peut faire installer que des fichiers signés par ces éditeurs, depuis ces sites.
/// </summary>
public static partial class DownloadPolicy
{
    private static readonly string[] Domains =
    [
        "microsoft.com", "aka.ms", "visualstudio.com", "nvidia.com", "geforce.com", "amd.com", "intel.com",
        "realtek.com", "qualcomm.com", "mediatek.com", "broadcom.com", "marvell.com",
        "dell.com", "hp.com", "lenovo.com", "asus.com", "acer.com", "msi.com", "gigabyte.com", "asrock.com",
        "logitech.com", "razer.com", "samsung.com", "synaptics.com", "killernetworking.com",
    ];

    private static readonly HashSet<string> Publishers = new(StringComparer.Ordinal)
    {
        "Microsoft Corporation", "NVIDIA Corporation", "Intel Corporation",
        "Advanced Micro Devices, Inc.", "Advanced Micro Devices INC.", "Realtek Semiconductor Corp.",
    };

    [GeneratedRegex(@"\A[A-Za-z0-9 /\-_=]*\z")]
    private static partial Regex SafeArgs();

    public static bool IsAllowedUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && IsAllowedUrl(u);

    public static bool IsAllowedUrl(Uri u) =>
        u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && u.UserInfo.Length == 0
        && Domains.Any(d => u.Host.Equals(d, StringComparison.OrdinalIgnoreCase)
                         || u.Host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    public static bool IsTrustedPublisher(string? publisher) => publisher is not null && Publishers.Contains(publisher);

    public static bool IsAllowed(string? url, string? publisher, string? args) =>
        IsAllowedUrl(url) && IsTrustedPublisher(publisher) && SafeArgs().IsMatch(args ?? "");
}
