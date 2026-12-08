using System.Windows;
using System.Windows.Controls;
using Clipwave.App.ViewModels;

namespace Clipwave.App.Views;

public partial class HomeView : UserControl
{
    private IDisposable? _foregroundWatch;

    public HomeView() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_foregroundWatch is null && DataContext is HomeViewModel viewModel)
        {
            _foregroundWatch = viewModel.WatchForeground();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _foregroundWatch?.Dispose();
        _foregroundWatch = null;
    }
}
