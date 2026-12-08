using System.Security.Cryptography;
using System.Text;

namespace Clipwave.Core.Editing.Playback;

/// <summary>
/// Disk cache of MP4 copies prepared for playback. Entries are keyed by
/// path + size + last write time, so an edited or replaced source invalidates itself;
/// <see cref="Cleanup"/> trims old entries on boot.
/// </summary>
public sealed class PlaybackCache
{
    public const string Extension = ".playback.mp4";

    private readonly string _directory;

    public PlaybackCache(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
    }

    public string Directory => _directory;

    /// <summary>Stable cache key for a file identity; 20 hex chars of SHA-256.</summary>
    public static string KeyFor(string sourcePath, long sizeBytes, DateTime lastWriteUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var text = $"{Path.GetFullPath(sourcePath)}|{sizeBytes}|{lastWriteUtc.ToUniversalTime().Ticks}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash)[..20].ToLowerInvariant();
    }

    public static string KeyFor(FileInfo file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return KeyFor(file.FullName, file.Length, file.LastWriteTimeUtc);
    }

    public string PathFor(string key) => Path.Combine(_directory, key + Extension);

    /// <summary>The cached file when it still exists, otherwise null.</summary>
    public string? Find(string key)
    {
        var path = PathFor(key);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Scratch path next to the final entry, so storing is an atomic rename.</summary>
    public string TempPathFor(string key)
    {
        System.IO.Directory.CreateDirectory(_directory);
        return Path.Combine(_directory, key + ".tmp" + Extension);
    }

    /// <summary>Moves a converted file into the cache and returns its final path.</summary>
    public string Store(string key, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var target = PathFor(key);
        System.IO.Directory.CreateDirectory(_directory);
        File.Move(sourcePath, target, overwrite: true);
        return target;
    }

    public void Remove(string key)
    {
        try
        {
            File.Delete(PathFor(key));
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>
    /// Deletes entries older than <paramref name="maxAge"/>, then the oldest ones while the
    /// folder is over <paramref name="maxBytes"/>. Returns how many files were removed.
    /// </summary>
    public int Cleanup(TimeSpan maxAge, long maxBytes = 2L * 1024 * 1024 * 1024)
    {
        if (!System.IO.Directory.Exists(_directory))
        {
            return 0;
        }

        var removed = 0;
        // Snapshot length/time before deleting: a FileInfo reads them lazily from disk.
        var entries = new DirectoryInfo(_directory)
            .EnumerateFiles("*" + Extension)
            .Select(file => (File: file, Length: file.Length, Written: file.LastWriteTimeUtc))
            .OrderBy(entry => entry.Written)
            .ToList();
        var cutoff = DateTime.UtcNow - maxAge;
        var kept = new List<(FileInfo File, long Length)>();
        foreach (var entry in entries)
        {
            if (entry.Written < cutoff && TryDelete(entry.File))
            {
                removed++;
                continue;
            }

            kept.Add((entry.File, entry.Length));
        }

        long total = kept.Sum(entry => entry.Length);
        foreach (var entry in kept)
        {
            if (total <= maxBytes)
            {
                break;
            }

            if (TryDelete(entry.File))
            {
                total -= entry.Length;
                removed++;
            }
        }

        return removed;
    }

    private static bool TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
