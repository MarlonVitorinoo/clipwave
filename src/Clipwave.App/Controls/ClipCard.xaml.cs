using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Clipwave.Core.Models;

namespace Clipwave.App.Controls;

public partial class ClipCard : UserControl
{
    public static readonly DependencyProperty ClipItemProperty =
        DependencyProperty.Register(nameof(ClipItem), typeof(ClipMeta), typeof(ClipCard), new PropertyMetadata(null));

    public static readonly DependencyProperty OpenCommandProperty =
        DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(ClipCard), new PropertyMetadata(null));

    public static readonly DependencyProperty ToggleFavoriteCommandProperty =
        DependencyProperty.Register(nameof(ToggleFavoriteCommand), typeof(ICommand), typeof(ClipCard), new PropertyMetadata(null));

    public static readonly DependencyProperty DeleteCommandProperty =
        DependencyProperty.Register(nameof(DeleteCommand), typeof(ICommand), typeof(ClipCard), new PropertyMetadata(null));

    public static readonly DependencyProperty ThumbnailSourceProperty =
        DependencyProperty.Register(nameof(ThumbnailSource), typeof(ImageSource), typeof(ClipCard), new PropertyMetadata(null));

    public ClipCard() => InitializeComponent();

    public ClipMeta? ClipItem
    {
        get => (ClipMeta?)GetValue(ClipItemProperty);
        set => SetValue(ClipItemProperty, value);
    }

    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    public ICommand? ToggleFavoriteCommand
    {
        get => (ICommand?)GetValue(ToggleFavoriteCommandProperty);
        set => SetValue(ToggleFavoriteCommandProperty, value);
    }

    public ICommand? DeleteCommand
    {
        get => (ICommand?)GetValue(DeleteCommandProperty);
        set => SetValue(DeleteCommandProperty, value);
    }

    /// <summary>Optional cover image; the gradient placeholder stays when it is null.</summary>
    public ImageSource? ThumbnailSource
    {
        get => (ImageSource?)GetValue(ThumbnailSourceProperty);
        set => SetValue(ThumbnailSourceProperty, value);
    }
}
