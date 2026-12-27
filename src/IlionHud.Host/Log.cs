using System.Text;

namespace IlionHud.Host;

/// <summary>One file per day, appended, never throws. A HUD that dies on a log write is worse than a silent one.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _file;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : message + " :: " + ex.GetType().Name + ": " + ex.Message);

    public static string CurrentFile
    {
        get
        {
            lock (Gate) return _file ??= Path.Combine(AppPaths.Logs, $"hud-{DateTime.Now:yyyyMMdd}.log");
        }
    }

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level,-5} {message}";
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.Logs);
                File.AppendAllText(CurrentFile, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the host down.
        }

        // The same line in the package's own folder, which the widget can read. Without this, a
        // host that dies before it can answer leaves the widget with nothing to show.
        try
        {
            lock (Gate)
            {
                var folder = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
                File.AppendAllText(Path.Combine(folder, "host.log"), line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Not inside the package: the file log above is the one that matters there.
        }
    }
}
