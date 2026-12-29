using System.Text.Json;
using PilotePlus.Core;

namespace PilotePlus.Tests;

public class DriverVersionTests
{
    [Theory]
    [InlineData("Intel - Net - 12.19.2.65", "12.19.2.65")]
    [InlineData("Intel Corporation - Display - 31.0.101.2125", "31.0.101.2125")]
    [InlineData("Realtek 802.11 Driver Update (6.0.9.1)", "6.0.9.1")]
    [InlineData("Logitech driver", null)]
    public void Reads_version_from_title(string title, string? expected) =>
        Assert.Equal(expected, DriverVersion.FromTitle(title));

    [Theory]
    [InlineData("10.0", "9.9", 1)]
    [InlineData("1.2", "1.2.0.0", 0)]
    [InlineData("1.2.3", "1.10.0", -1)]
    [InlineData("v14.44.1", "14.38.2", 1)]
    [InlineData("abc", "1.0", null)]
    [InlineData(null, "1.0", null)]
    public void Compares_numerically(string? a, string? b, int? expected) =>
        Assert.Equal(expected, DriverVersion.Compare(a, b));
}

public class DriverMatcherTests
{
    private const string Nic = @"PCI\VEN_8086&DEV_15BB";

    private static Device Dev(string id = "nic", string? version = "12.0.0.0", string date = "2022-01-01", int error = 0) =>
        new(id, id, "Net", "Intel", version, DateOnly.Parse(date), "oem1.inf", [Nic + "&REV_10", Nic], error);

    private static DriverOffer Offer(string version = "13.0.0.0", string date = "2024-01-01", string cls = "Net",
        OfferSource source = OfferSource.WindowsUpdate, string hw = Nic) =>
        new(version + date + cls, source, "Intel - " + cls, cls, "Intel", version, DateOnly.Parse(date), [hw]);

    [Fact]
    public void Matches_ignoring_case_and_ranks_newer()
    {
        var m = Assert.Single(DriverMatcher.Match([Dev()], [Offer(hw: Nic.ToLowerInvariant())]));
        Assert.Equal("nic", m.Device!.DeviceId);
        Assert.Equal(OfferRank.Newer, m.Rank);
    }

    [Fact]
    public void Date_wins_over_version() =>
        Assert.Equal(OfferRank.Older, DriverMatcher.Rank(Dev(date: "2025-01-01"), Offer(version: "99.0", date: "2020-01-01")));

    [Fact]
    public void Same_driver_is_not_newer() =>
        Assert.Equal(OfferRank.Older, DriverMatcher.Rank(Dev(), Offer("12.0.0.0", "2022-01-01")));

    [Fact]
    public void Broken_device_is_missing_and_gets_priority()
    {
        var m = Assert.Single(DriverMatcher.Match([Dev("ok"), Dev("broken", null, error: 28)], [Offer()]));
        Assert.Equal("broken", m.Device!.DeviceId);
        Assert.Equal(OfferRank.Missing, m.Rank);
    }

    [Fact]
    public void Keeps_only_best_offer_per_device() =>
        Assert.Equal("14.0", Assert.Single(DriverMatcher.Match([Dev()],
            [Offer("13.0", "2023-01-01"), Offer("14.0", "2024-01-01"), Offer("12.5", "2022-06-01")])).Offer.Version);

    [Fact]
    public void Extensions_are_listed_beside_the_main_driver()
    {
        var all = DriverMatcher.Match([Dev()], [Offer(), Offer(cls: "Extension")]);
        Assert.Equal([OfferRank.Newer, OfferRank.Unknown], all.Select(m => m.Rank));
    }

    [Fact]
    public void Catalog_offers_for_absent_devices_are_dropped() =>
        Assert.Empty(DriverMatcher.Match([Dev()], [Offer(source: OfferSource.Catalog, hw: @"PCI\VEN_10DE")]));

    [Theory]
    [InlineData("2026-12-20", false, true)]
    [InlineData("2026-12-20", true, false)]
    [InlineData("2026-11-01", true, true)]
    public void Stability_first_waits_thirty_days(string date, bool stability, bool expected)
    {
        var match = Assert.Single(DriverMatcher.Match([Dev()], [Offer(date: date)]));
        Assert.Equal(expected, DriverMatcher.IsRecommended(match, stability, new DateOnly(2026, 12, 29)));
    }

    [Fact]
    public void Missing_driver_is_recommended_even_if_recent() => Assert.True(DriverMatcher.IsRecommended(
        Assert.Single(DriverMatcher.Match([Dev(version: null, error: 28)], [Offer(date: "2026-12-28")])), true, new DateOnly(2026, 12, 29)));

    [Fact]
    public void Disabled_device_is_not_a_problem() => Assert.False(Dev(error: 22).HasProblem);
}

public class DownloadPolicyTests
{
    [Theory]
    [InlineData("https://download.microsoft.com/a.exe", true)]
    [InlineData("https://aka.ms/x", true)]
    [InlineData("http://download.microsoft.com/a.exe", false)]
    [InlineData("https://evilmicrosoft.com/a.exe", false)]
    [InlineData("https://microsoft.com.evil.io/a.exe", false)]
    [InlineData("https://microsoft.com@evil.io/a.exe", false)]
    [InlineData("https://microsoft.com:8443/a.exe", false)]
    [InlineData("file:///c:/a.exe", false)]
    [InlineData(null, false)]
    public void Filters_urls(string? url, bool ok) => Assert.Equal(ok, DownloadPolicy.IsAllowedUrl(url));

