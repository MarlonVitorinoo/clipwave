namespace Clipwave.Core.Logging;

/// <summary>Append-only file logger. Logging failures are swallowed: they must never crash the app.</summary>
public sealed class AppLogger
{
    private readonly object _gate = new();
    private readonly string _file;

    public AppLogger(string logsDirectory, string fileName = "clipwave.log")
    {
        Directory.CreateDirectory(logsDirectory);
        _file = Path.Combine(logsDirectory, fileName);
    }

    public string FilePath => _file;

    public void Info(string message) => Write("INFO", message, null);

    public void Warn(string message) => Write("WARN", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        var detail = exception is null ? "" : $" :: {exception.GetType().Name}: {exception.Message}";
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}{detail}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                File.AppendAllText(_file, line);
            }
            catch
            {
                // logging is best effort
            }
        }
    }
}
