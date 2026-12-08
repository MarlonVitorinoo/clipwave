using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Clipwave.App.ViewModels;
using Clipwave.Core.Editing;

namespace Clipwave.App.Views;

/// <summary>
/// Editor shell. Media playback (opening the source, looping the SourceIn..SourceOut
/// window, volume) stays here because MediaElement is imperative; every edit decision
/// lives in <see cref="EditorViewModel"/>.
/// </summary>
public partial class EditorView : UserControl
{
    private readonly DispatcherTimer _timer;
    private EditorViewModel? _vm;
    private bool _isPlaying;

    public EditorView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _timer.Tick += (_, _) => Tick();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not EditorViewModel vm)
        {
            return;
        }

        if (!ReferenceEquals(_vm, vm))
        {
            Detach();
            _vm = vm;
            vm.PreviewSeekRequested += SeekPreview;
            vm.PropertyChanged += OnVmPropertyChanged;
        }

        vm.TimelineViewportWidth = TimelineScroll.ActualWidth;
        _timer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        CloseMedia();
        Detach();
    }

    private void Detach()
    {
        if (_vm is not null)
        {
            _vm.PreviewSeekRequested -= SeekPreview;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm = null;
        }
    }

    /// <summary>
    /// MediaElement is imperative: the source is swapped here (never by a binding) so the
    /// previous file is closed before the next opens, and no handle survives the selection.
    /// </summary>
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(EditorViewModel.PreviewUri):
                Player.Stop();
                Player.Close();
                PlayerMessage.Text = "";
                if (_vm.PreviewUri is { } preview)
                {
                    Player.Source = preview;
                    // LoadedBehavior=Manual: the media only opens once Play() is called.
                    Player.Play();
                }

                break;
            case nameof(EditorViewModel.DraftPreviewUri):
                DraftPlayer.Stop();
                DraftPlayer.Close();
                if (_vm.DraftPreviewUri is { } draft)
                {
                    DraftPlayer.Source = draft;
                    DraftPlayer.Play();
                }

                break;
        }
    }

    private static Geometry Icon(string key) => (Geometry)Application.Current.FindResource(key);

    private void CloseMedia()
    {
        _isPlaying = false;
        Player.Stop();
        Player.Close();
        DraftPlayer.Stop();
        DraftPlayer.Close();
        PlayerMessage.Text = "";
        PositionText.Text = "0:00 / 0:00";
        PlayButton.Icon = Icon("IconPlay");
    }

    private void Player_MediaOpened(object sender, RoutedEventArgs e)
    {
        PlayerMessage.Text = "";
        if (_vm is null || !Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        var duration = Player.NaturalDuration.TimeSpan.TotalSeconds;
        Player.Position = TimeSpan.FromSeconds(Math.Clamp(_vm.PreviewInSeconds, 0, duration));
        // Paint the poster frame without leaving the media playing.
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

    private void DraftPlayer_MediaOpened(object sender, RoutedEventArgs e) => DraftPlayer.Play();

    private void DraftPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        var detail = e.ErrorException?.Message ?? "erro desconhecido do MediaElement";
        PlayerMessage.Text = $"Não foi possível reproduzir a prévia renderizada.\n{detail}";
        PlayerMessage.ToolTip = e.ErrorException?.ToString() ?? detail;
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_vm is null || !Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        if (_isPlaying)
        {
            Player.Pause();
            _isPlaying = false;
            PlayButton.Icon = Icon("IconPlay");
            return;
        }

        var position = Player.Position.TotalSeconds;
        if (position < _vm.PreviewInSeconds - 0.05 || position >= _vm.PreviewOutSeconds - 0.05)
        {
            Player.Position = TimeSpan.FromSeconds(
                Math.Clamp(_vm.PreviewInSeconds, 0, Player.NaturalDuration.TimeSpan.TotalSeconds));
        }

        Player.Play();
        _isPlaying = true;
        PlayButton.Icon = Icon("IconPause");
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        Player.IsMuted = !Player.IsMuted;
        MuteButton.Icon = Icon(Player.IsMuted ? "IconMute" : "IconVolume");
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Player is not null)
        {
            Player.Volume = e.NewValue;
        }
    }

    /// <summary>Keeps playback inside the selected item's source window.</summary>
    private void Tick()
    {
        if (_isPlaying && _vm is not null && Player.NaturalDuration.HasTimeSpan)
        {
            var position = Player.Position.TotalSeconds;
            if (_vm.PreviewOutSeconds > _vm.PreviewInSeconds && position >= _vm.PreviewOutSeconds - 0.03)
            {
                Player.Position = TimeSpan.FromSeconds(_vm.PreviewInSeconds);
            }
        }

        UpdatePosition();
    }

    private void UpdatePosition()
    {
        PositionText.Text = Player.NaturalDuration.HasTimeSpan
            ? $"{ClipEditMath.FormatTime(Player.Position)} / {ClipEditMath.FormatTime(Player.NaturalDuration.TimeSpan)}"
            : "0:00 / 0:00";
    }

    private void SeekPreview(double seconds)
    {
        if (!Player.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        Player.Position = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Player.NaturalDuration.TimeSpan.TotalSeconds));
        UpdatePosition();
    }

    // ---- timeline pointer plumbing (all math lives in the view model / Core) ----

    private void Ruler_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        Ruler.CaptureMouse();
        SeekFromRuler(e);
        e.Handled = true;
    }

    private void Ruler_MouseMove(object sender, MouseEventArgs e)
    {
        if (_vm is not null && Ruler.IsMouseCaptured)
        {
            SeekFromRuler(e);
        }
    }

    private void Ruler_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (Ruler.IsMouseCaptured)
        {
            Ruler.ReleaseMouseCapture();
        }
    }

    private void SeekFromRuler(MouseEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.Seek(e.GetPosition(Ruler).X / _vm.PixelsPerSecond);
        }
    }

    private void TimelineScroll_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.TimelineViewportWidth = e.NewSize.Width;
        }
    }

    private void TimelineItem_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: TimelineItemViewModel item } border)
        {
            return;
        }

        border.Focus();
        _vm?.SelectItem(item, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        e.Handled = true;
    }

    private void RemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: TimelineTrackViewModel track } && DataContext is EditorViewModel vm)
        {
            vm.RemoveTrackCommand.Execute(track);
        }
    }

    private void TrackHeader_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TimelineTrackViewModel track })
        {
            _vm?.SelectTrack(track);
        }
    }

    private void MediaList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm is not null && MediaList.SelectedItem is MediaBinItemViewModel media)
        {
            _vm.AddMediaToTimelineCommand.Execute(media);
        }
    }

    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not TextBoxBase)
        {
            PlayPause_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }
}
