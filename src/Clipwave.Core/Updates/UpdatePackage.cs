using System.IO.Compression;

namespace Clipwave.Core.Updates;

/// <summary>Unpacks a verified update zip into a versioned staging folder.</summary>
public static class UpdatePackage
{
    /// <summary>
    /// Extracts <paramref name="zipPath"/> into <c>&lt;updatesDir&gt;/staging-&lt;version&gt;</c>,
    /// recreating it first. Entries that would escape the staging folder (zip-slip) abort the
    /// whole extraction: a package like that is hostile, not merely broken.
    /// </summary>
    public static string Extract(string zipPath, string updatesDir, UpdateVersion version)
    {
        var target = Path.Combine(updatesDir, $"staging-{version}");
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.CreateDirectory(target);
        var root = Path.GetFullPath(target);

        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) ||
                    entry.FullName.EndsWith('/') ||
                    entry.FullName.EndsWith('\\'))
                {
                    // directory entry
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new UpdateException($"O pacote contém um caminho inválido: {entry.FullName}");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);
            }
        }
        catch (Exception error) when (error is not UpdateException)
        {
            throw new UpdateException("Não foi possível extrair o pacote de atualização.", error);
        }

        return target;
    }
}
