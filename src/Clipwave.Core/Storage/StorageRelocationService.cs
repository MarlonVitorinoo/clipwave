using Clipwave.Core.Models;

namespace Clipwave.Core.Storage;

/// <summary>Outcome of checking a candidate folder. <see cref="Error"/> is null when valid.</summary>
public sealed record StorageTargetValidation(bool IsValid, string FullPath, string? Error)
{
    public static StorageTargetValidation Ok(string path) => new(true, path, null);

    public static StorageTargetValidation Fail(string path, string error) => new(false, path, error);
}

public interface IStorageRelocationService
{
    /// <summary>Folder where clip media lives today (custom setting or the app default).</summary>
    string ClipsDirectory { get; }

    /// <summary>Thumbnails follow the clips folder when it is customised.</summary>
    string ThumbnailsDirectory { get; }

    /// <summary>Clip index JSON (clips.json) for the active location.</summary>
    string IndexFile { get; }

    bool HasCustomLocation { get; }

    StorageTargetValidation ValidateTarget(string path);

    /// <summary>
    /// Moves clips, thumbnails and the index to <paramref name="targetDir"/> when
    /// <paramref name="moveExisting"/> is true (copy → verify → swap → remove source,
    /// rollback on failure) and always records the new folder in settings.
    /// </summary>
    Task RelocateAsync(string targetDir, bool moveExisting, CancellationToken cancellationToken = default);

    /// <summary>Recursive size in bytes; short-lived cache so the sidebar can poll it.</summary>
    long GetDirectorySize(string path);
}

/// <summary>
/// Owns the clip library location. The system drive is never allowed (product rule:
/// user data must not live on C:), moves never delete the source before the copy is
/// verified, and a failed move leaves both the library and the settings untouched.
/// Only files present in the verified snapshot are removed from the source, so a clip
/// saved while a move runs is never deleted.
/// </summary>
public sealed class StorageRelocationService : IStorageRelocationService
{
    private static readonly TimeSpan SizeCacheTtl = TimeSpan.FromSeconds(5);

    private readonly AppPaths _paths;
    private readonly ISettingsStore _settings;
    private readonly object _sizeGate = new();
    private readonly Dictionary<string, (long Bytes, DateTime At)> _sizes = new(StringComparer.OrdinalIgnoreCase);

    public StorageRelocationService(AppPaths paths, ISettingsStore settings)
    {
        _paths = paths;
        _settings = settings;
    }

    public string ClipsDirectory
    {
        get
        {
            var custom = _settings.Current.Storage.ClipsDir;
            if (string.IsNullOrWhiteSpace(custom))
            {
                return _paths.Clips;
            }

            try
            {
                var full = Normalize(custom);
                return IsSystemDrive(full) ? _paths.Clips : full;
            }
            catch
            {
                // A hand-edited, malformed path must not block startup: use the default.
                return _paths.Clips;
            }
        }
    }

    public string ThumbnailsDirectory => HasCustomLocation
        ? Path.Combine(ClipsDirectory, "thumbnails")
        : _paths.Thumbnails;

    public string IndexFile => HasCustomLocation
        ? Path.Combine(ClipsDirectory, "clips.json")
        : Path.Combine(_paths.Data, "clips.json");

    public bool HasCustomLocation => !IsSamePath(ClipsDirectory, _paths.Clips);

    public StorageTargetValidation ValidateTarget(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return StorageTargetValidation.Fail("", "Escolha uma pasta para os clipes.");
        }

        if (!Path.IsPathFullyQualified(path))
        {
            return StorageTargetValidation.Fail(path, "Use um caminho absoluto, como D:\\Clipwave.");
        }

        string full;
        try
        {
            full = Normalize(path);
        }
        catch (Exception error)
        {
            return StorageTargetValidation.Fail(path, $"Caminho inválido: {error.Message}");
        }

        if (IsSystemDrive(full))
        {
            return StorageTargetValidation.Fail(full,
                "Os clipes não podem ficar no disco C:, que é o disco do sistema. Escolha outra unidade.");
        }

        if (File.Exists(full))
        {
            return StorageTargetValidation.Fail(full, "Esse caminho é um arquivo. Escolha uma pasta.");
        }

        if (!IsSamePath(full, ClipsDirectory) && OverlapsLibrary(full))
        {
            return StorageTargetValidation.Fail(full,
                "Escolha uma pasta fora da biblioteca atual - mover uma pasta para dentro de si mesma perderia arquivos.");
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (Exception error)
        {
            return StorageTargetValidation.Fail(full, $"Não foi possível criar a pasta {full}: {error.Message}");
        }

        var probe = Path.Combine(full, $".clipwave-write-test-{Guid.NewGuid():N}.tmp");
        try
        {
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            stream.WriteByte(0);
        }
        catch (Exception error)
        {
            TryDeleteFile(probe);
            return StorageTargetValidation.Fail(full, $"Sem permissão para escrever em {full}: {error.Message}");
        }

        return StorageTargetValidation.Ok(full);
    }

