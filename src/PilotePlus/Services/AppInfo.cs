using System.Reflection;

namespace PilotePlus.Services;

public static class AppInfo
{
    public const string Repository = "x4xpr0j3ct/driverboost";
    public const string ReleasesPage = $"https://github.com/{Repository}/releases/latest";
    public const string LatestReleaseApi = $"https://api.github.com/repos/{Repository}/releases/latest";
    public const string CatalogUrl = $"https://raw.githubusercontent.com/{Repository}/main/catalog/catalog.json";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
}
