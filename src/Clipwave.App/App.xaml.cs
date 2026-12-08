using System.Windows;
using System.Windows.Threading;
using Clipwave.App.Services;
using Clipwave.App.ViewModels;
using Clipwave.Core.Logging;
using Clipwave.Core.Storage;
using Microsoft.Extensions.DependencyInjection;
using System.IO;

namespace Clipwave.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private AppLogger? _logger;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var paths = AppPaths.Create();
            _services = BuildServices(paths);
            _logger = _services.GetRequiredService<AppLogger>();
            _logger.Info($"Clipwave starting; data dir {paths.Data}");

            DispatcherUnhandledException += OnDispatcherUnhandledException;

            var window = _services.GetRequiredService<MainWindow>();
            window.DataContext = _services.GetRequiredService<MainViewModel>();
            window.Show();
        }
        catch (Exception error)
        {
            MessageBox.Show(
                $"Não foi possível iniciar o Clipwave: {error.Message}",
                "Clipwave",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static ServiceProvider BuildServices(AppPaths paths)
    {
        var services = new ServiceCollection();

        services.AddSingleton(paths);
        services.AddSingleton(_ => new AppLogger(paths.Logs));
        services.AddSingleton<ISettingsStore>(_ => new SettingsStore(Path.Combine(paths.Settings, "settings.json")));
        services.AddSingleton<IClipStore>(_ => new ClipStore(new ClipStoreOptions
        {
            ClipsDir = paths.Clips,
            ThumbnailsDir = paths.Thumbnails,
            IndexFile = Path.Combine(paths.Data, "clips.json")
        }));

        // Pure DI: the shell is a desktop app, not a hosted service - no Microsoft.Extensions.Hosting needed.
        services.AddSingleton<AppState>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<NotificationService>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<OnboardingViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("Unhandled UI exception", e.Exception);
        MessageBox.Show(
            $"Algo deu errado, mas o app continua aberto.\n\n{e.Exception.Message}",
            "Clipwave",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.Info("Clipwave exiting");
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        _services?.Dispose();
        base.OnExit(e);
    }
}
