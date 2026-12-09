using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

public sealed class UpdateApplierTests
{
    [Fact]
    public void Script_waits_for_the_pid_copies_relaunches_and_self_deletes()
    {
        var script = UpdateApplier.GenerateApplyScript(
            installDir: @"D:\Apps\Clipwave\",
            stagingDir: @"D:\Clipwave\cache\updates\staging-0.3.0",
            exeName: "Clipwave.exe",
            processId: 4242);

        Assert.Contains("set \"CLIPWAVE_PID=4242\"", script);
        Assert.Contains("set \"INSTALL_DIR=D:\\Apps\\Clipwave\"", script);
        Assert.Contains("set \"STAGING_DIR=D:\\Clipwave\\cache\\updates\\staging-0.3.0\"", script);
        Assert.Contains(":wait", script);
        Assert.Contains("tasklist /FI \"PID eq %CLIPWAVE_PID%\"", script);
        Assert.Contains("goto wait", script);
        Assert.Contains("robocopy \"%STAGING_DIR%\" \"%INSTALL_DIR%\" /E", script);
        Assert.Contains("start \"\" \"%INSTALL_DIR%\\%EXE_NAME%\"", script);
        Assert.Contains("del \"%~f0\"", script);
        // CRLF: cmd.exe needs Windows line endings on the .cmd file.
        Assert.Contains("\r\n", script);
    }

    [Fact]
    public void Script_keeps_paths_with_spaces_quoted()
    {
        var script = UpdateApplier.GenerateApplyScript(
            @"D:\Japa Flow Studio\Clipwave",
            @"D:\Japa Flow Studio\Temp\staging-1.0.0",
            "Clipwave.exe",
            7);

        Assert.Contains("set \"INSTALL_DIR=D:\\Japa Flow Studio\\Clipwave\"", script);
        Assert.Contains("robocopy \"%STAGING_DIR%\" \"%INSTALL_DIR%\"", script);
    }

    [Fact]
    public void Writable_probe_matches_the_directory()
    {
        using var dir = new TestDirectory();
        Assert.True(UpdateApplier.IsDirectoryWritable(dir.Root));
        Assert.False(UpdateApplier.IsDirectoryWritable(Path.Combine(dir.Root, "missing")));
        Assert.Empty(Directory.GetFiles(dir.Root));
    }
}