    public async Task RelocateAsync(string targetDir, bool moveExisting, CancellationToken cancellationToken = default)
    {
        var validation = ValidateTarget(targetDir);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(validation.Error);
        }

        var target = validation.FullPath;
        if (IsSamePath(target, ClipsDirectory))
        {
            ApplySetting(target);
            return;
        }

        if (!moveExisting)
        {
            ApplySetting(target);
            return;
        }

        var clipsSource = ClipsDirectory;
        var thumbsSource = ThumbnailsDirectory;
        var indexSource = IndexFile;
        var indexTarget = Path.Combine(target, "clips.json");
        var thumbsTarget = Path.Combine(target, "thumbnails");

        // Snapshot before copying: only these exact files may be removed from the
        // source afterwards, so anything saved mid-move stays on disk. A custom root
        // contains thumbnails/ and clips.json, which are moved as their own units.
        var clips = Snapshot(clipsSource, excludeDirectory: thumbsSource, excludeFile: indexSource);
        var thumbs = Snapshot(thumbsSource);
        var index = File.Exists(indexSource) ? new FileInfo(indexSource) : null;
        var indexStamp = index is null ? default : (index.Length, index.LastWriteTimeUtc);

        if (clips.Count == 0 && thumbs.Count == 0 && index is null)
        {
            ApplySetting(target);
            return;
        }

        EnsureNoConflicts(clips, target);
        EnsureNoConflicts(thumbs, thumbsTarget);
        if (index is not null && File.Exists(indexTarget))
        {
            throw new IOException($"Já existe um clips.json em {target}. Escolha uma pasta vazia ou remova o arquivo.");
        }

        EnsureFreeSpace(target, clips.Sum(f => f.Length) + thumbs.Sum(f => f.Length) + (index?.Length ?? 0));

