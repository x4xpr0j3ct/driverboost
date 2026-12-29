using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

public sealed partial class SettingsViewModel(IPlatform platform, Settings settings) : PageViewModel("nav.settings", "settings")
{
    public event Action? LanguageChanged;
    /// <summary>Un réglage qui modifie la liste des pilotes a changé.</summary>
    public event Action? ListChanged;

    [ObservableProperty] public partial int Section { get; set; }

    private void Save([System.Runtime.CompilerServices.CallerMemberName] string? name = null) { settings.Save(); OnPropertyChanged(name); }

    // ----- Général -----
    public IReadOnlyList<Choice> Themes => [new("auto", Loc.T("set.theme.auto")), new("light", Loc.T("set.theme.light")), new("dark", Loc.T("set.theme.dark"))];
    public IReadOnlyList<Choice> Languages => [new("auto", Loc.T("set.language.auto")), new("fr", "Français"), new("en", "English")];

    // Dans les listes, null signifie que la liste se recharge : on l'ignore.
    public string Theme
    {
        get => settings.Theme;
        set { if (value is null || value == settings.Theme) return; settings.Theme = value; Save(); ThemeManager.Apply(value); }
    }

    public string Language
    {
        get => settings.Language;
        set { if (value is null || value == settings.Language) return; settings.Language = value; settings.Save(); Loc.Instance.SetLanguage(value); LanguageChanged?.Invoke(); }
    }

    public bool CloseToTray { get => settings.CloseToTray; set { settings.CloseToTray = value; Save(); } }
    public bool RememberWindow { get => settings.RememberWindow; set { settings.RememberWindow = value; if (!value) settings.WindowBounds = null; Save(); } }
    public double Transparency { get => settings.Transparency; set { settings.Transparency = (int)Math.Clamp(value, 0, 40); Save(); ThemeManager.SetTransparency(settings.Transparency); } }

    // ----- Analyser -----
    public IReadOnlyList<Choice> Priorities => [new("newest", Loc.T("set.priority.newest")), new("stable", Loc.T("set.priority.stable"))];
    public string Priority
    {
        get => settings.StabilityFirst ? "stable" : "newest";
        set { if (value is null || value == Priority) return; settings.StabilityFirst = value == "stable"; Save(); ListChanged?.Invoke(); }
    }
    public bool ScanAtLaunch { get => settings.ScanAtLaunch; set { settings.ScanAtLaunch = value; Save(); } }
    public bool ScanComponents { get => settings.ScanComponents; set { settings.ScanComponents = value; Save(); } }
    public bool ScanApps { get => settings.ScanApps; set { settings.ScanApps = value; Save(); } }
    public bool ScanWindows { get => settings.ScanWindows; set { settings.ScanWindows = value; Save(); } }
    public bool WatchDevices { get => settings.WatchDevices; set { settings.WatchDevices = value; Save(); } }
    public bool WhqlOnly { get => settings.WhqlOnly; set { settings.WhqlOnly = value; Save(); } }

    // ----- Pilotes -----
    public bool CreateRestorePoint { get => settings.CreateRestorePoint; set { settings.CreateRestorePoint = value; Save(); } }
    public bool BackupDrivers { get => settings.BackupDrivers; set { settings.BackupDrivers = value; Save(); } }

    // ----- Ignorés -----
    public ObservableCollection<IgnoredDriver> Ignored { get; } = [];
    public bool NoIgnored => Ignored.Count == 0;

    // ----- Mode silencieux -----
    public bool SilentFullScreen { get => settings.SilentFullScreen; set { settings.SilentFullScreen = value; Save(); } }
    public ObservableCollection<string> SilentPrograms { get; } = [];
    public bool NoSilentPrograms => SilentPrograms.Count == 0;

