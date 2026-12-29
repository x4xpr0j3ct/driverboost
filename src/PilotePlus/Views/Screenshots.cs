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

        await Shot("1-accueil");
        await model.Drivers.ScanCommand.ExecuteAsync(null);
        await Shot("2-pilotes");
        await model.Drivers.UpdateSelectedCommand.ExecuteAsync(null);
        await Shot("3-apres-mise-a-jour");
        foreach (var page in model.Pages.Skip(1))
        {
            await model.NavigateAsync(page);
            await Shot($"{model.Pages.ToList().IndexOf(page) + 3}-{page.Icon}");
        }
        _ = model.Dialog.AskAsync(Services.Loc.T("dlg.norestore.title"), Services.Loc.T("dlg.norestore.text"), Services.Loc.T("btn.continue"));
        await Shot("8-dialogue");
    }
}
