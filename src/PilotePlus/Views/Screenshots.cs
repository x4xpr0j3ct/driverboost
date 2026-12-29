using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PilotePlus.ViewModels;

namespace PilotePlus.Views;

/// <summary>Enregistre une image de chaque page, avec les données de démonstration (option --screenshots dossier).</summary>
internal static class Screenshots
{
    public static async Task TakeAsync(Window window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        async Task Shot(string name)
        {
            await Task.Delay(400);
            var root = (FrameworkElement)window.Content;
            var image = new RenderTargetBitmap((int)(root.ActualWidth * 2), (int)(root.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            image.Render(root);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
            await using var file = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(file);
        }

        async Task Page(string key, string name)
        {
            await model.NavigateAsync(model.Pages.Single(p => p.TitleKey == key));
            await Shot(name);
        }

        await Shot("01-accueil");
        await model.Drivers.ScanCommand.ExecuteAsync(null);
        await Shot("02-mises-a-jour");
        // Second passage avec seulement la fin de la liste dépliée.
        var open = model.Drivers.Groups.Select(g => (Group: g, g.IsExpanded)).ToList();
        foreach (var g in model.Drivers.Groups) g.IsExpanded = g.TitleKey is "grp.uptodate";
        model.Drivers.Category = "drivers";
        await Shot("02b-suite");
        model.Drivers.Category = "";
        foreach (var (g, expanded) in open) g.IsExpanded = expanded;
        await model.Drivers.UpdateSelectedCommand.ExecuteAsync(null);
        await Shot("03-terminees");
        await Page("nav.boost", "04-boost");
        await Page("nav.tools", "05-outils");
        var tools = (ToolsViewModel)model.CurrentPage;
        foreach (var (key, name) in new[] { ("ghosts", "06-debranches"), ("sound", "07-son") })
        {
            await tools.OpenCommand.ExecuteAsync(tools.Repairs.Single(c => c.Key == key));
            if (key == "sound") await tools.RunCommand.ExecuteAsync(null);
            await Shot(name);
        }
        await Page("nav.hardware", "08-infos");
        await Page("nav.backups", "09-sauvegardes");
        for (var i = 0; i < 6; i++)
        {
            model.SettingsPage.Section = i;
            if (i == 5) model.SettingsPage.Schedule = "weekly";
            await Page("nav.settings", $"{10 + i}-reglages");
        }
        _ = model.Dialog.AskAsync(Services.Loc.T("dlg.norestore.title"), Services.Loc.T("dlg.norestore.text"), Services.Loc.T("btn.continue"));
        await Shot("16-dialogue");
    }
}
