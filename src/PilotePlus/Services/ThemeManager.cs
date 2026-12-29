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

    /// <summary>Rend la fenêtre principale translucide, de 0 (opaque) à 40 %.</summary>
    public static void SetTransparency(int percent)
    {
        if (Application.Current.MainWindow is not { } window || new WindowInteropHelper(window).Handle is var handle && handle == IntPtr.Zero) return;
        const int extendedStyle = -20;
        const long layered = 0x80000;
        var style = GetWindowLongPtr(handle, extendedStyle).ToInt64();
        SetWindowLongPtr(handle, extendedStyle, new IntPtr(percent > 0 ? style | layered : style & ~layered));
        if (percent > 0) SetLayeredWindowAttributes(handle, 0, (byte)(255 * (100 - Math.Min(percent, 40)) / 100), 2);
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial IntPtr GetWindowLongPtr(IntPtr window, int index);

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(IntPtr window, uint colorKey, byte alpha, uint flags);

    [System.Runtime.InteropServices.LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);
}
