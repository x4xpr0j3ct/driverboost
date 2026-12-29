using System.ComponentModel;
using System.Windows;
using PilotePlus.Services;
using PilotePlus.ViewModels;

namespace PilotePlus.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.StyleFrame(this);
        // Agrandie, une fenêtre sans cadre déborde de l'écran : on compense.
        StateChanged += (_, _) => Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is MainViewModel { Drivers.IsUpdating: true } model)
        {
            e.Cancel = true;
            _ = model.Dialog.TellAsync(Loc.T("dlg.busy.title"), Loc.T("dlg.busy.text"));
        }
    }

    private void OnDialogShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            Dispatcher.BeginInvoke(() => (DialogCancel.IsVisible ? DialogCancel : DialogAccept).Focus());
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
