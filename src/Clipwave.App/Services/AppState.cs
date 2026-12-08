using CommunityToolkit.Mvvm.ComponentModel;
using Clipwave.Core.Storage;

namespace Clipwave.App.Services;

/// <summary>Shell-wide capture state shared by the rail pill, Home and the hero card.</summary>
public partial class AppState : ObservableObject
{
    public AppState(AppPaths paths, ISettingsStore settings)
    {
        DataDirectory = paths.Data;
        _bufferSeconds = settings.Current.Replay.BufferSeconds;
        settings.Changed += next => BufferSeconds = next.Replay.BufferSeconds;
    }

    public string DataDirectory { get; }

    [ObservableProperty]
    private bool _isRecording;

    [ObservableProperty]
    private bool _isBufferActive = true;

    [ObservableProperty]
    private int _bufferSeconds;

    public string StatusText => IsRecording ? "Gravando" : IsBufferActive ? "Buffer ativo" : "Pronto";

    partial void OnIsRecordingChanged(bool value) => OnPropertyChanged(nameof(StatusText));

    partial void OnIsBufferActiveChanged(bool value) => OnPropertyChanged(nameof(StatusText));
}