    [Theory]
    [InlineData("Microsoft Corporation", "/q /norestart", true)]
    [InlineData("Microsoft Corporation", "/q & calc", false)]
    [InlineData("Microsoft Corporation", "/q\n", false)]
    [InlineData("Quelqu'un", "/q", false)]
    public void Filters_publisher_and_arguments(string publisher, string args, bool ok) =>
        Assert.Equal(ok, DownloadPolicy.IsAllowed("https://aka.ms/x", publisher, args));
}

public class CatalogTests
{
    private static Catalog Shipped => Catalog.Parse(File.ReadAllText("catalog.json"));

    [Fact]
    public void Shipped_catalog_has_no_rejected_entry()
    {
        using var raw = JsonDocument.Parse(File.ReadAllText("catalog.json"));
        Assert.Equal(raw.RootElement.GetProperty("vendors").GetArrayLength(), Shipped.Vendors.Length);
        Assert.Equal(raw.RootElement.GetProperty("components").GetArrayLength(), Shipped.Components.Length);
        Assert.Equal(raw.RootElement.GetProperty("drivers").GetArrayLength(), Shipped.Drivers.Length);
        Assert.Equal(Shipped.Components.Length, Shipped.Components.Select(c => c.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("vc2010-x86", "Microsoft Visual C++ 2010  x86 Redistributable - 10.0.40219")]
    [InlineData("vc2012-x64", "Microsoft Visual C++ 2012 Redistributable (x64) - 11.0.61030")]
    [InlineData("vc2013-x86", "Microsoft Visual C++ 2013 Redistributable (x86) - 12.0.40664")]
    [InlineData("vc14-x64", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33135")]
    [InlineData("vc14-x86", "Microsoft Visual C++ v14 Redistributable (x86) - 14.50.35719")]
    [InlineData("xna40", "Microsoft XNA Framework Redistributable 4.0 Refresh")]
    public void Detects_only_the_right_component(string id, string installedName) =>
        Assert.Equal([id], Shipped.Components
            .Where(c => Catalog.IsInstalled(c, [installedName], _ => false)).Select(c => c.Id));

    [Fact]
    public void Detects_directx_by_file() =>
        Assert.True(Catalog.IsInstalled(Shipped.Components.Single(c => c.Id == "directx9"), [], f => f == "d3dx9_43.dll"));

    [Fact]
    public void Finds_vendor_page() => Assert.Equal("NVIDIA", Shipped.FindVendor(
        new Device("g", "GPU", "Display", "", null, null, null, [@"PCI\VEN_10DE&DEV_2504"]))!.Name);

    [Fact]
    public void Unsafe_or_incomplete_entries_are_dropped()
    {
        var c = Catalog.Parse("""
        { "schema": 1, "updated": "2026-01-01",
          "vendors": [ { "name": "X", "match": ["PCI"], "url": "https://evil.io" }, { "name": "Y", "url": "https://intel.com" } ],
          "components": [ { "id": "a", "name": "A", "version": "1", "url": "https://aka.ms/a", "publisher": "Pirate", "detectName": "A" } ],
          "drivers": [ { "id": "d", "name": "D", "className": "Net", "provider": "Intel", "version": "1.0", "date": "2026-01-01",
                         "hardwareIds": ["PCI"], "url": "https://intel.com/d.exe", "publisher": "Intel Corporation", "sha256": "" } ] }
        """);
        Assert.Empty(c.Vendors);
        Assert.Empty(c.Components);
        Assert.Empty(c.Drivers);
    }

    [Fact]
    public void Unknown_schema_is_refused() =>
        Assert.Throws<JsonException>(() => Catalog.Parse("""{ "schema": 2, "updated": "2026-01-01" }"""));
}

public class ScanScheduleTests
{
    [Theory]
    [InlineData("daily", "ScheduleByDay")]
    [InlineData("weekly", "Tuesday")]
    [InlineData("monthly", "ScheduleByMonth")]
    public void Builds_a_task_for_each_frequency(string frequency, string expected)
    {
        var xml = System.Xml.Linq.XDocument.Parse(ScanSchedule.ToXml(frequency, DayOfWeek.Tuesday, 9, @"C:\Program Files\A & B\PilotePlus.exe", "S-1-5-21"));
        Assert.Contains(xml.Descendants(), e => e.Name.LocalName == expected);
        Assert.Equal(@"C:\Program Files\A & B\PilotePlus.exe", xml.Descendants().Single(e => e.Name.LocalName == "Command").Value);
        Assert.EndsWith("T09:00:00", xml.Descendants().Single(e => e.Name.LocalName == "StartBoundary").Value);
    }

    [Theory]
    [InlineData("hourly", 9)]
    [InlineData("daily", 24)]
    [InlineData("daily", -1)]
    public void Refuses_invalid_values(string frequency, int hour) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ScanSchedule.ToXml(frequency, DayOfWeek.Monday, hour, "a", "b"));
}
