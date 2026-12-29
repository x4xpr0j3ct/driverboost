using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PilotePlus.Core;

namespace PilotePlus.Services;

public static class Downloader
{
    private const long MaxBytes = 1_500_000_000;

    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        DefaultRequestHeaders = { { "User-Agent", "PilotePlus/" + AppInfo.Version } },
    };

    /// <summary>Télécharge un petit fichier texte (catalogue, version publiée).</summary>
    public static async Task<string> GetTextAsync(string url, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var response = await Http.GetAsync(url, timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(timeout.Token);
    }

    /// <summary>Télécharge un installateur dans un dossier neuf, en contrôlant chaque redirection.</summary>
    public static async Task<string> GetFileAsync(string url, CancellationToken ct)
    {
        var uri = new Uri(url);
        for (var hop = 0; hop < 8; hop++)
        {
            if (!DownloadPolicy.IsAllowedUrl(uri)) throw new InvalidOperationException($"Adresse refusée : {uri.Host}");
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } next)
            {
                uri = new Uri(uri, next);
                continue;
            }
            response.EnsureSuccessStatusCode();

            var extension = Path.GetExtension(uri.AbsolutePath).Equals(".msi", StringComparison.OrdinalIgnoreCase) ? ".msi" : ".exe";
            var folder = Path.Combine(AppPaths.Downloads, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "setup" + extension);
            try
            {
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(file);
                var buffer = new byte[81920];
                long total = 0;
                while (true)
                {
                    // Une connexion figée ne doit pas bloquer l'installation indéfiniment.
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    stall.CancelAfter(TimeSpan.FromSeconds(60));
                    int read;
                    try { read = await source.ReadAsync(buffer, stall.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Téléchargement interrompu."); }
                    if (read == 0) break;
                    total += read;
                    if (total > MaxBytes) throw new InvalidOperationException("Fichier trop volumineux.");
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                return file;
            }
            catch { Discard(file); throw; }
        }
        throw new InvalidOperationException("Trop de redirections.");
    }

    public static void Discard(string file)
    {
        try { Directory.Delete(Path.GetDirectoryName(file)!, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Nettoyage du téléchargement", e); }
    }

    /// <summary>Vérifie la signature Authenticode, l'éditeur attendu et, si elle est connue, l'empreinte.</summary>
    public static bool Verify(string file, string publisher, string? sha256)
    {
        if (sha256 is not null)
        {
            using var stream = File.OpenRead(file);
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return DownloadPolicy.IsTrustedPublisher(publisher) && HasValidSignature(file)
            && (Signer(file) == publisher || Signer(file, organization: true) == publisher);
    }

    /// <summary>
    /// Nom du signataire, ou son organisation : Microsoft signe .NET sous le nom « .NET », avec « Microsoft Corporation »
    /// comme organisation. L'autorité de certification vérifie l'organisation, elle est donc aussi fiable que le nom.
    /// </summary>
    public static string? Signer(string file, bool organization = false)
    {
        try
        {
#pragma warning disable SYSLIB0057 // Seule API .NET qui lit le signataire Authenticode d'un fichier.
            using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
            return organization
                ? certificate.SubjectName.EnumerateRelativeDistinguishedNames().Where(n => !n.HasMultipleElements && n.GetSingleElementType().Value == "2.5.4.10")
                    .Select(n => n.GetSingleElementValue()).FirstOrDefault()
                : certificate.GetNameInfo(X509NameType.SimpleName, false);
        }
        catch (CryptographicException) { return null; }
    }

    private static bool HasValidSignature(string file)
    {
        var path = Marshal.StringToHGlobalUni(file);
        var info = Marshal.AllocHGlobal(Marshal.SizeOf<Native.TrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(new Native.TrustFileInfo { Size = Marshal.SizeOf<Native.TrustFileInfo>(), FilePath = path }, info, false);
            var data = new Native.TrustData
            {
                Size = Marshal.SizeOf<Native.TrustData>(),
                UiChoice = 2,      // aucune fenêtre
                UnionChoice = 1,   // un fichier
                FileInfo = info,
                StateAction = 1,   // vérifier
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var result = Native.WinVerifyTrust(new IntPtr(-1), action, ref data);
            data.StateAction = 2;  // libérer
            _ = Native.WinVerifyTrust(new IntPtr(-1), action, ref data);
            return result == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            Marshal.FreeHGlobal(path);
        }
    }
}
