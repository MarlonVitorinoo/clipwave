namespace Clipwave.Core.Editing.Project;

/// <summary>PT-BR labels for track roles, shared by the timeline header and the properties panel.</summary>
public static class TrackLabels
{
    public static IReadOnlyList<string> AudioRoleOptions { get; } = new[] { "Jogo", "Microfone", "Música", "Outro" };

    public static string AudioRole(AudioTrackRole role) => role switch
    {
        AudioTrackRole.Game => "Jogo",
        AudioTrackRole.Microphone => "Microfone",
        AudioTrackRole.Music => "Música",
        AudioTrackRole.Other => "Outro",
        _ => "Nenhum"
    };

    public static AudioTrackRole ParseAudioRole(string? label) => label switch
    {
        "Jogo" => AudioTrackRole.Game,
        "Microfone" => AudioTrackRole.Microphone,
        "Música" => AudioTrackRole.Music,
        "Outro" => AudioTrackRole.Other,
        _ => AudioTrackRole.None
    };
}
