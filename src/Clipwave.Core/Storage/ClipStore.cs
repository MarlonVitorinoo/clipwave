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
/// files are only ever removed by an explicit delete. Files live under
/// <c>clips/&lt;game folder&gt;/&lt;file&gt;</c>; <see cref="ClipMeta.FileName"/> is the
/// path relative to the clips directory and is validated against traversal on every
/// read, write and delete.
/// </summary>
public sealed class ClipStore : IClipStore
{
    public const int MaxClipPageSize = 200;
    private const int DefaultPageSize = 50;
    private const int MaxGameFolderLength = 60;

    private static readonly HashSet<string> ReservedFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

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
        MigrateLooseClips();
    }

    public event Action? Changed;

    public string ClipsDirectory => _options.ClipsDir;

    public async Task<ClipMeta> AddAsync(ClipDraft draft, Stream content, CancellationToken cancellationToken = default)
    {
        var createdAt = _now();
        var game = NormalizeGame(draft.Game);
        // The file stem keeps the pre-folder behaviour: an unnamed clip is still "clip_...".
        var fileBase = string.IsNullOrWhiteSpace(draft.Game) ? "clip" : draft.Game.Trim();
        var trigger = draft.Trigger ?? ClipTrigger.Manual;
        var ext = SanitizeExt(draft.Ext);

        string relativePath;
        lock (_gate)
        {
            var folder = ResolveGameFolder(game);
            relativePath = UniqueFileName(folder, fileBase, createdAt, trigger, ext);
            // Reserve the name: the file only appears on disk when the copy finishes, so a
            // concurrent add could otherwise pick the same name and share the .part file.
            _pendingNames.Add(relativePath);
        }

        var filePath = ResolvePath(relativePath);
        var partPath = filePath + ".part";
        long size;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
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
            RemoveEmptyFolder(Path.GetDirectoryName(filePath));
            throw;
        }
        finally
        {
            lock (_gate)
            {
                _pendingNames.Remove(relativePath);
            }
        }

        var meta = new ClipMeta
        {
            Id = NewId(),
            FileName = relativePath,
            Title = string.IsNullOrWhiteSpace(draft.Title)
                ? (string.IsNullOrWhiteSpace(draft.Game) ? "Clip" : $"{game} clip")
                : draft.Title.Trim(),
            Game = game,
            Trigger = trigger,
            EventType = draft.EventType,
            CreatedAt = createdAt,
            DurationSec = draft.DurationSec,
            SizeBytes = size,
            SourceName = draft.SourceName,
            AudioTracks = draft.AudioTracks,
            AudioTracksInfo = draft.AudioTracksInfo,
            Fps = draft.Fps,
            Width = draft.Width,
            Height = draft.Height,
            VideoCodec = draft.VideoCodec,
            AudioCodec = draft.AudioCodec,
            BitrateKbps = draft.BitrateKbps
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
                RemoveEmptyFolder(Path.GetDirectoryName(filePath));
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
        return clip is null ? null : TryResolvePath(clip.FileName);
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

    public string GetGameFolderPath(string? game)
    {
        string folder;
        lock (_gate)
        {
            // Same resolution as Add: reuse the casing of an existing folder when there is one.
            folder = ResolveGameFolder(NormalizeGame(game));
        }

        var root = Path.GetFullPath(_options.ClipsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(root, folder));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"game folder escapes the clips directory: {game}");
        }

        return full;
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
                var game = NormalizeGame(patch.Game);
                MoveToGameFolder(clip, game);
                clip.Game = game;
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

            if (patch.Fps is not null)
            {
                clip.Fps = patch.Fps;
            }

            if (patch.Width is not null)
            {
                clip.Width = patch.Width;
            }

            if (patch.Height is not null)
            {
                clip.Height = patch.Height;
            }

            if (patch.VideoCodec is not null)
            {
                clip.VideoCodec = patch.VideoCodec;
            }

            if (patch.AudioCodec is not null)
            {
                clip.AudioCodec = patch.AudioCodec;
            }

            if (patch.BitrateKbps is not null)
            {
                clip.BitrateKbps = patch.BitrateKbps;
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

        var filePath = ResolvePath(clip.FileName);
        var partPath = filePath + ".part";
        long size;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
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

        var filePath = TryResolvePath(clip.FileName);
        if (filePath is not null)
        {
            TryDelete(filePath);
            // Only the clip's own folder: the clips root is never removed.
            RemoveEmptyFolder(Path.GetDirectoryName(filePath));
        }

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

    /// <summary>
    /// Human-readable, filesystem-safe folder for a game: keeps accents and case,
    /// replaces invalid characters, collapses spaces, trims trailing dots/spaces,
    /// caps at 60 chars, suffixes reserved device names and falls back to "Sem jogo".
    /// Sanitized-name collisions intentionally share one folder.
    /// </summary>
    public static string GameFolderName(string? game)
    {
        var name = (game ?? "").Normalize(NormalizationForm.FormC);
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            builder.Append(char.IsControl(ch) || invalid.Contains(ch) ? '-' : ch);
        }

        name = Regex.Replace(builder.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (name.Length > MaxGameFolderLength)
        {
            name = name[..MaxGameFolderLength].TrimEnd('.', ' ');
        }

        if (name.Length == 0)
        {
            return ClipMeta.UnnamedGame;
        }

        var dot = name.IndexOf('.');
        var stem = dot < 0 ? name : name[..dot];
        if (ReservedFolderNames.Contains(stem))
        {
            name = dot < 0 ? name + "_" : stem + "_" + name[dot..];
        }

        return name;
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

    private static string NormalizeGame(string? game) =>
        string.IsNullOrWhiteSpace(game) ? ClipMeta.UnnamedGame : game.Trim();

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

    /// <summary>Folder part of a relative clip path, or null for a legacy loose file.</summary>
    private static string? FolderOf(string relative)
    {
        var separator = relative.IndexOfAny(new[] { '\\', '/' });
        return separator <= 0 ? null : relative[..separator];
    }

    private static bool IsSafeRelativePath(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
        {
            return false;
        }

        var segments = relative.Split(new[] { '\\', '/' }, StringSplitOptions.None);
        if (segments.Length is < 1 or > 2)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return false;
            }

            if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return false;
            }

            // Windows silently strips trailing dots/spaces, which can alias another entry.
            if (!string.Equals(segment, segment.TrimEnd('.', ' '), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private string ResolvePath(string relative)
    {
        if (!IsSafeRelativePath(relative))
        {
            throw new InvalidOperationException($"unsafe clip path: {relative}");
        }

        var root = Path.GetFullPath(_options.ClipsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"clip path escapes the clips directory: {relative}");
        }

        return full;
    }

    private string? TryResolvePath(string relative)
    {
        try
        {
            return ResolvePath(relative);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private string ResolveGameFolder(string game)
    {
        var desired = GameFolderName(game);
        foreach (var existing in KnownFolders())
        {
            if (string.Equals(existing, desired, StringComparison.OrdinalIgnoreCase))
            {
                return existing;
            }
        }

        return desired;
    }

    private IEnumerable<string> KnownFolders()
    {
        foreach (var clip in _index)
        {
            if (FolderOf(clip.FileName) is { } folder)
            {
                yield return folder;
            }
        }

        if (Directory.Exists(_options.ClipsDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(_options.ClipsDir))
            {
                yield return Path.GetFileName(dir);
            }
        }
    }

    private string UniqueFileName(string folder, string baseName, DateTimeOffset date, ClipTrigger trigger, string ext)
    {
        var stem = $"{Slugify(baseName)}_{date.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}_{TriggerSlug(trigger)}";
        var name = $"{stem}.{ext}";
        var candidate = Path.Combine(folder, name);
        var suffix = 2;
        while (_pendingNames.Contains(candidate) ||
               _index.Any(clip => string.Equals(clip.FileName, candidate, StringComparison.OrdinalIgnoreCase)) ||
               File.Exists(Path.Combine(_options.ClipsDir, candidate)))
        {
            name = $"{stem}-{suffix++}.{ext}";
            candidate = Path.Combine(folder, name);
        }

        return candidate;
    }

    private void MoveToGameFolder(ClipMeta clip, string game)
    {
        var currentFolder = FolderOf(clip.FileName);
        var folder = ResolveGameFolder(game);
        if (string.Equals(folder, currentFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var source = ResolvePath(clip.FileName);
        if (!File.Exists(source))
        {
            // Nothing on disk to move: keep the index pointing at the real file.
            return;
        }

        var targetRelative = UniqueMoveTarget(clip, folder, Path.GetFileName(clip.FileName));
        var target = ResolvePath(targetRelative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target);
        clip.FileName = targetRelative;
        RemoveEmptyFolder(currentFolder is null ? null : Path.Combine(_options.ClipsDir, currentFolder));
    }

    private string UniqueMoveTarget(ClipMeta clip, string folder, string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = Path.Combine(folder, fileName);
        var suffix = 2;
        while (File.Exists(Path.Combine(_options.ClipsDir, candidate)) ||
               _index.Any(other => !ReferenceEquals(other, clip) &&
                                   string.Equals(other.FileName, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = Path.Combine(folder, $"{stem}-{suffix++}{ext}");
        }

        return candidate;
    }

    /// <summary>Removes a clip folder when empty; never the clips root itself.</summary>
    private void RemoveEmptyFolder(string? folderPath)
    {
        try
        {
            if (folderPath is null)
            {
                return;
            }

            var root = Path.GetFullPath(_options.ClipsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var full = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase) ||
                !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
            {
                Directory.Delete(full);
            }
        }
        catch
        {
            // a locked folder is retried on a later delete
        }
    }

    /// <summary>
    /// Boot migration: loose files in the clips root move into their game folder,
    /// the index is updated, missing files are left alone and a failure rolls the
    /// moves back instead of losing a clip. Idempotent.
    /// </summary>
    private void MigrateLooseClips()
    {
        lock (_gate)
        {
            var changes = new List<(ClipMeta Clip, string OldFileName, string? OldGame, string? From, string? To)>();
            try
            {
                foreach (var clip in _index)
                {
                    var oldFileName = clip.FileName;
                    var oldGame = clip.Game;
                    var game = NormalizeGame(clip.Game);
                    var newFileName = clip.FileName;
                    string? from = null;
                    string? to = null;

                    if (FolderOf(clip.FileName) is null)
                    {
                        from = ResolvePath(clip.FileName);
                        if (!File.Exists(from))
                        {
                            // Missing file: never fabricate a path, never break the boot.
                            continue;
                        }

                        var folder = ResolveGameFolder(game);
                        var targetRelative = UniqueMigrationTarget(folder, Path.GetFileName(clip.FileName));
                        to = ResolvePath(targetRelative);
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Move(from, to);
                        newFileName = targetRelative;
                    }
                    else if (string.IsNullOrWhiteSpace(clip.Game))
                    {
                        // No metadata but a folder: the folder is the best game name we have.
                        game = FolderOf(clip.FileName)!;
                    }

                    if (newFileName == clip.FileName && string.Equals(game, oldGame, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    clip.FileName = newFileName;
                    clip.Game = game;
                    changes.Add((clip, oldFileName, oldGame, from, to));
                }

                if (changes.Count > 0)
                {
                    Persist();
                }
            }
            catch
            {
                // Persist failed or a move failed: undo every unrecorded change so index and disk agree.
                foreach (var change in Enumerable.Reverse(changes))
                {
                    change.Clip.FileName = change.OldFileName;
                    change.Clip.Game = change.OldGame;
                    if (change.From is not null && change.To is not null)
                    {
                        try
                        {
                            if (File.Exists(change.To))
                            {
                                File.Move(change.To, change.From);
                            }
                        }
                        catch
                        {
                            // best effort: the file stays in the game folder and is adopted by a later add
                        }
                    }
                }
            }
        }
    }

    private string UniqueMigrationTarget(string folder, string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = Path.Combine(folder, fileName);
        var suffix = 2;
        while (File.Exists(Path.Combine(_options.ClipsDir, candidate)) ||
               _index.Any(clip => string.Equals(clip.FileName, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = Path.Combine(folder, $"{stem}-{suffix++}{ext}");
        }

        return candidate;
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

        ValidateLeafName(clip.Id, "clip id");
        if (!IsSafeRelativePath(clip.FileName))
        {
            throw new JsonException($"unsafe clip file name: {clip.FileName}");
        }

        if (!string.IsNullOrEmpty(clip.ThumbnailFile))
        {
            // The thumbnail name is combined with the thumbnails directory for writes and deletes.
            ValidateLeafName(clip.ThumbnailFile, "thumbnail file name");
        }
    }

    private static void ValidateLeafName(string name, string what)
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
