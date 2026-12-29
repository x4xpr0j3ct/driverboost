using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace PilotePlus.Services;

public static partial class ThemeManager
{
    private static string _theme = "auto";

    public static void Initialize(string theme)
    {
        Apply(theme);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _theme == "auto")
                Application.Current?.Dispatcher.BeginInvoke(() => Apply("auto"));
        };
    }

    public static void Apply(string theme)
    {
        _theme = theme;
        var dark = theme == "dark" || (theme == "auto" && WindowsIsDark());
        // Le premier dictionnaire d'App.xaml contient les couleurs.
        Application.Current.Resources.MergedDictionaries[0] =
            new ResourceDictionary { Source = new Uri($"/PilotePlus;component/Themes/{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
        foreach (Window w in Application.Current.Windows) StyleFrame(w, dark);
    }

    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    public static void StyleFrame(Window window, bool? dark = null)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var useDark = (dark ?? (_theme == "dark" || (_theme == "auto" && WindowsIsDark()))) ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20, in useDark, sizeof(int)); // bordure sombre
        var round = 2;
        _ = DwmSetWindowAttribute(handle, 33, in round, sizeof(int));   // coins arrondis, Windows 11
    }

    [System.Runtime.InteropServices.LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);
}
