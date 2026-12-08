namespace Clipwave.App.Services;

/// <summary>Single navigation point: view models request a destination, the shell swaps the content.</summary>
public sealed class NavigationService
{
    public event Action<object>? Navigated;

    public void Navigate(object viewModel) => Navigated?.Invoke(viewModel);
}