    // ----- Planificateur -----
    public bool CanSchedule => platform.Tools.CanSchedule;
    public IReadOnlyList<Choice> Frequencies =>
        [new("never", Loc.T("sch.never")), new("daily", Loc.T("sch.daily")), new("weekly", Loc.T("sch.weekly")), new("monthly", Loc.T("sch.monthly"))];
    public IReadOnlyList<Choice> Days => [.. Enumerable.Range(1, 7).Select(d => new Choice((d % 7).ToString(), Loc.Culture.TextInfo.ToTitleCase(Loc.Culture.DateTimeFormat.GetDayName((DayOfWeek)(d % 7)))))];
    public IReadOnlyList<Choice> Hours => [.. Enumerable.Range(0, 24).Select(h => new Choice(h.ToString(), new DateTime(2026, 1, 1, h, 0, 0).ToString("t", Loc.Culture)))];
    public string Schedule { get => settings.Schedule; set { if (value is null || value == settings.Schedule) return; settings.Schedule = value; Save(); OnPropertyChanged(nameof(HasSchedule)); OnPropertyChanged(nameof(HasDay)); _ = ApplyScheduleAsync(); } }
    public string ScheduleDay { get => ((int)settings.ScheduleDay).ToString(); set { if (value is null || value == ScheduleDay) return; settings.ScheduleDay = (DayOfWeek)int.Parse(value); Save(); _ = ApplyScheduleAsync(); } }
    public string ScheduleHour { get => settings.ScheduleHour.ToString(); set { if (value is null || value == ScheduleHour) return; settings.ScheduleHour = int.Parse(value); Save(); _ = ApplyScheduleAsync(); } }
    public bool HasSchedule => settings.Schedule != "never";
    public bool HasDay => settings.Schedule == "weekly";
    [ObservableProperty] public partial string ScheduleError { get; set; } = "";

    private async Task ApplyScheduleAsync()
    {
        try { ScheduleError = await platform.Tools.SetScheduleAsync(settings.Schedule, settings.ScheduleDay, settings.ScheduleHour) ? "" : Loc.T("sch.error"); }
        catch (Exception e) { Log.Error("Planification", e); ScheduleError = Loc.T("sch.error"); }
    }

    // ----- À propos -----
    public string VersionText => Loc.T("set.version", AppInfo.Version);
    [ObservableProperty] public partial string UpdateText { get; set; } = "";

    public override Task ActivateAsync()
    {
        Ignored.Clear();
        foreach (var i in settings.Ignored) Ignored.Add(i);
        SilentPrograms.Clear();
        foreach (var p in settings.SilentPrograms) SilentPrograms.Add(p);
        UpdateText = "";
        OnPropertyChanged(nameof(NoIgnored));
        OnPropertyChanged(nameof(NoSilentPrograms));
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task UnignoreAsync(IgnoredDriver driver)
    {
        settings.Ignored.Remove(driver);
        settings.Save();
        await ActivateAsync();
        ListChanged?.Invoke();
    }

    [RelayCommand]
    private async Task AddSilentAsync()
    {
        var picker = new OpenFileDialog { Filter = Loc.T("sil.filter") + " (*.exe)|*.exe" };
        if (picker.ShowDialog() != true) return;
        var name = Path.GetFileName(picker.FileName);
        if (!settings.SilentPrograms.Contains(name, StringComparer.OrdinalIgnoreCase)) settings.SilentPrograms.Add(name);
        settings.Save();
        await ActivateAsync();
    }

    [RelayCommand]
    private async Task RemoveSilentAsync(string name)
    {
        settings.SilentPrograms.Remove(name);
        settings.Save();
        await ActivateAsync();
    }

    [RelayCommand]
    private async Task RecommendedAsync()
    {
        var d = new Settings();
        (CloseToTray, RememberWindow, Transparency) = (d.CloseToTray, d.RememberWindow, d.Transparency);
        (ScanAtLaunch, ScanComponents, ScanApps, ScanWindows, WatchDevices, WhqlOnly) = (d.ScanAtLaunch, d.ScanComponents, d.ScanApps, d.ScanWindows, d.WatchDevices, d.WhqlOnly);
        (CreateRestorePoint, BackupDrivers, SilentFullScreen) = (d.CreateRestorePoint, d.BackupDrivers, d.SilentFullScreen);
        Priority = "newest";
        // Le thème, la langue, les listes et la planification sont des choix personnels : on n'y touche pas.
        await ActivateAsync();
        UpdateText = "";
    }

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        var version = await platform.CheckAppUpdateAsync();
        UpdateText = version is null ? Loc.T("set.uptodate") : Loc.T("set.newversion", version);
        if (version is not null) Shell.OpenUrl(AppInfo.ReleasesPage);
    }

    [RelayCommand]
    private static void OpenLog() { if (File.Exists(AppPaths.LogFile)) Shell.OpenUnelevated(AppPaths.LogFile); }
}
