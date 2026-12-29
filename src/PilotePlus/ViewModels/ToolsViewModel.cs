using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PilotePlus.Core;
using PilotePlus.Services;

namespace PilotePlus.ViewModels;

public sealed partial class ToolCard(string key, string icon) : ObservableObject
{
    public string Key { get; } = key;
    public string Icon { get; } = icon;
    public string Title => Loc.T("tool." + Key);
    [ObservableProperty] public partial string Badge { get; set; } = "";
    public void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>Écran d'un outil : explication, éventuelle liste à cocher, bouton, puis compte rendu.</summary>
public sealed partial class ToolPanel(string key) : ObservableObject
{
    public string Key { get; } = key;
    public string Title => Loc.T("tool." + Key);
    public string Text => Loc.T($"tool.{Key}.text");
    public string EmptyText => Loc.T($"tool.{Key}.empty");
    public string ActionText => Loc.T($"tool.{Key}.run");
    public string ExtraText => Key == "offline" ? Loc.T("tool.offline.export") : "";
    /// <summary>Vrai si l'outil travaille sur une liste choisie par l'utilisateur.</summary>
    public bool HasList => Key is "ghosts" or "devices" or "drivers" or "resolution" or "dll";

    public ObservableCollection<CheckItem> Items { get; } = [];
    public ObservableCollection<ToolLine> Lines { get; } = [];
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial bool NeedsReboot { get; set; }
    public bool IsEmpty => HasList && IsLoaded && Items.Count == 0;
    public bool CanRun => !IsBusy && (!HasList || Items.Any(i => i.IsChecked));

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed partial class ToolsViewModel : PageViewModel
{
    private readonly IPlatform _platform;
    private readonly DialogViewModel _dialog;

    public ToolsViewModel(IPlatform platform, DialogViewModel dialog) : base("nav.tools", "tools") => (_platform, _dialog) = (platform, dialog);

    /// <summary>L'outil est une autre page du programme.</summary>
    public event Action<string>? PageRequested;

    public IReadOnlyList<ToolCard> Repairs { get; } =
        [new("sound", "mute"), new("network", "network"), new("resolution", "resolution"), new("devices", "usb"), new("drivers", "tools"), new("dll", "gamepad"), new("ghosts", "unplug")];
    public IReadOnlyList<ToolCard> Others { get; } =
        [new("backups", "history"), new("offline", "box"), new("hardware", "chip"), new("recorder", "record")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome))]
    public partial ToolPanel? Panel { get; set; }
    public bool IsHome => Panel is null;

    public override async Task ActivateAsync()
    {
        if (Panel is not null) return;
        try
        {
            var ghosts = (await _platform.Tools.GetGhostDevicesAsync()).Count;
            Repairs.Single(c => c.Key == "ghosts").Badge = ghosts > 0 ? Loc.N("tool.count", ghosts) : "";
            var broken = (await _platform.Tools.GetDevicesAsync()).Count(d => d.HasProblem);
            Repairs.Single(c => c.Key == "devices").Badge = broken > 0 ? Loc.N("tool.count", broken) : "";
        }
        catch (Exception e) { Log.Error("Outils", e); }
    }

    public override void OnLanguageChanged()
    {
        foreach (var c in Repairs.Concat(Others)) c.Refresh();
        Panel?.Refresh();
        base.OnLanguageChanged();
    }

    [RelayCommand]
    public async Task OpenAsync(ToolCard card)
    {
        switch (card.Key)
        {
            case "backups" or "hardware": PageRequested?.Invoke("nav." + card.Key); return;
            case "recorder": _platform.Tools.OpenScreenRecorder(); return;
        }
        var panel = new ToolPanel(card.Key);
        Panel = panel;
        await LoadAsync(panel);
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        if (Panel?.IsBusy == true) return;
        Panel = null;
        await ActivateAsync();
    }

    private async Task LoadAsync(ToolPanel panel)
    {
        var tools = _platform.Tools;
        panel.IsBusy = panel.HasList;
        panel.Refresh();
        try
        {
            IEnumerable<CheckItem> items = panel.Key switch
            {
                "ghosts" => (await tools.GetGhostDevicesAsync()).Select(g => new CheckItem(g.Name, g.ClassName, true, g)),
                "devices" => (await tools.GetDevicesAsync()).Where(d => d.HasProblem).Select(d => new CheckItem(d.Name, Loc.T("row.error", d.ErrorCode), true, d)),
                "drivers" => (await tools.GetDevicesAsync()).Where(d => d.IsThirdPartyDriver).OrderBy(d => d.Name)
                    .Select(d => new CheckItem(d.Name, $"{d.DriverVersion}  ·  {d.DriverDate?.ToString("d", Loc.Culture)}", false, d)),
                "dll" => (await tools.GetMissingComponentsAsync()).Select(c => new CheckItem(c.Name, Loc.T("row.available", c.Version), true, c)),
                "resolution" => tools.GetDisplays().Where(d => d.IsWrong)
                    .Select(d => new CheckItem(d.Name, Loc.T("res.detail", d.Width, d.Height, d.BestWidth, d.BestHeight, d.BestFrequency), true, d)),
                _ => [],
            };
            panel.Items.Clear();
            foreach (var i in items)
            {
                i.PropertyChanged += (_, _) => panel.Refresh();
                panel.Items.Add(i);
            }
        }
        catch (Exception e)
        {
            Log.Error("Outil " + panel.Key, e);
            await _dialog.TellAsync(Loc.T("err.title"), e.Message);
        }
        (panel.IsBusy, panel.IsLoaded) = (false, true);
        panel.Refresh();
    }

