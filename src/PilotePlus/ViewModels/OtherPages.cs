using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

public sealed partial class CheckItem(string name, string detail, bool isChecked, object value) : ObservableObject
{
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public object Value { get; } = value;
    [ObservableProperty] public partial bool IsChecked { get; set; } = isChecked;
}

public sealed partial class BoostViewModel(IPlatform platform, Settings settings, DialogViewModel dialog) : PageViewModel("nav.boost", "gauge")
{
    public ObservableCollection<CheckItem> Services { get; } = [];
    public ObservableCollection<CheckItem> Apps { get; } = [];
    public ObservableCollection<CheckItem> Cleanup { get; } = [];

    public bool HighPerformance
    {
        get => settings.BoostHighPerformance;
        set { settings.BoostHighPerformance = value; settings.Save(); OnPropertyChanged(); }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand), nameof(CleanCommand))]
    public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsConfiguring { get; set; }
    [ObservableProperty] public partial string CleanText { get; set; } = "";

    public bool IsActive => platform.IsBoostActive;
    public bool IsInactive => !IsActive;
    public string StateText => Loc.T(IsActive ? "boost.state.on" : "boost.state.off");
    public double NeedleAngle => IsActive ? 125 : -125;
    public string Description => Loc.T(IsActive ? "boost.on" : "boost.off");
    public string ButtonText => Loc.T(IsActive ? "boost.stop" : "boost.start");
    public bool NoApps => Apps.Count == 0;
    public bool NoServices => Services.Count == 0;
    private bool NotBusy => !IsBusy;

    public override async Task ActivateAsync()
    {
        if (IsBusy) return;
        try
        {
            var services = await platform.GetBoostServicesAsync();
            var apps = await platform.GetRunningAppsAsync();
            Services.Clear();
            foreach (var s in services)
            {
                var item = new CheckItem(s.DisplayName, Loc.T("svc." + s.Name), !settings.BoostKeep.Contains(s.Name), s.Name);
                item.PropertyChanged += (_, _) =>
                {
                    settings.BoostKeep.Remove(s.Name);
                    if (!item.IsChecked) settings.BoostKeep.Add(s.Name);
                    settings.Save();
                };
                Services.Add(item);
            }
            Apps.Clear();
            foreach (var a in apps) Apps.Add(new CheckItem(a.Title, $"{a.Name}  ·  {Size(a.MemoryBytes)}", false, a.ProcessId));
            OnPropertyChanged(string.Empty);

            var cleanup = await platform.Tools.AnalyzeCleanupAsync();
            var kept = Cleanup.Where(c => !c.IsChecked).Select(c => c.Value).ToHashSet();
            var first = Cleanup.Count == 0;
            Cleanup.Clear();
            // La corbeille peut contenir un fichier jeté par erreur : jamais cochée d'office.
            foreach (var c in cleanup) Cleanup.Add(new CheckItem(Loc.T("clean." + c.Key), Loc.T("clean.detail", Size(c.Bytes), c.Files), first ? c.Key != "bin" : !kept.Contains(c.Key), c.Key));
        }
        catch (Exception e) { Log.Error("Boost", e); }
        OnPropertyChanged(string.Empty);
    }

    private static string Size(long bytes) => bytes >= 1 << 30
        ? $"{(bytes / (double)(1 << 30)).ToString("0.0", Loc.Culture)} {Loc.T("unit.gb")}"
        : $"{(bytes / 1_048_576.0).ToString("N0", Loc.Culture)} {Loc.T("unit.mb")}";

    public override async void OnLanguageChanged() { if (Services.Count + Apps.Count > 0) await ActivateAsync(); base.OnLanguageChanged(); }

    [RelayCommand]
    private void Configure() => IsConfiguring = !IsConfiguring;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ToggleAsync()
    {
        IsBusy = true;
        try
        {
            var failed = IsActive
                ? await platform.StopBoostAsync()
                : await platform.StartBoostAsync([.. Services.Where(s => s.IsChecked).Select(s => (string)s.Value)],
                    [.. Apps.Where(a => a.IsChecked).Select(a => (int)a.Value)], HighPerformance);
            if (failed.Count > 0) await dialog.TellAsync(Title, Loc.T("boost.partial", string.Join(", ", failed)));
        }
        catch (Exception e)
        {
            Log.Error("Boost", e);
            await dialog.TellAsync(Loc.T("err.title"), e.Message);
        }
        finally { IsBusy = false; }
        await ActivateAsync();
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task CleanAsync()
    {
        string[] keys = [.. Cleanup.Where(c => c.IsChecked).Select(c => (string)c.Value)];
        if (keys.Length == 0) { CleanText = Loc.T("clean.nothing"); return; }
        if (keys.Contains("bin") && !await dialog.AskAsync(Loc.T("clean.bin.title"), Loc.T("clean.bin.text"), Loc.T("btn.delete"))) return;
        IsBusy = true;
        try { CleanText = Loc.T("clean.done", Size(await platform.Tools.CleanAsync(keys))); }
        catch (Exception e) { Log.Error("Nettoyage", e); await dialog.TellAsync(Loc.T("err.title"), e.Message); }
        finally { IsBusy = false; }
        await ActivateAsync();
    }
}

public sealed record InfoRow(string Label, string Value);
public sealed record InfoSection(string Title, string Icon, IReadOnlyList<InfoRow> Rows);

public sealed partial class HardwareViewModel : PageViewModel
{
    private readonly IPlatform _platform;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private IReadOnlyList<HardwareSection> _raw = [];
    private bool _reading;

