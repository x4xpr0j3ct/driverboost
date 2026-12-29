using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IPlatform _platform;

    public MainViewModel(IPlatform platform, Settings settings)
    {
        _platform = platform;
        Drivers = new DriversViewModel(platform, settings, Dialog);
        var tools = new ToolsViewModel(platform, Dialog);
        SettingsPage = new SettingsViewModel(platform, settings);
        Pages = [Drivers, new BoostViewModel(platform, settings, Dialog), tools, new HardwareViewModel(platform), new BackupsViewModel(platform, Dialog), SettingsPage];
        tools.PageRequested += key => _ = NavigateAsync(Pages.Single(p => p.TitleKey == key));
        SettingsPage.LanguageChanged += () => { foreach (var p in Pages) p.OnLanguageChanged(); OnPropertyChanged(nameof(UpdateBanner)); };
        SettingsPage.ListChanged += Drivers.Rebuild;
        CurrentPage = Drivers;
        Drivers.IsSelected = true;
    }

    public DialogViewModel Dialog { get; } = new();
    public DriversViewModel Drivers { get; }
    public SettingsViewModel SettingsPage { get; }
    public IReadOnlyList<PageViewModel> Pages { get; }
    public string Version => "v" + AppInfo.Version;
    public bool IsDemo => _platform.IsDemo;

    [ObservableProperty] public partial PageViewModel CurrentPage { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateBanner), nameof(HasUpdate))]
    public partial string? NewVersion { get; set; }
    public bool HasUpdate => NewVersion is not null;
    public string UpdateBanner => NewVersion is null ? "" : Loc.T("set.newversion", NewVersion);

    public async Task StartAsync() => NewVersion = await _platform.CheckAppUpdateAsync();

    [RelayCommand]
    public async Task NavigateAsync(PageViewModel page)
    {
        if (page == CurrentPage) return;
        CurrentPage.Deactivate();
        CurrentPage.IsSelected = false;
        page.IsSelected = true;
        CurrentPage = page;
        await page.ActivateAsync();
    }

    [RelayCommand]
    private static void OpenReleases() => Shell.OpenUrl(AppInfo.ReleasesPage);
}
