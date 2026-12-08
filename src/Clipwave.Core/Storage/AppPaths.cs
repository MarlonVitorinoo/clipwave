namespace Clipwave.Core.Storage;

/// <summary>
/// Runtime data locations. Data never lives on the system drive: default is
/// <c>D:\Clipwave</c>, overridable with <c>CLIPWAVE_DATA_DIR</c>.
/// </summary>
public sealed record AppPaths
{
    public const string DefaultDataDir = @"D:\Clipwave";
    public const string DataDirEnvVar = "CLIPWAVE_DATA_DIR";

    public string Data { get; }
    public string Clips { get; }
    public string Thumbnails { get; }
    public string Logs { get; }
    public string Buffer { get; }
    public string Settings { get; }

    /// <summary>Editor projects (.cwproj) and their autosaves.</summary>
    public string Projects { get; }

    /// <summary>Media imported from outside the data folder, referenced by projects.</summary>
    public string Media { get; }

    /// <summary>Regenerable data (playback conversions, previews); safe to delete.</summary>
    public string Cache { get; }

    private AppPaths(string data)
    {
        Data = data;
        Clips = Path.Combine(data, "clips");
        Thumbnails = Path.Combine(data, "thumbnails");
        Logs = Path.Combine(data, "logs");
        Buffer = Path.Combine(data, "buffer");
        Settings = Path.Combine(data, "settings");
        Projects = Path.Combine(data, "projects");
        Media = Path.Combine(data, "media");
        Cache = Path.Combine(data, "cache");
    }

    /// <param name="root">Explicit root; defaults to <c>CLIPWAVE_DATA_DIR</c> or <c>D:\Clipwave</c>.</param>
    /// <param name="createDirectories">Set false to validate a path without touching disk.</param>
    public static AppPaths Create(string? root = null, bool createDirectories = true)
    {
        var requested = root ?? Environment.GetEnvironmentVariable(DataDirEnvVar) ?? DefaultDataDir;
        var data = Path.GetFullPath(requested);
        EnsureNotSystemDrive(data);

        var paths = new AppPaths(data);
        if (createDirectories)
        {
            paths.CreateDirectories();
        }

        return paths;
    }

    public void CreateDirectories()
    {
        foreach (var dir in new[] { Data, Clips, Thumbnails, Logs, Buffer, Settings, Projects, Media, Cache })
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static void EnsureNotSystemDrive(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath)?.TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(root, "C:", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Clipwave data must not live on C: (got {fullPath})");
        }
    }
}
