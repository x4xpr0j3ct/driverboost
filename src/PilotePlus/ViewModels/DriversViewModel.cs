using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PilotePlus.Core;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

public enum RowStatus { Ready, Waiting, Working, Done, Failed }

public sealed partial class DriverRow : ObservableObject
{
    public required string Name { get; init; }
    public required string Icon { get; init; }
    public string Detail { get; init; } = "";
    public string Available { get; init; } = "";
    public string Source { get; init; } = "";
    public string? HardwareId { get; init; }
    public CatalogVendor? Vendor { get; init; }
    public DriverMatch? Match { get; init; }
    public CatalogComponent? Component { get; init; }
    public ExtraUpdate? Extra { get; init; }
    /// <summary>Page officielle ouverte par un bouton, quand PilotePlus n'installe pas lui-même.</summary>
    public string? PageUrl { get; init; }
    /// <summary>« À jour » pour un élément vérifié, vide pour les autres.</summary>
    public string Verified { get; init; } = "";

    public bool CanInstall => Match is not null || Component is not null || Extra is not null;
    /// <summary>Une fois la mise à jour faite, l'ancienne version affichée serait fausse.</summary>
    public bool ShowDetail => Detail.Length > 0 && !IsDone;
    public bool IsProblem => Icon == "warning";
    public bool HasPage => PageUrl is not null;
    public bool HasMenu => Vendor is not null || HardwareId is not null;
    public bool CanIgnore => Match is not null;
    public string VendorText => Vendor is null ? "" : Loc.T("row.vendor", Vendor.Name);
    /// <summary>Stable d'une analyse à l'autre, contrairement à l'identifiant Windows Update.</summary>
    public string IgnoreKey => Match is null ? "" : (Match.Device?.DeviceId ?? "") + "|" + Match.Offer.Title;

    [ObservableProperty] public partial bool IsChecked { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowButton), nameof(ShowAvailable), nameof(ButtonText), nameof(IsWorking), nameof(IsDone), nameof(IsFailed), nameof(CanCheck), nameof(ShowDetail))]
    public partial RowStatus Status { get; set; }

    [ObservableProperty] public partial string StatusText { get; set; } = "";

    public bool ShowButton => CanInstall && Status is RowStatus.Ready or RowStatus.Failed;
    public bool CanCheck => ShowButton;
    public bool ShowAvailable => Available.Length > 0 && (ShowButton || !CanInstall);
    public bool IsWorking => Status == RowStatus.Working;
    public bool IsDone => Status == RowStatus.Done;
    public bool IsFailed => Status == RowStatus.Failed;
    public string ButtonText => Loc.T(Status == RowStatus.Failed ? "btn.retry" : Component is not null || Extra?.Kind == ExtraKind.Brand ? "btn.install" : "btn.update");
}

public sealed partial class DriverGroup : ObservableObject
{
    private readonly IReadOnlyList<DriverRow> _all;
    private bool _syncing;

    public DriverGroup(string titleKey, string category, IReadOnlyList<DriverRow> rows, bool isExpanded = true)
    {
        Category = category;
        TitleKey = titleKey;
        _all = rows;
        Rows = new(rows);
        IsExpanded = isExpanded;
        CanCheck = rows.Any(r => r.CanInstall);
        foreach (var r in rows)
            r.PropertyChanged += (_, e) => { if (!_syncing && e.PropertyName == nameof(DriverRow.IsChecked)) Refresh(); };
    }

    public string TitleKey { get; }
    public string Category { get; }
    public IReadOnlyList<DriverRow> All => _all;
    public ObservableCollection<DriverRow> Rows { get; }
    public bool CanCheck { get; }
    public bool IsVisible => Rows.Count > 0;
    public string Header => CanCheck
        ? $"{Loc.T(TitleKey)} ({_all.Count(r => r.IsChecked)}/{_all.Count})"
        : $"{Loc.T(TitleKey)} ({_all.Count})";

    [ObservableProperty] public partial bool IsExpanded { get; set; }

    public bool? IsChecked
    {
        get => _all.All(r => r.IsChecked) ? true : _all.Any(r => r.IsChecked) ? null : false;
        set
        {
            _syncing = true;
            foreach (var r in _all.Where(r => r.CanCheck)) r.IsChecked = value == true;
            _syncing = false;
            Refresh();
        }
    }

