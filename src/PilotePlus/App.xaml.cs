using System.ComponentModel;
using System.Windows;
using PilotePlus.Services;
using PilotePlus.ViewModels;
using PilotePlus.Views;

namespace PilotePlus;

public partial class App : Application
{
    private readonly Signals _signals = new();
    private Mutex? _single;
    private IPlatform? _platform;
    private Settings _settings = null!;
    private MainViewModel _model = null!;
    private MainWindow _window = null!;
    private Tray? _tray;
    private bool _quitting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, x) =>
        {
            Log.Error("Erreur inattendue", x.Exception);
            MessageBox.Show(x.Exception.Message, "PilotePlus " + AppInfo.Version, MessageBoxButton.OK, MessageBoxImage.Error);
            x.Handled = true;
        };

        var captures = Option(e.Args, "--screenshots");
        var demo = captures is not null || e.Args.Contains("--demo");
        var scheduled = e.Args.Contains("--scheduled");
        Settings.Persist = !demo;
        _settings = Settings.Load();
        _settings.Theme = Option(e.Args, "--theme") ?? _settings.Theme;
        _settings.Language = Option(e.Args, "--lang") ?? _settings.Language;
        Loc.Instance.SetLanguage(_settings.Language);

        if (!demo)
        {
            if (e.Args.Contains("--stop-boost")) // appelé par le désinstallateur
            {
                AppPaths.Prepare();
                await BoostManager.StopAsync();
                Shutdown();
                return;
            }
            if (Option(e.Args, "--diagnostic") is { } report)
            {
                AppPaths.Prepare();
                await Diagnostic.RunAsync(report, e.Args.Contains("--self-test") && Environment.GetEnvironmentVariable("CI") == "true");
                Shutdown();
                return;
            }
            // Deux installations de pilotes en même temps se gêneraient : on réveille plutôt la fenêtre existante.
            _single = new Mutex(true, @"Global\PilotePlus", out var first);
            if (!first)
            {
                Signals.Send(scheduled ? "Scan" : "Show");
                Shutdown();
                return;
            }
            AppPaths.Prepare();
            Log.Info($"PilotePlus {AppInfo.Version} démarré");
        }

        ThemeManager.Initialize(_settings.Theme);
        _platform = demo ? new DemoPlatform(captures is null ? 700 : 150) : new WindowsPlatform();
        _model = new MainViewModel(_platform, _settings);
        _window = new MainWindow { DataContext = _model };
        MainWindow = _window;
        _window.Closing += OnWindowClosing;
        _window.SourceInitialized += (_, _) => { if (_settings.Transparency > 0) ThemeManager.SetTransparency(_settings.Transparency); };

        if (captures is not null)
        {
            _window.Show();
            await Screenshots.TakeAsync(_window, _model, captures);
            Shutdown();
            return;
        }
        if (demo) { _window.Show(); return; }

        _tray = new Tray(_settings, ShowWindow, () => { ShowWindow(); StartScan(); }, () => _ = QuitAsync());
        _signals.On("Show", ShowWindow);
        _signals.On("Scan", () => _ = ScanInBackgroundAsync());
        _signals.On("Quit", () => _ = QuitAsync());

        if (scheduled)
        {
            await ScanInBackgroundAsync();
            // Personne n'a ouvert la fenêtre et rien n'est à signaler : inutile de rester en mémoire.
            if (_model.Drivers.Pending == 0 && !_window.IsVisible) Shutdown();
            return;
        }

        RestoreBounds();
        ShowWindow();
        var watcher = new DeviceWatcher(_platform.Tools, _settings, name =>
            _tray?.Notify(Loc.T("tray.device"), Loc.T("tray.device.text", name), () => { ShowWindow(); StartScan(); }));
        _window.DevicesChanged += watcher.OnDevicesChanged;
        _model.Drivers.Finished += () => { if (!_window.IsVisible) _tray?.Notify("PilotePlus", Loc.T("tray.finished"), ShowWindow); };
        if (_settings.ScanAtLaunch) StartScan();
        // La désinstallation efface la tâche mais garde les réglages : on la recrée au besoin.
        if (_settings.Schedule != "never" && _platform.Tools.CanSchedule)
            _ = _platform.Tools.SetScheduleAsync(_settings.Schedule, _settings.ScheduleDay, _settings.ScheduleHour);
        await _model.StartAsync();
    }

    private void StartScan()
    {
        if (!_model.Drivers.IsBusy) _model.Drivers.ScanCommand.Execute(null);
    }

    private async Task ScanInBackgroundAsync()
    {
        if (_model.Drivers.IsBusy) return;
        await _model.Drivers.ScanAsync();
        if (_model.Drivers.Pending > 0 && !_window.IsActive)
            _tray?.Notify(_model.Drivers.Summary, Loc.T("tray.found"), ShowWindow);
    }

    private void ShowWindow()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        SaveBounds();
        if (_quitting || _tray is null) { if (!_quitting) Shutdown(); return; }
        e.Cancel = true;
        if (!_settings.CloseToTray) { _ = QuitAsync(); return; }
        _window.Hide();
        if (_settings.TrayExplained) return;
        _settings.TrayExplained = true;
        _settings.Save();
        _tray.Notify("PilotePlus", Loc.T("tray.still"));
    }

    private async Task QuitAsync()
    {
        if (_model.Drivers.IsUpdating) // couper une installation de pilote pourrait bloquer Windows
        {
            ShowWindow();
            await _model.Dialog.TellAsync(Loc.T("dlg.busy.title"), Loc.T("dlg.busy.text"));
            return;
        }
        SaveBounds();
        _quitting = true;
        Shutdown();
    }

    private void SaveBounds()
    {
        if (!_settings.RememberWindow || !_window.IsVisible || _window.RestoreBounds is not { IsEmpty: false } b) return;
        _settings.WindowBounds = [b.Left, b.Top, b.Width, b.Height];
        _settings.Save();
    }

    private void RestoreBounds()
    {
        if (!_settings.RememberWindow || _settings.WindowBounds is not { Length: 4 } b) return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // Un écran a pu être débranché : la barre de titre doit rester accessible.
        if (!screen.Contains(new Point(b[0] + 100, b[1] + 20))) return;
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        (_window.Left, _window.Top, _window.Width, _window.Height) = (b[0], b[1], Math.Max(b[2], _window.MinWidth), Math.Max(b[3], _window.MinHeight));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _signals.Dispose();
        _tray?.Dispose();
        _platform?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
