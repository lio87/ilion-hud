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
            var shared = PackageFolder();
            if (shared is not null)
            {
                lock (Gate) File.AppendAllText(Path.Combine(shared, "host.log"), line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Not inside the package: the file log above is the one that matters there.
        }
    }

    /// <summary>The folder the widget can read, for a file that has to outlive this process.</summary>
    public static string? SharedFolder() => PackageFolder();

    /// <summary>The package's LocalState folder, found through the package identity this process has.</summary>
    private static string? PackageFolder()
    {
#if WINDOWS
        try
        {
            var family = Windows.ApplicationModel.Package.Current.Id.FamilyName;
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", family, "LocalState");
            return Directory.Exists(folder) ? folder : null;
        }
        catch
        {
            return null;
        }
#else
        // The unit tests compile this file for plain .NET, where there is no package identity.
        return null;
#endif
    }
}
