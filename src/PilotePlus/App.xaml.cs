using System.Windows;
using PilotePlus.Services;
using PilotePlus.ViewModels;
using PilotePlus.Views;

namespace PilotePlus;

public partial class App : Application
{
    private Mutex? _single;
    private IPlatform? _platform;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) =>
        {
            Log.Error("Erreur inattendue", x.Exception);
            MessageBox.Show(x.Exception.Message, "PilotePlus " + AppInfo.Version, MessageBoxButton.OK, MessageBoxImage.Error);
            x.Handled = true;
        };

        var captures = Option(e.Args, "--screenshots");
        var demo = captures is not null || e.Args.Contains("--demo");
        Settings.Persist = !demo;
        var settings = Settings.Load();
        settings.Theme = Option(e.Args, "--theme") ?? settings.Theme;
        settings.Language = Option(e.Args, "--lang") ?? settings.Language;
        Loc.Instance.SetLanguage(settings.Language);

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
                await Diagnostic.RunAsync(report, e.Args.Contains("--self-test"));
                Shutdown();
                return;
            }
            // Deux installations de pilotes en même temps se gêneraient.
            _single = new Mutex(true, @"Global\PilotePlus", out var first);
            if (!first) { Shutdown(); return; }
            AppPaths.Prepare();
            Log.Info($"PilotePlus {AppInfo.Version} démarré");
        }

        ThemeManager.Initialize(settings.Theme);
        _platform = demo ? new DemoPlatform(captures is null ? 700 : 150) : new WindowsPlatform();
        var model = new MainViewModel(_platform, settings);
        var window = new MainWindow { DataContext = model };
        MainWindow = window;
        window.Show();

        if (captures is not null)
        {
            await Screenshots.TakeAsync(window, model, captures);
            Shutdown();
            return;
        }
        await model.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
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
