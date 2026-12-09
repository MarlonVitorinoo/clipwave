using System.Windows;
using System.Windows.Threading;
using Clipwave.App.Services;
using Clipwave.App.ViewModels;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing;
using Clipwave.Core.Editing.Playback;
using Clipwave.Core.Editing.Render;
using Clipwave.Core.Logging;
using Clipwave.Core.Storage;
using Clipwave.Core.Updates;
using Microsoft.Extensions.DependencyInjection;
using System.IO;

namespace Clipwave.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private AppLogger? _logger;
    private TrayService? _tray;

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
            if (!_services.GetRequiredService<ISettingsStore>().Current.Ui.OnboardingDone)
            {
                // First run: the tour is the landing page until it is finished or skipped.
                _services.GetRequiredService<NavigationService>().Navigate(_services.GetRequiredService<OnboardingViewModel>());
            }

            window.Show();

            // Update check runs in the background after the shell is up; it never blocks startup.
            _ = _services.GetRequiredService<UpdateCoordinator>().CheckAsync(manual: false);

            var capture = _services.GetRequiredService<CaptureCoordinator>();
            _tray = new TrayService(capture, ShowMainWindow, () => Shutdown());
            try
            {
                capture.Initialize();
            }
            catch (Exception error)
            {
                // Capture is a feature, not a prerequisite: the app must open without it.
                _logger.Error("capture initialization failed", error);
            }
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

    private void ShowMainWindow()
    {
        Dispatcher.Invoke(() =>
        {
            if (_services?.GetService<MainWindow>() is not { } window)
            {
                return;
            }

            window.Show();
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        });
    }

    private static ServiceProvider BuildServices(AppPaths paths)
    {
        var services = new ServiceCollection();

        var settingsStore = new SettingsStore(Path.Combine(paths.Settings, "settings.json"));
        services.AddSingleton(paths);
        services.AddSingleton(_ => new AppLogger(paths.Logs));
        services.AddSingleton<ISettingsStore>(settingsStore);
        services.AddSingleton<IStorageRelocationService>(_ => new StorageRelocationService(paths, settingsStore));
        services.AddSingleton<IClipStore>(sp =>
        {
            var storage = sp.GetRequiredService<IStorageRelocationService>();
            return new ClipStore(new ClipStoreOptions
            {
                ClipsDir = storage.ClipsDirectory,
                ThumbnailsDir = storage.ThumbnailsDirectory,
                IndexFile = storage.IndexFile
            });
        });

        // Capture engine (Core): replay buffer, event API, hotkeys, audio meter, ffmpeg.
        services.AddSingleton<CaptureSourceCatalog>();
        services.AddSingleton<IFfmpegTool>(_ => new FfmpegTool());
        services.AddSingleton(sp => new RenderService(
            sp.GetRequiredService<IFfmpegTool>(),
            Path.Combine(paths.Logs, "render")));
        services.AddSingleton(sp => new ThumbnailService(
            sp.GetRequiredService<IFfmpegTool>(),
            sp.GetRequiredService<IClipStore>(),
            sp.GetRequiredService<IStorageRelocationService>().ThumbnailsDirectory,
            sp.GetRequiredService<AppLogger>()));
        services.AddSingleton<ICaptureService>(sp => new CaptureService(
            sp.GetRequiredService<IFfmpegTool>(),
            paths.Buffer,
            sp.GetRequiredService<AppLogger>()));
        services.AddSingleton<IAudioMonitor, AudioMonitor>();
        services.AddSingleton<ClipEditService>();
        services.AddSingleton<IGameEventServer>(sp =>
        {
            var settings = sp.GetRequiredService<ISettingsStore>().Current;
            return new GameEventServer(settings.Privacy.EventApiPort, settings.Privacy.EventApiToken, sp.GetRequiredService<AppLogger>());
        });
        services.AddSingleton<IHotkeyManager, HotkeyManager>();
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<ISettingsStore>().Current;
            return new HighlightDetector(new HighlightOptions
            {
                Sensitivity = settings.AutoClip.Sensitivity,
                Cooldown = TimeSpan.FromSeconds(settings.AutoClip.CooldownSec)
            });
        });

        // Pure DI: the shell is a desktop app, not a hosted service - no Microsoft.Extensions.Hosting needed.
        services.AddSingleton<AppState>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton(sp => new MediaPlaybackService(
            sp.GetRequiredService<IFfmpegTool>(),
            Path.Combine(paths.Cache, "playback")));
        services.AddSingleton<StorageWorkflow>();
        services.AddSingleton<CaptureCoordinator>();

        // Updates: the Core service is headless; the coordinator owns the WPF flow and banner state.
        services.AddSingleton(sp => new UpdateService(sp.GetRequiredService<AppPaths>()));
        services.AddSingleton<UpdateCoordinator>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<GamesViewModel>();
        services.AddSingleton<EditorViewModel>();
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
        _tray?.Dispose();
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        _services?.Dispose();
        base.OnExit(e);
    }
}
