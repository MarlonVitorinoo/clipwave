using System.Windows;
using System.Windows.Controls;
using Clipwave.App.ViewModels;

namespace Clipwave.App.Views;

public partial class GamesView : UserControl
{
    public GamesView() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is GamesViewModel viewModel)
        {
            viewModel.Activate();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is GamesViewModel viewModel)
        {
            viewModel.Deactivate();
        }
    }
}
