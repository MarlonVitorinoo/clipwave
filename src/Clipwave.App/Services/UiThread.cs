using System.Windows;

namespace Clipwave.App.Services;

/// <summary>Runs work on the WPF dispatcher, inline when already there or when no app exists (tests).</summary>
public static class UiThread
{
    public static void Run(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
