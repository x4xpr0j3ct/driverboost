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

public sealed partial class BoostViewModel(IPlatform platform, DialogViewModel dialog) : PageViewModel("nav.boost", "gauge")
{
    public ObservableCollection<CheckItem> Services { get; } = [];
    public ObservableCollection<CheckItem> Apps { get; } = [];

    [ObservableProperty] public partial bool HighPerformance { get; set; } = true;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    public partial bool IsBusy { get; set; }

    public bool IsActive => platform.IsBoostActive;
    public bool IsInactive => !IsActive;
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
            // L'imprimante reste active par défaut ; les applications sont toujours au choix de l'utilisateur.
            foreach (var s in services) Services.Add(new CheckItem(s.DisplayName, Loc.T("svc." + s.Name), s.Name != "Spooler", s.Name));
            Apps.Clear();
            foreach (var a in apps) Apps.Add(new CheckItem(a.Title, $"{a.Name}  ·  {(a.MemoryBytes / 1_048_576.0).ToString("N0", Loc.Culture)} {Loc.T("unit.mb")}", false, a.ProcessId));
        }
        catch (Exception e) { Log.Error("Boost", e); }
        OnPropertyChanged(string.Empty);
    }

    public override async void OnLanguageChanged() { if (Services.Count + Apps.Count > 0) await ActivateAsync(); base.OnLanguageChanged(); }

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

public sealed partial class SettingsViewModel(IPlatform platform, Settings settings) : PageViewModel("nav.settings", "settings")
{
    public event Action? LanguageChanged;
    public event Action? IgnoredChanged;

    public IReadOnlyList<Choice> Themes =>
        [new("auto", Loc.T("set.theme.auto")), new("light", Loc.T("set.theme.light")), new("dark", Loc.T("set.theme.dark"))];
    public IReadOnlyList<Choice> Languages => [new("auto", Loc.T("set.language.auto")), new("fr", "Français"), new("en", "English")];
    public ObservableCollection<IgnoredDriver> Ignored { get; } = [];
    public bool NoIgnored => Ignored.Count == 0;
    public string VersionText => Loc.T("set.version", AppInfo.Version);
    [ObservableProperty] public partial string UpdateText { get; set; } = "";

    public string Theme
    {
        get => settings.Theme;
        set
        {
            if (value is null || value == settings.Theme) return; // null : la liste se recharge
            settings.Theme = value;
            settings.Save();
            ThemeManager.Apply(value);
        }
    }

    public string Language
    {
        get => settings.Language;
        set
        {
            if (value is null || value == settings.Language) return;
            settings.Language = value;
            settings.Save();
            Loc.Instance.SetLanguage(value);
            LanguageChanged?.Invoke();
        }
    }

    public bool CreateRestorePoint { get => settings.CreateRestorePoint; set { settings.CreateRestorePoint = value; settings.Save(); OnPropertyChanged(); } }
    public bool BackupDrivers { get => settings.BackupDrivers; set { settings.BackupDrivers = value; settings.Save(); OnPropertyChanged(); } }

    public override Task ActivateAsync()
    {
        Ignored.Clear();
        foreach (var i in settings.Ignored) Ignored.Add(i);
        UpdateText = "";
        OnPropertyChanged(nameof(NoIgnored));
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task UnignoreAsync(IgnoredDriver driver)
    {
        settings.Ignored.Remove(driver);
        settings.Save();
        await ActivateAsync();
        IgnoredChanged?.Invoke();
    }

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        var version = await platform.CheckAppUpdateAsync();
        UpdateText = version is null ? Loc.T("set.uptodate") : Loc.T("set.newversion", version);
        if (version is not null) Shell.OpenUrl(AppInfo.ReleasesPage);
    }

    [RelayCommand]
    private static void OpenLog()
    {
        if (File.Exists(AppPaths.LogFile)) Shell.OpenUnelevated(AppPaths.LogFile);
    }
}
