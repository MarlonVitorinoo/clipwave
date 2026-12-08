using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Clipwave.Core.Models;

namespace Clipwave.Core.Storage;

public sealed class ClipStoreOptions
{
    /// <summary>Where encoded clip files live.</summary>
    public required string ClipsDir { get; init; }

    /// <summary>Where generated thumbnails live.</summary>
    public required string ThumbnailsDir { get; init; }

    /// <summary>JSON index, normally <c>&lt;data&gt;/clips.json</c>.</summary>
    public required string IndexFile { get; init; }

    /// <summary>Injectable clock for deterministic naming in tests.</summary>
    public Func<DateTimeOffset>? Now { get; init; }
}

/// <summary>
/// JSON-indexed clip library. The index is the source of truth for metadata; media
/// files are only ever removed by an explicit delete.
/// </summary>
public sealed class ClipStore : IClipStore
{
    public const int MaxClipPageSize = 200;
    private const int DefaultPageSize = 50;

    private readonly ClipStoreOptions _options;
    private readonly object _gate = new();
    private readonly List<ClipMeta> _index;
    private readonly HashSet<string> _pendingNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<DateTimeOffset> _now;

    public ClipStore(ClipStoreOptions options)
    {
        _options = options;
        Directory.CreateDirectory(options.ClipsDir);
        Directory.CreateDirectory(options.ThumbnailsDir);
        var indexDir = Path.GetDirectoryName(options.IndexFile);
        if (!string.IsNullOrEmpty(indexDir))
        {
            Directory.CreateDirectory(indexDir);
        }

        _now = options.Now ?? (() => DateTimeOffset.Now);
        _index = LoadIndex();
    }

    public event Action? Changed;

    public string ClipsDirectory => _options.ClipsDir;

    public async Task<ClipMeta> AddAsync(ClipDraft draft, Stream content, CancellationToken cancellationToken = default)
    {
        var createdAt = _now();
        var game = string.IsNullOrWhiteSpace(draft.Game) ? null : draft.Game.Trim();
        var trigger = draft.Trigger ?? ClipTrigger.Manual;
        var ext = SanitizeExt(draft.Ext);

        string fileName;
        lock (_gate)
        {
            fileName = UniqueFileName(game ?? "clip", createdAt, trigger, ext);
            // Reserve the name: the file only appears on disk when the copy finishes, so a
            // concurrent add could otherwise pick the same name and share the .part file.
            _pendingNames.Add(fileName);
        }

        var filePath = Path.Combine(_options.ClipsDir, fileName);
        var partPath = filePath + ".part";
        long size;
        try
        {
            await using (var part = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                await content.CopyToAsync(part, cancellationToken).ConfigureAwait(false);
                size = part.Length;
            }

            File.Move(partPath, filePath);
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }
        finally
        {
            lock (_gate)
            {
                _pendingNames.Remove(fileName);
            }
        }

        var meta = new ClipMeta
        {
            Id = NewId(),
            FileName = fileName,
            Title = string.IsNullOrWhiteSpace(draft.Title) ? (game is null ? "Clip" : $"{game} clip") : draft.Title.Trim(),
            Game = game,
            Trigger = trigger,
            EventType = draft.EventType,
            CreatedAt = createdAt,
            DurationSec = draft.DurationSec,
            SizeBytes = size,
            SourceName = draft.SourceName,
            AudioTracks = draft.AudioTracks
        };

        lock (_gate)
        {
            _index.Add(meta);
            try
            {
                Persist();
            }
            catch
            {
                _index.Remove(meta);
                TryDelete(filePath);
                throw;
            }
        }

        Changed?.Invoke();
        return meta;
    }

