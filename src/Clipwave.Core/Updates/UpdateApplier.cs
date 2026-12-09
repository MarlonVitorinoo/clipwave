using System.Diagnostics;
using System.Text;

namespace Clipwave.Core.Updates;

/// <summary>
/// Produces the small .cmd script that finishes the update after the app exits: it waits for
/// this process id to disappear, mirrors the staging folder over the install folder with
/// robocopy, relaunches the exe and deletes itself.
/// </summary>
public static class UpdateApplier
{
    public const string ScriptFileName = "apply-update.cmd";

    /// <summary>Pure: the exact batch file written to disk.</summary>
    public static string GenerateApplyScript(string installDir, string stagingDir, string exeName, int processId)
    {
        var install = installDir.TrimEnd('\\', '/');
        var staging = stagingDir.TrimEnd('\\', '/');
        var lines = new[]
        {
            "@echo off",
            "setlocal",
            "rem Clipwave auto-update: waits for the app to exit, copies the staged build and relaunches it.",
            $"set \"CLIPWAVE_PID={processId}\"",
            $"set \"INSTALL_DIR={install}\"",
            $"set \"STAGING_DIR={staging}\"",
            $"set \"EXE_NAME={exeName}\"",
            "",
            ":wait",
            "tasklist /FI \"PID eq %CLIPWAVE_PID%\" 2>nul | find /I \"%CLIPWAVE_PID%\" >nul",
            "if not errorlevel 1 (",
            "  ping -n 2 127.0.0.1 >nul",
            "  goto wait",
            ")",
            "",
            "robocopy \"%STAGING_DIR%\" \"%INSTALL_DIR%\" /E /COPY:DAT /R:2 /W:1 /NFL /NDL /NJH /NJS /NP",
            "if errorlevel 8 (",
            "  echo A atualizacao falhou ao copiar os arquivos.",
            "  ping -n 6 127.0.0.1 >nul",
            ")",
            "",
            "start \"\" \"%INSTALL_DIR%\\%EXE_NAME%\"",
            "(goto) 2>nul & del \"%~f0\"",
            ""
        };
        return string.Join("\r\n", lines);
    }

    public static void WriteScript(string scriptPath, string content)
    {
        var directory = Path.GetDirectoryName(scriptPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(scriptPath, content, Encoding.ASCII);
    }

    /// <summary>The copy step needs write access to the install folder (portable installs do).</summary>
    public static bool IsDirectoryWritable(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".clipwave-write-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Starts the script hidden; the caller then shuts the app down.</summary>
    public static void StartApplyScript(string scriptPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = scriptPath,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }
}
