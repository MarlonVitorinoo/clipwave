using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clipwave.App.Controls;

/// <summary>Square button whose content is a vector path (no icon font, no web assets).</summary>
public sealed class IconButton : Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(IconButton), new PropertyMetadata(null));

    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
}
