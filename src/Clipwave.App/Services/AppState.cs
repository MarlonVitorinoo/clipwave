using CommunityToolkit.Mvvm.ComponentModel;
using Clipwave.Core.Storage;

namespace Clipwave.App.Services;

/// <summary>Shell-wide capture state shared by the rail pill, Home and the hero card.</summary>
public partial class AppState : ObservableObject
{
    private readonly IStorageRelocationService _storage;

    public AppState(IStorageRelocationService storage, ISettingsStore settings)
    {
        _storage = storage;
        _clipsDirectory = storage.ClipsDirectory;
        _bufferSeconds = settings.Current.Replay.BufferSeconds;
        settings.Changed += next =>
        {
            BufferSeconds = next.Replay.BufferSeconds;
            ClipsDirectory = _storage.ClipsDirectory;
        };
    }

    /// <summary>Effective folder of the clip library (it follows the storage setting).</summary>
    [ObservableProperty]
    private string _clipsDirectory;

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