    public ClipListPage List(ClipFilter? filter = null)
    {
        filter ??= new ClipFilter();
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Min(MaxClipPageSize, Math.Max(1, filter.PageSize));

        lock (_gate)
        {
            IEnumerable<ClipMeta> items = _index;

            var search = filter.Search?.Trim();
            if (!string.IsNullOrEmpty(search))
            {
                var needle = search.ToLowerInvariant();
                items = items.Where(clip => SearchText(clip).Contains(needle, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(filter.Game))
            {
                var game = filter.Game.ToLowerInvariant();
                items = items.Where(clip => clip.Game?.ToLowerInvariant() == game);
            }

            if (filter.Favorite is not null)
            {
                items = items.Where(clip => clip.Favorite == filter.Favorite.Value);
            }

            if (filter.Automatic is not null)
            {
                items = filter.Automatic.Value
                    ? items.Where(clip => clip.Trigger != ClipTrigger.Manual)
                    : items.Where(clip => clip.Trigger == ClipTrigger.Manual);
            }

            if (filter.Trigger is not null)
            {
                items = items.Where(clip => clip.Trigger == filter.Trigger.Value);
            }

            if (!string.IsNullOrEmpty(filter.Tag))
            {
                items = items.Where(clip => clip.Tags.Contains(filter.Tag));
            }

            var list = items.ToList();
            list.Sort(Comparer(filter.Sort));
            var pageItems = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            return new ClipListPage(pageItems, list.Count, page, pageSize);
        }
    }

    public ClipStats Stats()
    {
        lock (_gate)
        {
            return new ClipStats(_index.Count, _index.Count(clip => clip.Favorite), _index.Sum(clip => clip.SizeBytes));
        }
    }

    public ClipMeta? Get(string id)
    {
        lock (_gate)
        {
            return _index.FirstOrDefault(clip => clip.Id == id);
        }
    }

    public string? GetFilePath(string id)
    {
        var clip = Get(id);
        return clip is null ? null : Path.Combine(_options.ClipsDir, clip.FileName);
    }

    public IReadOnlyList<string> ListGames()
    {
        lock (_gate)
        {
            return _index
                .Select(clip => clip.Game)
                .Where(game => !string.IsNullOrWhiteSpace(game))
                .Select(game => game!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(game => game, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public ClipMeta Update(string id, ClipUpdate patch)
    {
        ClipMeta clip;
        lock (_gate)
        {
            clip = _index.FirstOrDefault(c => c.Id == id) ?? throw new InvalidOperationException($"clip not found: {id}");
            if (patch.Title is not null)
            {
                clip.Title = patch.Title;
            }

            if (patch.Game is not null)
            {
                clip.Game = patch.Game;
            }

            if (patch.Favorite is not null)
            {
                clip.Favorite = patch.Favorite.Value;
            }

            if (patch.Tags is not null)
            {
                clip.Tags = patch.Tags.ToList();
            }

            if (patch.Trigger is not null)
            {
                clip.Trigger = patch.Trigger.Value;
            }

            if (patch.EventType is not null)
            {
                clip.EventType = patch.EventType;
            }

            if (patch.DurationSec is not null)
            {
                clip.DurationSec = patch.DurationSec;
            }

            if (patch.ThumbnailFile is not null)
            {
                clip.ThumbnailFile = patch.ThumbnailFile;
            }

            Persist();
        }

        Changed?.Invoke();
        return clip;
    }

    public async Task<ClipMeta> ReplaceMediaAsync(string id, Stream content, double? durationSec = null, CancellationToken cancellationToken = default)
    {
        ClipMeta clip;
        lock (_gate)
        {
            clip = _index.FirstOrDefault(c => c.Id == id) ?? throw new InvalidOperationException($"clip not found: {id}");
        }

        var filePath = Path.Combine(_options.ClipsDir, clip.FileName);
        var partPath = filePath + ".part";
        long size;
        try
        {
            await using (var part = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                await content.CopyToAsync(part, cancellationToken).ConfigureAwait(false);
                size = part.Length;
            }

            File.Move(partPath, filePath, overwrite: true);
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }

        lock (_gate)
        {
            clip.SizeBytes = size;
            if (durationSec is not null)
            {
                clip.DurationSec = durationSec;
            }

            Persist();
        }

        Changed?.Invoke();
        return clip;
    }

    public Task<bool> DeleteAsync(string id)
    {
        ClipMeta clip;
        lock (_gate)
        {
            var position = _index.FindIndex(c => c.Id == id);
            if (position == -1)
            {
                return Task.FromResult(false);
            }

            clip = _index[position];
            _index.RemoveAt(position);
            Persist();
        }

        TryDelete(Path.Combine(_options.ClipsDir, clip.FileName));
        if (!string.IsNullOrEmpty(clip.ThumbnailFile))
        {
            TryDelete(Path.Combine(_options.ThumbnailsDir, clip.ThumbnailFile));
        }

        Changed?.Invoke();
        return Task.FromResult(true);
    }

    /// <summary>Turns arbitrary text into a Windows-safe file stem: accents transliterated, [a-z0-9] kept.</summary>
    public static string Slugify(string input)
    {
        var normalized = input.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        var slug = Regex.Replace(builder.ToString(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 40)
        {
            slug = slug[..40].TrimEnd('-');
        }

        return slug.Length == 0 ? "clip" : slug;
    }

    public static string TriggerSlug(ClipTrigger trigger) => trigger switch
    {
        ClipTrigger.AutoAudio => "auto-audio",
        ClipTrigger.AutoScene => "auto-scene",
        ClipTrigger.AutoEvent => "auto-event",
        _ => "manual"
    };

    private static string SearchText(ClipMeta clip) =>
        string.Join(' ', new[] { clip.Title, clip.Game, clip.FileName, clip.SourceName, string.Join(' ', clip.Tags) }
            .Where(part => !string.IsNullOrEmpty(part)))
        .ToLowerInvariant();

    private static Comparison<ClipMeta> Comparer(ClipSort sort) => sort switch
    {
        ClipSort.Oldest => (a, b) => a.CreatedAt.CompareTo(b.CreatedAt),
        ClipSort.Largest => (a, b) => b.SizeBytes.CompareTo(a.SizeBytes),
        ClipSort.Longest => (a, b) => (b.DurationSec ?? 0).CompareTo(a.DurationSec ?? 0),
        _ => (a, b) => b.CreatedAt.CompareTo(a.CreatedAt)
    };

    private static string NewId() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(9)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string SanitizeExt(string? ext)
    {
        var clean = new string((ext ?? "").ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        return clean.Length is > 0 and <= 5 ? clean : "mp4";
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort: a locked media file must not break the index operation
        }
    }

    private string UniqueFileName(string baseName, DateTimeOffset date, ClipTrigger trigger, string ext)
    {
        var stem = $"{Slugify(baseName)}_{date.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}_{TriggerSlug(trigger)}";
        var fileName = $"{stem}.{ext}";
        var suffix = 2;
        while (_pendingNames.Contains(fileName) ||
               _index.Any(clip => string.Equals(clip.FileName, fileName, StringComparison.OrdinalIgnoreCase)) ||
               File.Exists(Path.Combine(_options.ClipsDir, fileName)))
        {
            fileName = $"{stem}-{suffix++}.{ext}";
        }

        return fileName;
    }

    private List<ClipMeta> LoadIndex()
    {
        try
        {
            if (!File.Exists(_options.IndexFile))
            {
                return new List<ClipMeta>();
            }

            var index = JsonSerializer.Deserialize<ClipIndex>(File.ReadAllText(_options.IndexFile), JsonDefaults.Options);
            if (index is null || index.Version != 1 || index.Clips is null)
            {
                throw new JsonException("unsupported clip index");
            }

            foreach (var clip in index.Clips)
            {
                ValidateMeta(clip);
            }

            return index.Clips;
        }
        catch
        {
            // Keep a corrupt index aside instead of silently overwriting the user's history.
            try
            {
                File.Move(_options.IndexFile, $"{_options.IndexFile}.corrupt-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", overwrite: true);
            }
            catch
            {
                // ignore: the next persist() writes a fresh index
            }

            return new List<ClipMeta>();
        }
    }

    private static void ValidateMeta(ClipMeta clip)
    {
        if (string.IsNullOrWhiteSpace(clip.Id) || string.IsNullOrWhiteSpace(clip.FileName) || string.IsNullOrWhiteSpace(clip.Title))
        {
            throw new JsonException("clip entry is missing id, fileName or title");
        }

        ValidateFileName(clip.Id, "clip id");
        ValidateFileName(clip.FileName, "clip file name");
        if (!string.IsNullOrEmpty(clip.ThumbnailFile))
        {
            // The thumbnail name is combined with the thumbnails directory for writes and deletes.
            ValidateFileName(clip.ThumbnailFile, "thumbnail file name");
        }
    }

    private static void ValidateFileName(string name, string what)
    {
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar) ||
            name is "." or "..")
        {
            throw new JsonException($"unsafe {what}: {name}");
        }
    }

    private void Persist() =>
        AtomicFile.WriteAllText(_options.IndexFile, JsonSerializer.Serialize(new ClipIndex { Clips = _index }, JsonDefaults.Options));

    private sealed class ClipIndex
    {
        public int Version { get; set; } = 1;
        public List<ClipMeta> Clips { get; set; } = new();
    }
}
