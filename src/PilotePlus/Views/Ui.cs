using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace PilotePlus.Views;

/// <summary>Icône au trait. Son nom correspond à une ressource « Icon.nom ».</summary>
public sealed class Icon : Viewbox
{
    private readonly Path _path = new()
    {
        StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };

    static Icon()
    {
        // Valeurs par défaut, et non locales : un modèle XAML peut ainsi choisir une autre taille.
        WidthProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(20.0));
        HeightProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(20.0));
    }

    public Icon()
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(_path);
        Child = canvas;
        _path.SetBinding(Shape.StrokeProperty, new Binding { Source = this, Path = new PropertyPath(TextElement.ForegroundProperty) });
    }

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(Icon),
        new PropertyMetadata(null, (o, e) => ((Icon)o)._path.Data = e.NewValue is string k ? Application.Current.TryFindResource("Icon." + k) as Geometry : null));

    public string? Kind { get => (string?)GetValue(KindProperty); set => SetValue(KindProperty, value); }
}

/// <summary>Ouvre le menu d'un bouton au clic gauche, donc aussi au clavier.</summary>
public static class ClickMenu
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(ClickMenu),
        new PropertyMetadata(false, (o, e) =>
        {
            if (o is Button b && e.NewValue is true)
                b.Click += (_, _) =>
                {
                    if (b.ContextMenu is not { } menu) return;
                    menu.PlacementTarget = b;
                    menu.Placement = PlacementMode.Bottom;
                    menu.IsOpen = true;
                };
        }));

    public static bool GetEnabled(DependencyObject o) => (bool)o.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject o, bool value) => o.SetValue(EnabledProperty, value);
}

/// <summary>Visible si la valeur est vraie ou non vide. Paramètre « not » : l'inverse. « keep » : garde la place.</summary>
public sealed class ShowConverter : IValueConverter
{
    public object Convert(object? value, Type type, object? parameter, CultureInfo culture)
    {
        var show = value switch { bool b => b, string s => s.Length > 0, null => false, _ => true };
        return show ^ (parameter as string == "not") ? Visibility.Visible
            : parameter as string == "keep" ? Visibility.Hidden : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
