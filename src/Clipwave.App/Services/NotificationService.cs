using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace Clipwave.App.Services;

public enum ToastKind
{
    Info,
    Success,
    Warning,
    Error
}

public sealed record Toast(ToastKind Kind, string Message);

/// <summary>In-app toasts: pushed to the shell, auto-dismissed after a few seconds.</summary>
public sealed class NotificationService
{
    public ObservableCollection<Toast> Items { get; } = new();

    public void Notify(string message, ToastKind kind = ToastKind.Info)
    {
        var toast = new Toast(kind, message);
        Items.Add(toast);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Items.Remove(toast);
        };
        timer.Start();
    }
}
