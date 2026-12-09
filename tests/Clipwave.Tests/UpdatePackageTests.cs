using System.IO.Compression;
using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

public sealed class UpdatePackageTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string CreateZip(params (string Name, string Content)[] entries)
    {
        var zipPath = _dir.Sub("package.zip");
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        return zipPath;
    }

    [Fact]
    public void Extracts_into_a_versioned_staging_folder()
    {
        var zip = CreateZip(("Clipwave.exe", "app"), ("data\\app.txt", "dados"), ("empty-dir/", ""));

        var staging = UpdatePackage.Extract(zip, _dir.Sub("updates"), UpdateVersion.Parse("0.3.0"));

        Assert.Equal(Path.Combine(_dir.Sub("updates"), "staging-0.3.0"), staging);
        Assert.Equal("app", File.ReadAllText(Path.Combine(staging, "Clipwave.exe")));
        Assert.Equal("dados", File.ReadAllText(Path.Combine(staging, "data", "app.txt")));
    }

    [Fact]
    public void Replaces_an_existing_staging_folder()
    {
        var zip = CreateZip(("new.txt", "novo"));
        var updates = _dir.Sub("updates");
        Directory.CreateDirectory(Path.Combine(updates, "staging-1.0.0"));
        File.WriteAllText(Path.Combine(updates, "staging-1.0.0", "stale.txt"), "velho");

        var staging = UpdatePackage.Extract(zip, updates, UpdateVersion.Parse("1.0.0"));

        Assert.False(File.Exists(Path.Combine(staging, "stale.txt")));
        Assert.True(File.Exists(Path.Combine(staging, "new.txt")));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("nested/../../evil.txt")]
    public void Zip_slip_entries_abort_the_extraction(string entryName)
    {
        var zip = CreateZip(("ok.txt", "ok"), (entryName, "malicioso"));
        var stagingRoot = _dir.Sub("updates");

        Assert.Throws<UpdateException>(() => UpdatePackage.Extract(zip, stagingRoot, UpdateVersion.Parse("1.0.0")));
        Assert.False(File.Exists(_dir.Sub("evil.txt")));
        Assert.False(File.Exists(Path.Combine(stagingRoot, "..", "evil.txt")));
    }
}
