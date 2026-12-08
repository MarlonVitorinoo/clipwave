namespace Clipwave.Core.Editing.Project;

/// <summary>
/// Clamps for the editor property panel, so a slider or a typed field can never write a value
/// outside what the renderer and the project validator support.
/// </summary>
public static class EditorLimits
{
    public const int MinFontSize = 6;
    public const int MaxFontSize = 400;
    public const double MaxOutlineWidth = 50;

    public static double ClampVolume(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, ProjectLimits.MinVolume, ProjectLimits.MaxVolume) : 100;

    public static double ClampSpeed(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, ProjectLimits.MinSpeed, ProjectLimits.MaxSpeed) : 1;

    public static double ClampStart(double value) => double.IsFinite(value) ? Math.Max(0, value) : 0;

    public static int ClampFontSize(int value) => Math.Clamp(value, MinFontSize, MaxFontSize);

    public static double ClampOutlineWidth(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, 0, MaxOutlineWidth) : 2;

    public static double ClampPosition(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;

    /// <summary>Fade never exceeds the item, so the ASS writer and the effect never disagree.</summary>
    public static double ClampFade(double value, double itemDuration) =>
        double.IsFinite(value) ? Math.Clamp(value, 0, Math.Max(0, itemDuration)) : 0;

    /// <summary>One line of text content, capped at the project limit (null becomes empty).</summary>
    public static string ClampText(string? value)
    {
        value ??= "";
        return value.Length <= ProjectLimits.MaxTextLength ? value : value[..ProjectLimits.MaxTextLength];
    }
}
