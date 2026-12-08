namespace Clipwave.Tests;

/// <summary>Unique scratch directory under the test project's .test-tmp, removed on dispose.</summary>
public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        var root = FindRepoRoot();
        var baseDir = Path.Combine(root, ".test-tmp");
        Directory.CreateDirectory(baseDir);
        Root = Path.Combine(baseDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string Sub(params string[] parts) =>
        Path.Combine(new[] { Root }.Concat(parts).ToArray());

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // best effort: a locked file must not fail the test run
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Clipwave.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException($"Clipwave.sln not found above {AppContext.BaseDirectory}");
    }
}
