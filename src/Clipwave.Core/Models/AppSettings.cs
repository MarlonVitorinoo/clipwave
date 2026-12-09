namespace Clipwave.Core.Models;

public sealed class CaptureSettings
{
    public string? SourceId { get; set; }
    public string? SourceName { get; set; }
    /// <summary>Follow the foreground window and pick the source automatically.</summary>
    public bool AutoDetectForeground { get; set; } = true;
    /// <summary>"auto", "window" or "display" - see <see cref="CaptureMode"/>.</summary>
    public string CaptureMode { get; set; } = "auto";
    /// <summary>Explicit manual source pick; wins over automatic resolution when it exists.</summary>
    public string? PreferredSourceId { get; set; }
    public int Fps { get; set; } = 60;
    public int BitrateMbps { get; set; } = 20;
    // Only "native" is honoured by the engine today (see CaptureOptionsFactory).
    public string Resolution { get; set; } = "native";
    public CaptureCodec Codec { get; set; } = CaptureCodec.Auto;
}

public sealed class AudioSettings
{
    public string? MicDeviceId { get; set; }
    public bool MicEnabled { get; set; } = true;
    public bool GameEnabled { get; set; } = true;
    public int MicVolume { get; set; } = 100;
    public int GameVolume { get; set; } = 100;
    public bool SeparateTracks { get; set; }
}

public sealed class ReplaySettings
{
    public int BufferSeconds { get; set; } = 120;
}

public sealed class AutoClipSettings
{
    public bool Enabled { get; set; } = true;
    public bool AudioSpike { get; set; } = true;
    public bool SceneChange { get; set; }
    public bool EventApi { get; set; } = true;
    public int Sensitivity { get; set; } = 6;
    public int CooldownSec { get; set; } = 20;
}

public sealed class StorageSettings
{
    /// <summary>Empty means the app default (the clips directory under the data root).</summary>
    public string ClipsDir { get; set; } = "";
}

public sealed class HotkeySettings
{
    public string SaveClip { get; set; } = "F8";
    public string ToggleBuffer { get; set; } = "F9";
    public string ToggleAutoClip { get; set; } = "F10";
}

public sealed class UiSettings
{
    public string Language { get; set; } = "pt-BR";
    public bool StartMinimized { get; set; }
    public bool OnboardingDone { get; set; }
}

public sealed class PrivacySettings
{
    public int EventApiPort { get; set; } = 47100;
    public string? EventApiToken { get; set; }
}

public sealed class UpdateSettings
{
    public bool AutoCheck { get; set; } = true;
    /// <summary>GitHub-compatible API base, e.g. <c>https://api.github.com/repos/owner/repo</c>. Empty disables checks.</summary>
    public string FeedUrl { get; set; } = "";
    /// <summary>Only "stable" is honoured today (the latest release).</summary>
    public string Channel { get; set; } = "stable";
    /// <summary>A version the user chose to ignore; suppressed for automatic checks.</summary>
    public string SkippedVersion { get; set; } = "";
}

public sealed class AppSettings
{
    public CaptureSettings Capture { get; set; } = new();
    public AudioSettings Audio { get; set; } = new();
    public ReplaySettings Replay { get; set; } = new();
    public AutoClipSettings AutoClip { get; set; } = new();
    public StorageSettings Storage { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public UiSettings Ui { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();

    public static AppSettings CreateDefault() => new();
}
