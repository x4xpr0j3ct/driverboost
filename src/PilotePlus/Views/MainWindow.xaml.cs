using System.Windows;
using System.Windows.Interop;
using PilotePlus.Services;

namespace PilotePlus.Views;

public partial class MainWindow : Window
{
    private const int DeviceChange = 0x219;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            ThemeManager.StyleFrame(this);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (message == DeviceChange) DevicesChanged?.Invoke();
                return IntPtr.Zero;
            });
        };
        // Agrandie, une fenêtre sans cadre déborde de l'écran : on compense.
        StateChanged += (_, _) => Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
    }

    /// <summary>Un appareil a été branché ou débranché.</summary>
    public event Action? DevicesChanged;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
    private void OnDialogShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            Dispatcher.BeginInvoke(() => (DialogCancel.IsVisible ? DialogCancel : DialogAccept).Focus());
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
