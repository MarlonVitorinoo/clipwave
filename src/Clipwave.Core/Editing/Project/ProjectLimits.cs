namespace Clipwave.Core.Editing.Project;

/// <summary>Hard bounds the project validator clamps to; they keep a malformed file from exhausting the renderer.</summary>
public static class ProjectLimits
{
    public const int MaxTracks = 32;
    public const int MaxItemsPerTrack = 500;
    public const int MaxTotalItems = 4000;
    public const int MaxTextLength = 500;

    public const int MinDimension = 16;
    public const int MaxDimension = 7680;
    public const int MinFps = 1;
    public const int MaxFps = 240;

    public const double MinSpeed = 0.25;
    public const double MaxSpeed = 4;
    public const double MinVolume = 0;
    public const double MaxVolume = 200;
}
