using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class AppPathsTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Create_RefusesSystemDrive()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AppPaths.Create(@"C:\Clipwave", createDirectories: false));
        Assert.Contains("must not live on C:", error.Message);
    }

    [Theory]
    [InlineData("c:\\Clipwave")]
    [InlineData("C:/Clipwave/nested")]
    public void Create_RefusesSystemDrive_AnyCaseOrSeparator(string path)
    {
        Assert.Throws<InvalidOperationException>(() => AppPaths.Create(path, createDirectories: false));
    }

    [Fact]
    public void Create_MakesAllSubdirectories()
    {
        var root = _dir.Sub("data");
        var paths = AppPaths.Create(root);

        Assert.Equal(Path.GetFullPath(root), paths.Data);
        foreach (var dir in new[] { paths.Data, paths.Clips, paths.Thumbnails, paths.Logs, paths.Buffer, paths.Settings, paths.Projects, paths.Media })
        {
            Assert.True(Directory.Exists(dir), $"{dir} should exist");
        }
    }

    [Fact]
    public void Create_UsesEnvironmentOverride()
    {
        var root = _dir.Sub("env-data");
        var previous = Environment.GetEnvironmentVariable(AppPaths.DataDirEnvVar);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirEnvVar, root);
            var paths = AppPaths.Create(createDirectories: false);
            Assert.Equal(Path.GetFullPath(root), paths.Data);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataDirEnvVar, previous);
        }
    }
}