    [RelayCommand]
    private Task RunAsync() => ExecuteAsync(Panel!, Panel!.Key);

    [RelayCommand]
    private Task RunExtraAsync() => ExecuteAsync(Panel!, "export");

    [RelayCommand]
    private async Task RebootAsync()
    {
        if (await _dialog.AskAsync(Loc.T("dlg.reboot.title"), Loc.T("dlg.reboot.text"), Loc.T("btn.restart"))) _platform.Reboot();
    }

    private async Task ExecuteAsync(ToolPanel panel, string action)
    {
        if (panel.IsBusy) return;
        // Ces deux outils coupent la connexion ou retirent des pilotes : on prévient avant.
        if (action is "network" or "drivers" && !await _dialog.AskAsync(panel.Title, Loc.T($"tool.{action}.confirm"), Loc.T("btn.continue2"))) return;

        string? folder = null;
        if (action is "offline" or "export")
        {
            var picker = new OpenFolderDialog { Title = Loc.T($"tool.{action}.folder") };
            if (picker.ShowDialog() != true) return;
            folder = picker.FolderName;
        }

        panel.IsBusy = true;
        panel.Lines.Clear();
        panel.Refresh();
        var tools = _platform.Tools;
        List<T> Checked<T>() => [.. panel.Items.Where(i => i.IsChecked).Select(i => i.Value).OfType<T>()];
        try
        {
            var report = action switch
            {
                "sound" => await tools.FixSoundAsync(),
                "network" => await tools.FixNetworkAsync(),
                "devices" => await tools.FixDevicesAsync(Checked<Device>()),
                "drivers" => await tools.RemoveDriversAsync(Checked<Device>()),
                "ghosts" => await tools.RemoveGhostDevicesAsync(Checked<GhostDevice>()),
                "offline" => await tools.InstallFromFolderAsync(folder!),
                "export" => await tools.ExportDriversAsync(folder!),
                "dll" => await InstallComponentsAsync(Checked<CatalogComponent>()),
                "resolution" => await FixResolutionAsync(Checked<DisplayState>()),
                _ => new ToolReport([]),
            };
            foreach (var l in report.Lines) panel.Lines.Add(l);
            panel.NeedsReboot |= report.RebootRequired;
        }
        catch (Exception e)
        {
            Log.Error("Outil " + action, e);
            panel.Lines.Add(new ToolLine(e.Message, false));
        }
        panel.IsBusy = false;
        if (panel.HasList) await LoadAsync(panel);
        panel.Refresh();
    }

    private async Task<ToolReport> InstallComponentsAsync(IReadOnlyList<CatalogComponent> components)
    {
        var lines = new List<ToolLine>();
        var reboot = false;
        foreach (var c in components)
        {
            var result = await _platform.InstallComponentAsync(c, new Progress<InstallStep>(), CancellationToken.None);
            lines.Add(new ToolLine(result.Success ? c.Name : $"{c.Name} : {result.Error}", result.Success));
            reboot |= result.RebootRequired;
        }
        return new ToolReport(lines, reboot);
    }

    private async Task<ToolReport> FixResolutionAsync(IReadOnlyList<DisplayState> displays)
    {
        var lines = new List<ToolLine>();
        foreach (var d in displays)
        {
            if (!_platform.Tools.TryBestResolution(d)) { lines.Add(new ToolLine(Loc.T("res.failed", d.Name), false)); continue; }
            // Si l'image a disparu, l'utilisateur ne peut pas répondre : l'ancien réglage revient tout seul.
            var keep = await _dialog.AskAsync(Loc.T("res.keep.title"), Loc.T("res.keep.text"), Loc.T("res.keep"), TimeSpan.FromSeconds(15));
            if (keep) _platform.Tools.KeepResolution(d); else _platform.Tools.RevertResolution();
            lines.Add(new ToolLine(Loc.T(keep ? "res.done" : "res.reverted", d.Name), keep));
        }
        return new ToolReport(lines);
    }
}