    public HardwareViewModel(IPlatform platform) : base("nav.hardware", "chip")
    {
        _platform = platform;
        _timer.Tick += async (_, _) => await RefreshLiveAsync();
    }

    public ObservableCollection<InfoSection> Sections { get; } = [];
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial LiveStats? Live { get; set; }
    [ObservableProperty] public partial string CopyText { get; set; } = Loc.T("info.copy");

    public double CpuValue => Live?.CpuLoad ?? 0;
    public double GpuValue => Live?.GpuLoad ?? 0;
    public double MemoryValue => Live is { MemoryTotalGb: > 0 } l ? 100 * l.MemoryUsedGb / l.MemoryTotalGb : 0;
    public string CpuText => Percent(Live?.CpuLoad);
    public string GpuText => Percent(Live?.GpuLoad);
    public string MemoryText => Live is null ? "—" : Percent(MemoryValue);
    public string CpuDetail => Temperature(Live?.CpuTemp);
    public string GpuDetail => Temperature(Live?.GpuTemp);
    public string MemoryDetail => Live is null ? "" : Loc.T("live.used", Live.MemoryUsedGb, Live.MemoryTotalGb);

    private static string Percent(double? v) => v is null ? "—" : $"{v:0} %";
    private static string Temperature(double? v) => v is null ? Loc.T("live.notemp") : $"{v:0} °C";

    partial void OnLiveChanged(LiveStats? value) => OnPropertyChanged(string.Empty);

    public override async Task ActivateAsync()
    {
        CopyText = Loc.T("info.copy");
        if (_raw.Count == 0)
        {
            IsLoading = true;
            try { _raw = await _platform.GetHardwareAsync(); }
            catch (Exception e) { Log.Error("Infos PC", e); }
            IsLoading = false;
            Fill();
        }
        if (!IsSelected) return; // page quittée pendant la lecture
        _timer.Start();
        await RefreshLiveAsync();
    }

    public override void Deactivate() => _timer.Stop();
    public override void OnLanguageChanged() { Fill(); CopyText = Loc.T("info.copy"); base.OnLanguageChanged(); }

    private void Fill()
    {
        Sections.Clear();
        foreach (var s in _raw) Sections.Add(new InfoSection(Loc.T(s.TitleKey), s.Icon, [.. s.Rows.Select(r => new InfoRow(Loc.T(r.LabelKey), r.Value))]));
    }

    private async Task RefreshLiveAsync()
    {
        if (_reading) return;
        _reading = true;
        try { Live = await _platform.GetLiveStatsAsync(); }
        catch (Exception e) { Log.Error("Mesures", e); _timer.Stop(); }
        finally { _reading = false; }
    }

    [RelayCommand]
    private void Copy()
    {
        var text = new StringBuilder($"PilotePlus {AppInfo.Version}\r\n");
        foreach (var s in Sections)
        {
            text.Append("\r\n").Append(s.Title).Append("\r\n");
            foreach (var r in s.Rows) text.Append("  ").Append(r.Label).Append(" : ").Append(r.Value).Append("\r\n");
        }
        if (ClipboardHelper.Copy(text.ToString())) CopyText = Loc.T("info.copied");
    }
}

public sealed record BackupRow(DriverBackup Backup, string Name, string Detail);

public sealed partial class BackupsViewModel(IPlatform platform, DialogViewModel dialog) : PageViewModel("nav.backups", "history")
{
    public ObservableCollection<BackupRow> Rows { get; } = [];
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(DeleteCommand))]
    public partial bool IsBusy { get; set; }
    private bool NotBusy => !IsBusy;

    public override async Task ActivateAsync()
    {
        Rows.Clear();
        try
        {
            foreach (var b in await platform.GetBackupsAsync())
                Rows.Add(new BackupRow(b, b.DeviceName, Loc.T("bak.row", b.Version ?? "?", b.Created.ToString("g", Loc.Culture))));
        }
        catch (Exception e) { Log.Error("Sauvegardes", e); }
        IsEmpty = Rows.Count == 0;
    }

    public override async void OnLanguageChanged() { if (IsSelected) await ActivateAsync(); base.OnLanguageChanged(); }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task RestoreAsync(BackupRow row)
    {
        var b = row.Backup;
        if (!await dialog.AskAsync(Loc.T("bak.confirm.title"), Loc.T("bak.confirm.text", b.DeviceName, b.Version ?? "?"), Loc.T("bak.restore"))) return;
        IsBusy = true;
        InstallResult result;
        try { result = await platform.RestoreAsync(b); }
        finally { IsBusy = false; }
        if (!result.Success) await dialog.TellAsync(Loc.T("bak.failed"), result.Error ?? "");
        else if (!result.RebootRequired) await dialog.TellAsync(Loc.T("bak.done"), Loc.T("bak.done.text", b.DeviceName, b.Version ?? "?"));
        else if (await dialog.AskAsync(Loc.T("bak.done"), $"{Loc.T("sum.reboot")} {Loc.T("dlg.reboot.text")}", Loc.T("btn.restart"))) platform.Reboot();
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task DeleteAsync(BackupRow row)
    {
        var b = row.Backup;
        if (!await dialog.AskAsync(Loc.T("bak.delete.title"), Loc.T("bak.delete.text", b.DeviceName, b.Version ?? "?"), Loc.T("btn.delete"))) return;
        try { await platform.DeleteBackupAsync(b); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await dialog.TellAsync(Loc.T("err.title"), e.Message); }
        await ActivateAsync();
    }
}

public sealed record Choice(string Value, string Label)
{
    public override string ToString() => Label;
}