    public event Action? CheckedChanged;

    private void Refresh()
    {
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(Header));
        CheckedChanged?.Invoke();
    }

    public void Filter(string text, string category)
    {
        Rows.Clear();
        if (category.Length == 0 || category == Category)
            foreach (var r in _all.Where(r => r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))) Rows.Add(r);
        OnPropertyChanged(nameof(IsVisible));
    }
}

public sealed partial class DriversViewModel(IPlatform platform, Settings settings, DialogViewModel dialog)
    : PageViewModel("nav.drivers", "refresh")
{
    /// <summary>Filtres affichés au-dessus de la liste.</summary>
    public IReadOnlyList<Choice> Categories =>
        [new("", Loc.T("cat.all")), new("drivers", Loc.T("cat.drivers")), new("games", Loc.T("cat.games")), new("apps", Loc.T("cat.apps")), new("windows", Loc.T("cat.windows"))];
    [ObservableProperty] public partial string Category { get; set; } = "";
    partial void OnCategoryChanged(string value) => ApplyFilter();
    private void ApplyFilter() { foreach (var g in Groups) g.Filter(Search.Trim(), Category ?? ""); }

    /// <summary>Nombre d'éléments trouvés par la dernière analyse, pour la notification.</summary>
    public int Pending { get; private set; }
    /// <summary>Les installations demandées sont terminées.</summary>
    public event Action? Finished;

    private CancellationTokenSource? _cancel;
    private ScanResult? _result;

    public ObservableCollection<DriverGroup> Groups { get; } = [];
    public ObservableCollection<string> Warnings { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsBusy))]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(UpdateSelectedCommand), nameof(UpdateOneCommand), nameof(ScanCommand), nameof(IgnoreCommand))]
    public partial bool IsUpdating { get; set; }

    [ObservableProperty] public partial string ScanStep { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string SummaryDetail { get; set; } = "";
    [ObservableProperty] public partial bool IsAllGood { get; set; }
    [ObservableProperty] public partial string Progress { get; set; } = "";
    [ObservableProperty] public partial double ProgressValue { get; set; }
    [ObservableProperty] public partial bool NeedsReboot { get; set; }
    [ObservableProperty] public partial string Search { get; set; } = "";

    public bool IsIdle => !IsScanning && !HasResults;
    public bool IsBusy => IsScanning || IsUpdating;
    public string LastScan => settings.LastScan is { } d ? Loc.T("idle.last", d.ToString("g", Loc.Culture)) : Loc.T("idle.never");

    partial void OnSearchChanged(string value) => ApplyFilter();

    public override void OnLanguageChanged()
    {
        if (_result is not null && !IsUpdating) Build(_result);
        base.OnLanguageChanged();
    }

    /// <summary>Réaffiche les résultats, par exemple quand un pilote n'est plus ignoré.</summary>
    public void Rebuild() { if (_result is not null && !IsUpdating) Build(_result); }

    private bool NotUpdating => !IsUpdating;

    [RelayCommand(CanExecute = nameof(NotUpdating))]
    public async Task ScanAsync()
    {
        _cancel = new CancellationTokenSource();
        IsScanning = true;
        HasResults = false;
        Search = "";
        try
        {
            _result = await platform.ScanAsync(new ScanOptions(settings.ScanComponents, settings.ScanApps, settings.ScanWindows, settings.WhqlOnly), new Progress<string>(k => ScanStep = Loc.T(k)), _cancel.Token);
            NeedsReboot = false;
            settings.LastScan = DateTime.Now;
            settings.Save();
            Build(_result);
            HasResults = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Error("Analyse", e);
            await dialog.TellAsync(Loc.T("err.scan"), e.Message);
        }
        finally
        {
            IsScanning = false;
            OnPropertyChanged(nameof(LastScan));
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancel?.Cancel();
        if (IsUpdating) Progress = Loc.T("sum.stopping");
    }

    private void Build(ScanResult result)
    {
        var ignored = settings.Ignored.Select(i => i.Key).ToHashSet();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var matches = result.Drivers.Select(m => ToRow(m, result.Catalog)).Where(r => !ignored.Contains(r.IgnoreKey))
            .ToLookup(r => DriverMatcher.IsRecommended(r.Match!, settings.StabilityFirst, today));
        var extras = result.Extras.Select(ToRow).ToLookup(r => r.Extra!.Kind);
        var offered = matches[true].Select(r => r.Match!.Device?.DeviceId).ToHashSet();
        var rest = result.Devices.Where(d => !offered.Contains(d.DeviceId)).ToLookup(d => d.HasProblem);
        // Sans réponse de Windows Update, rien ne permet d'affirmer que les autres pilotes sont à jour.
        var verified = Loc.T(result.Warnings.Contains("warn.wu") ? "st.unverified" : "st.uptodate");

        Groups.Clear();
        void Add(string key, string category, IEnumerable<DriverRow> rows, bool check = false, bool expanded = true)
        {
            var list = rows.ToList();
            if (list.Count == 0) return;
            foreach (var r in list) r.IsChecked = check && r.Extra?.Recommended != false;
            var group = new DriverGroup(key, category, list, expanded);
            group.CheckedChanged += OnSelectionChanged;
            Groups.Add(group);
        }
        Add("grp.outdated", "drivers", matches[true], check: true);
        Add("grp.problem", "drivers", rest[true].Select(d => ToRow(d, result.Catalog, "")));
        Add("grp.windows", "windows", extras[ExtraKind.Windows], check: true);
        Add("grp.apps", "apps", extras[ExtraKind.App].Concat(extras[ExtraKind.Store]));
        Add("grp.components", "games", result.MissingComponents.Select(c => new DriverRow
        {
            Name = c.Name, Icon = "gamepad", Component = c, Available = Loc.T("row.available", c.Version),
            Source = Loc.T(c.WingetId is null ? "row.catalog" : "row.winget"),
        }));
        Add("grp.brands", "drivers", extras[ExtraKind.Brand]);
        Add("grp.optional", "drivers", matches[false], expanded: false);
        if (result.Machine is { } pc)
            Add("grp.machine", "drivers", [new DriverRow
            {
                Name = $"{pc.Maker} {pc.Model}".Trim(), Icon = "board", PageUrl = pc.Support?.Url,
                Detail = Loc.T("row.bios", VersionText(pc.BiosVersion, pc.BiosDate)),
            }]);
        var expandAll = Groups.All(g => g.TitleKey is not ("grp.outdated" or "grp.problem" or "grp.windows"));
        Add("grp.uptodate", "drivers", rest[false].Where(d => d.DriverVersion is not null && !HiddenClasses.Contains(d.ClassName))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Select(d => ToRow(d, result.Catalog, verified)), expanded: expandAll);
        Add("grp.gamesok", "games", result.InstalledComponents.Select(c => new DriverRow { Name = c.Name, Icon = "gamepad", Verified = Loc.T("st.done") }), expanded: false);

        Warnings.Clear();
        foreach (var w in result.Warnings) Warnings.Add(Loc.T(w));
        ApplyFilter();
        Summarize();
        OnSelectionChanged();
    }

    // Éléments internes à Windows, sans intérêt dans la liste.
    private static readonly HashSet<string> HiddenClasses =
        new(StringComparer.OrdinalIgnoreCase) { "Volume", "VolumeSnapshot", "SoftwareDevice", "SoftwareComponent", "Extension", "PrintQueue", "LegacyDriver" };

    private static DriverRow ToRow(ExtraUpdate u) => new()
    {
        Name = u.Name,
        Icon = u.Kind switch { ExtraKind.Windows => "windows", ExtraKind.Store => "store", ExtraKind.Brand => "input", _ => "app" },
        Extra = u,
        Detail = u.Kind switch { ExtraKind.Brand => Loc.T("row.brand"), ExtraKind.Store => Loc.T("row.store"), _ => u.Current is null ? "" : Loc.T("row.current", u.Current) },
        Available = u.Available is null ? "" : Loc.T("row.available", u.Available),
        Source = Loc.T(u.Kind == ExtraKind.Windows ? "row.wu" : "row.winget"),
    };

    /// <summary>Retire un élément installé des résultats, pour qu'il ne revienne pas au prochain affichage.</summary>
    private void Forget(DriverRow row)
    {
        if (_result is null) return;
        _result = _result with
        {
            Drivers = [.. _result.Drivers.Where(m => m != row.Match)],
            Devices = [.. _result.Devices.Where(d => row.Match is null || d != row.Match.Device)],
            Extras = [.. _result.Extras.Where(e => e != row.Extra)],
            MissingComponents = [.. _result.MissingComponents.Where(c => c != row.Component)],
        };
    }

    private void Summarize()
    {
        int Count(string key, Func<DriverRow, bool>? only = null) =>
            Groups.Where(g => g.TitleKey == key).SelectMany(g => g.All).Count(r => r.Status != RowStatus.Done && only?.Invoke(r) != false);
        (string Key, int Count)[] counts =
        [
            ("sum.drivers", Count("grp.outdated")), ("sum.windows", Count("grp.windows", r => r.Extra!.Recommended)),
            ("sum.apps", Count("grp.apps", r => r.Extra!.Kind == ExtraKind.App)), ("sum.components", Count("grp.components")),
        ];
        Pending = counts.Sum(c => c.Count);
        var incomplete = _result?.Warnings.Contains("warn.wu") == true;
        Summary = Pending > 0 ? Loc.N("sum.total", Pending) : Loc.T(incomplete ? "sum.unknown" : "sum.ok");
        SummaryDetail = string.Join("  ·  ", counts.Where(c => c.Count > 0).Select(c => Loc.N(c.Key, c.Count)));
        IsAllGood = Pending == 0 && !incomplete;
    }

    private static string VersionText(string? version, DateOnly? date) =>
        string.Join("  ·  ", new[] { version, date?.ToString("d", Loc.Culture) }.Where(s => !string.IsNullOrEmpty(s)));

    private static DriverRow ToRow(DriverMatch m, Catalog catalog)
    {
        var current = m.Device is null ? "" : m.Device.DriverVersion is null
            ? Loc.T("row.nodriver")
            : Loc.T("row.current", VersionText(m.Device.DriverVersion, m.Device.DriverDate));
        return new DriverRow
        {
            Name = m.Device is null || m.Rank == OfferRank.Unknown ? m.Offer.Title : m.Device.Name,
            Icon = IconFor(m.Device?.ClassName is { Length: > 0 } c ? c : m.Offer.ClassName),
            Detail = m.Rank == OfferRank.Older ? $"{Loc.T("row.older")}  ·  {current}" : current,
            Available = Loc.T("row.available", VersionText(m.Offer.Version, m.Offer.Date)),
            Source = Loc.T(m.Offer.Source == OfferSource.Catalog ? "row.catalog" : "row.wu"),
            HardwareId = m.Device?.HardwareIds.FirstOrDefault(),
            Vendor = m.Device is null ? null : catalog.FindVendor(m.Device),
            Match = m,
        };
    }

    private static DriverRow ToRow(Device d, Catalog catalog, string verified) => new()
    {
        Verified = verified,
        Name = d.Name,
        Icon = d.HasProblem ? "warning" : IconFor(d.ClassName),
        Detail = d.HasProblem ? Loc.T("row.error", d.ErrorCode) : d.DriverVersion ?? "",
        Available = d.HasProblem || d.DriverDate is null ? "" : Loc.T("row.date", d.DriverDate.Value.ToString("d", Loc.Culture)),
        HardwareId = d.HardwareIds.FirstOrDefault(),
        Vendor = catalog.FindVendor(d),
    };

    private static string IconFor(string cls) => cls.ToLowerInvariant() switch
    {
        "display" or "monitor" => "display",
        "media" or "audioendpoint" or "audioprocessingobject" => "audio",
        "net" => "network",
        "bluetooth" => "bluetooth",
        "usb" or "usbdevice" => "usb",
        "hidclass" or "mouse" or "keyboard" => "input",
        "scsiadapter" or "hdc" or "diskdrive" => "storage",
        "printer" or "printqueue" => "printer",
        "camera" or "image" => "camera",
        _ => "chip",
    };

    private IEnumerable<DriverRow> Selected => Groups.SelectMany(g => g.All).Where(r => r.IsChecked && r.CanCheck);
    private bool CanUpdateSelected => !IsUpdating && Selected.Any();

    public string UpdateText
    {
        get
        {
            var checkedCount = Selected.Count();
            return checkedCount == 0 ? Loc.T("btn.updatenone") : Loc.T("btn.updatesome", checkedCount);
        }
    }

    private void OnSelectionChanged()
    {
        UpdateSelectedCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(UpdateText));
    }

    [RelayCommand(CanExecute = nameof(CanUpdateSelected))]
    private Task UpdateSelectedAsync() => InstallAsync([.. Selected]);

    [RelayCommand(CanExecute = nameof(NotUpdating))]
    private Task UpdateOneAsync(DriverRow row) => InstallAsync([row]);

    private async Task InstallAsync(IReadOnlyList<DriverRow> rows)
    {
        if (IsUpdating || rows.Count == 0) return;
        IsUpdating = true;
        ProgressValue = 0;
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        foreach (var r in rows) (r.Status, r.StatusText) = (RowStatus.Waiting, Loc.T("st.waiting"));
        try
        {
            if (settings.CreateRestorePoint && rows.Any(r => r.Match is not null || r.Extra?.Kind == ExtraKind.Windows))
            {
                Progress = Loc.T("sum.restorepoint");
                if (!await platform.CreateRestorePointAsync("PilotePlus")
                    && !await dialog.AskAsync(Loc.T("dlg.norestore.title"), Loc.T("dlg.norestore.text"), Loc.T("btn.continue")))
                    return;
            }
            for (var i = 0; i < rows.Count && !token.IsCancellationRequested; i++)
            {
                var row = rows[i];
                Progress = Loc.T("sum.progress", i + 1, rows.Count);
                row.Status = RowStatus.Working;
                var step = new Progress<InstallStep>(s => { if (row.Status == RowStatus.Working) row.StatusText = Loc.T("st." + s); });
                // L'arrêt se fait entre deux éléments : couper une installation en cours serait dangereux.
                var result = row.Match is { } match ? await platform.InstallDriverAsync(match, settings.BackupDrivers, step, CancellationToken.None)
                    : row.Extra is { } extra ? await platform.InstallExtraAsync(extra, step)
                    : await platform.InstallComponentAsync(row.Component!, step, CancellationToken.None);
                row.Status = result.Success ? RowStatus.Done : RowStatus.Failed;
                row.StatusText = result.Success ? Loc.T(result.RebootRequired ? "st.reboot" : "st.done") : Loc.T("st.failed", result.Error);
                row.IsChecked = false;
                NeedsReboot |= result.RebootRequired;
                if (result.Success) Forget(row);
                ProgressValue = 100.0 * (i + 1) / rows.Count;
            }
        }
        catch (Exception e)
        {
            Log.Error("Installation", e);
            await dialog.TellAsync(Loc.T("err.title"), e.Message);
        }
        finally
        {
            foreach (var r in rows.Where(r => r.Status is RowStatus.Waiting or RowStatus.Working)) (r.Status, r.StatusText) = (RowStatus.Ready, "");
            IsUpdating = false;
            Finished?.Invoke();
            Summarize();
            OnSelectionChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(NotUpdating))]
    private void Ignore(DriverRow row)
    {
        settings.Ignored.Add(new IgnoredDriver(row.IgnoreKey, row.Name));
        settings.Save();
        Rebuild();
    }

    [RelayCommand]
    private static void OpenVendor(DriverRow row) => Shell.OpenUrl(row.Vendor?.Url ?? "");

    [RelayCommand]
    private static void OpenPage(DriverRow row) => Shell.OpenUrl(row.PageUrl ?? "");

    [RelayCommand]
    private static void CopyId(DriverRow row) => ClipboardHelper.Copy(row.HardwareId);

    [RelayCommand]
    private async Task RebootAsync()
    {
        if (await dialog.AskAsync(Loc.T("dlg.reboot.title"), Loc.T("dlg.reboot.text"), Loc.T("btn.restart"))) platform.Reboot();
    }
}

public static class ClipboardHelper
{
    public static bool Copy(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try { Clipboard.SetText(text); return true; }
        catch (System.Runtime.InteropServices.COMException) { return false; } // presse-papiers occupé par un autre programme
    }
}
