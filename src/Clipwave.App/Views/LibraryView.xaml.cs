using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Clipwave.App.ViewModels;
using Clipwave.Core.Editing;

namespace Clipwave.App.Views;

public partial class LibraryView : UserControl
{
    private readonly DispatcherTimer _timer;
    private LibraryViewModel? _vm;
    private bool _syncingSeek;
    private bool _isPlaying;

    public LibraryView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => UpdatePosition();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm || ReferenceEquals(_vm, vm))
        {
            return;
        }

        Detach();
        _vm = vm;
        vm.SeekRequested += SeekTo;
        vm.CloseMediaRequested += CloseMedia;
        vm.PropertyChanged += OnVmPropertyChanged;
        // A clip opened from another view can already have its media ready before this view exists.
        ApplyMedia(vm.MediaUri);
        _timer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        // MediaElement keeps the file open with UnloadedBehavior=Manual; release it so a
        // clip can be trimmed or deleted while another view is open.
        CloseMedia();
        Detach();
    }

    private void Detach()
    {
        if (_vm is null)
        {
            return;
        }

        _vm.SeekRequested -= SeekTo;
        _vm.CloseMediaRequested -= CloseMedia;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = null;
    }

    /// <summary>Swaps the MediaElement source imperatively so the old file is closed first.</summary>
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null || e.PropertyName != nameof(LibraryViewModel.MediaUri))
        {
            return;
        }

        ApplyMedia(_vm.MediaUri);
    }

    private void ApplyMedia(Uri? uri)
    {
        Player.Stop();
        Player.Close();
        PlayerMessage.Text = "";
        if (uri is { } source)
        {
            Player.Source = source;
            // LoadedBehavior=Manual: the media only opens once Play() is called.
            Player.Play();
        }
    }

    private static Geometry Icon(string key) => (Geometry)Application.Current.FindResource(key);

    private void CloseMedia()
    {
        _isPlaying = false;
        Player.Stop();
        Player.Close();
        PlayButton.Icon = Icon("IconPlay");
        PlayerMessage.Text = "";
        PositionText.Text = "0:00 / 0:00";
        SeekSlider.Value = 0;
    }

    private void SeekTo(double seconds)
    {
        if (!Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        var target = Math.Clamp(seconds, 0, Player.NaturalDuration.TimeSpan.TotalSeconds);
        Player.Position = TimeSpan.FromSeconds(target);
        _syncingSeek = true;
        SeekSlider.Value = target;
        _syncingSeek = false;
        UpdatePosition();
    }

    private void Player_MediaOpened(object sender, RoutedEventArgs e)
    {
        PlayerMessage.Text = "";
        if (!Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        var duration = Player.NaturalDuration.TimeSpan;
        _syncingSeek = true;
        SeekSlider.Maximum = duration.TotalSeconds;
        SeekSlider.Value = 0;
        _syncingSeek = false;
        _vm?.ReportMediaDuration(duration.TotalSeconds);

        // Paint a poster frame without leaving the clip playing.
        Player.Position = TimeSpan.FromSeconds(Math.Min(1, duration.TotalSeconds * 0.2));
        Player.Play();
        Player.Pause();
        _isPlaying = false;
        PlayButton.Icon = Icon("IconPlay");
        UpdatePosition();
    }

    private void Player_MediaEnded(object sender, RoutedEventArgs e)
    {
        _isPlaying = false;
        PlayButton.Icon = Icon("IconPlay");
    }

    private void Player_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        _isPlaying = false;
        PlayButton.Icon = Icon("IconPlay");
        var detail = e.ErrorException?.Message ?? "erro desconhecido do MediaElement";
        PlayerMessage.Text = $"Não foi possível reproduzir este vídeo.\n{detail}";
        PlayerMessage.ToolTip = e.ErrorException?.ToString() ?? detail;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (!Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        if (_isPlaying)
        {
            Player.Pause();
            _isPlaying = false;
            PlayButton.Icon = Icon("IconPlay");
        }
        else
        {
            if (Player.Position >= Player.NaturalDuration.TimeSpan)
            {
                Player.Position = TimeSpan.Zero;
            }

            Player.Play();
            _isPlaying = true;
            PlayButton.Icon = Icon("IconPause");
        }
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        Player.IsMuted = !Player.IsMuted;
        MuteButton.Icon = Icon(Player.IsMuted ? "IconMute" : "IconVolume");
    }

    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingSeek || !Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        Player.Position = TimeSpan.FromSeconds(e.NewValue);
        UpdatePosition();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Player is not null)
        {
            Player.Volume = e.NewValue;
        }
    }

    private void UpdatePosition()
    {
        if (!Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        var duration = Player.NaturalDuration.TimeSpan;
        PositionText.Text = $"{ClipEditMath.FormatTime(Player.Position)} / {ClipEditMath.FormatTime(duration)}";
        if (!_syncingSeek)
        {
            _syncingSeek = true;
            SeekSlider.Value = Player.Position.TotalSeconds;
            _syncingSeek = false;
        }
    }
}