        var staging = Path.Combine(target, $".clipwave-import-{Guid.NewGuid():N}");
        var committed = new List<string>();
        try
        {
            var stagedClips = Path.Combine(staging, "clips");
            var stagedThumbs = Path.Combine(staging, "thumbnails");
            var stagedIndex = Path.Combine(staging, "clips.json");

            await CopyFilesAsync(clips, stagedClips, cancellationToken).ConfigureAwait(false);
            await CopyFilesAsync(thumbs, stagedThumbs, cancellationToken).ConfigureAwait(false);
            if (index is not null)
            {
                File.Copy(indexSource, stagedIndex, overwrite: false);
            }

            VerifyFiles(clips, stagedClips);
            VerifyFiles(thumbs, stagedThumbs);

            // Swap: only verified copies enter the target. On any failure the moved
            // files are removed again and the source is still untouched.
            MoveFiles(stagedClips, target, committed);
            MoveFiles(stagedThumbs, thumbsTarget, committed);
            if (index is not null)
            {
                File.Move(stagedIndex, indexTarget);
                committed.Add(indexTarget);
            }

            try
            {
                ApplySetting(target);
            }
            catch
            {
                Rollback(committed);
                throw;
            }

            // The setting now points at the verified copy: the source is only now removed.
            DeleteSnapshot(clips);
            DeleteSnapshot(thumbs);
            if (index is not null &&
                File.Exists(indexSource) &&
                new FileInfo(indexSource) is { } current &&
                (current.Length, current.LastWriteTimeUtc) == indexStamp)
            {
                TryDeleteFile(indexSource);
            }

            PruneEmptyDirectories(clipsSource);
            PruneEmptyDirectories(thumbsSource);
        }
        catch
        {
            Rollback(committed);
            throw;
        }
        finally
        {
            TryDeleteTree(staging);
        }
    }

    public long GetDirectorySize(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return 0;
        }

        var key = Normalize(path);
        lock (_sizeGate)
        {
            if (_sizes.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < SizeCacheTtl)
            {
                return hit.Bytes;
            }
        }

        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(key, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // a file removed mid-scan only means the size is approximate
                }
            }
        }
        catch
        {
            // unreadable folder: report what was counted so far
        }

        lock (_sizeGate)
        {
            _sizes[key] = (total, DateTime.UtcNow);
        }

        return total;
    }

    /// <summary>Case-insensitive, separator-insensitive comparison of two folders.</summary>
    public static bool IsSamePath(string? first, string? second) =>
        first is not null && second is not null &&
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private void ApplySetting(string target)
    {
        _settings.Patch(new { storage = new { clipsDir = target } });
        lock (_sizeGate)
        {
            _sizes.Clear();
        }
    }

    private static bool IsSystemDrive(string fullPath) =>
        string.Equals(Path.GetPathRoot(fullPath)?.TrimEnd('\\', '/'), "C:", StringComparison.OrdinalIgnoreCase);

    private bool OverlapsLibrary(string candidate)
    {
        var sources = new[] { ClipsDirectory, ThumbnailsDirectory, Path.GetDirectoryName(IndexFile) ?? _paths.Data };
        return sources.Any(source =>
            IsUnder(candidate, source) || IsUnder(source, candidate));
    }

    private static bool IsUnder(string path, string root)
    {
        var normalizedRoot = Normalize(root);
        var normalizedPath = Normalize(path);
        return string.Equals(normalizedPath, normalizedRoot, StringComparison.OrdinalIgnoreCase) ||
               normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record SourceFile(string FullPath, string RelativePath, long Length, DateTime WriteTimeUtc);

    private static List<SourceFile> Snapshot(string directory, string? excludeDirectory = null, string? excludeFile = null)
    {
        var files = new List<SourceFile>();
        if (!Directory.Exists(directory))
        {
            return files;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            if (excludeFile is not null && IsSamePath(file, excludeFile))
            {
                continue;
            }

            if (excludeDirectory is not null && IsUnder(file, excludeDirectory))
            {
                continue;
            }

            var info = new FileInfo(file);
            files.Add(new SourceFile(file, Path.GetRelativePath(directory, file), info.Length, info.LastWriteTimeUtc));
        }

        return files;
    }

    private static void EnsureNoConflicts(IReadOnlyList<SourceFile> files, string target)
    {
        foreach (var file in files)
        {
            if (File.Exists(Path.Combine(target, file.RelativePath)))
            {
                throw new IOException($"Já existe um arquivo com o mesmo nome em {target}: {file.RelativePath}. Nada foi movido.");
            }
        }
    }

    private static void EnsureFreeSpace(string target, long needed)
    {
        try
        {
            var root = Path.GetPathRoot(target);
            if (root is null)
            {
                return;
            }

            var available = new DriveInfo(root).AvailableFreeSpace;
            if (available < needed + 16L * 1024 * 1024)
            {
                throw new IOException(
                    $"Espaço insuficiente em {root}: são necessários {needed / (double)(1L << 20):0} MB e há {available / (double)(1L << 20):0} MB livres.");
            }
        }
        catch (IOException)
        {
            throw;
        }
        catch
        {
            // UNC path / unreadable drive: the copy itself will report a real failure
        }
    }

    private static async Task CopyFilesAsync(IReadOnlyList<SourceFile> files, string destination, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(destination, file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            await using var input = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Every source file must exist in the copy with the exact same length.</summary>
    private static void VerifyFiles(IReadOnlyList<SourceFile> files, string copy)
    {
        foreach (var file in files)
        {
            var copied = Path.Combine(copy, file.RelativePath);
            if (!File.Exists(copied))
            {
                throw new IOException($"A cópia de {file.RelativePath} não foi encontrada. Nada foi removido da origem.");
            }

            if (new FileInfo(copied).Length != file.Length)
            {
                throw new IOException($"A cópia de {file.RelativePath} ficou incompleta. Nada foi removido da origem.");
            }
        }
    }

    private static void MoveFiles(string staged, string target, List<string> committed)
    {
        if (!Directory.Exists(staged))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(staged, file);
            var destination = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(file, destination);
            committed.Add(destination);
        }
    }

    /// <summary>Deletes only the snapshot files that were not modified since it was taken.</summary>
    private static void DeleteSnapshot(IReadOnlyList<SourceFile> files)
    {
        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(file.FullPath))
                {
                    continue;
                }

                var current = new FileInfo(file.FullPath);
                if (current.Length == file.Length && current.LastWriteTimeUtc == file.WriteTimeUtc)
                {
                    File.Delete(file.FullPath);
                }
            }
            catch
            {
                // A locked file is kept: leaving a duplicate is always better than losing it.
            }
        }
    }

    private static void PruneEmptyDirectories(string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
            {
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }

            if (!Directory.EnumerateFileSystemEntries(root).Any())
            {
                Directory.Delete(root);
            }
        }
        catch
        {
            // empty folders are cosmetic; never fail a completed move because of them
        }
    }

    private static void Rollback(List<string> committed)
    {
        for (var i = committed.Count - 1; i >= 0; i--)
        {
            TryDeleteFile(committed[i]);
        }

        committed.Clear();
    }

    private static void TryDeleteTree(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // best effort
        }
    }

    private static void TryDeleteFile(string file)
    {
        try
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch
        {
            // best effort - the copy in the new location is already verified
        }
    }
}
