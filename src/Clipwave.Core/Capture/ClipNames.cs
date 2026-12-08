using System.Globalization;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.Core.Capture;

/// <summary>
/// Safe, unique clip file names: <c>clipwave_{game}_{yyyy-MM-dd_HH-mm-ss}_{trigger}.mp4</c>.
/// Reuses the ClipStore slug rules so library names and capture names never diverge.
/// </summary>
public static class ClipNames
{
    public static string Create(string directory, DateTimeOffset at, string? game, ClipTrigger trigger, string extension = "mp4")
    {
        var slug = ClipStore.Slugify(string.IsNullOrWhiteSpace(game) ? "clip" : game);
        var ext = extension.TrimStart('.').ToLowerInvariant();
        var stem = $"clipwave_{slug}_{at.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}_{ClipStore.TriggerSlug(trigger)}";

        var name = $"{stem}.{ext}";
        for (var suffix = 2; File.Exists(Path.Combine(directory, name)); suffix++)
        {
            name = $"{stem}-{suffix}.{ext}";
        }

        return Path.Combine(directory, name);
    }
}
