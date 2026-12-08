using System.Text;

namespace Clipwave.Core.Storage;

/// <summary>
/// Crash-safe file write: the content is flushed to disk before the rename, so a power
/// loss leaves either the old file or the complete new one - never an empty half-write.
/// </summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string contents)
    {
        var tmp = path + ".tmp";
        var bytes = Encoding.UTF8.GetBytes(contents);
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }

        File.Move(tmp, path, overwrite: true);
    }
}
