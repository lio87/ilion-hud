using System.Globalization;
using System.Text;

namespace IlionHud.Host;

/// <summary>
/// Finds a recorded crash of the game the HUD is pointed at, and says what Windows recorded about
/// it. Windows Error Reporting keeps a report per crash under ProgramData, as plain text, so this
/// needs no event-log package and no service.
///
/// The rule this follows: it reports the <b>faulting module</b>, which is where the crash was
/// raised, and never claims it caused the crash. A fault in dxgi.dll is a strong hint that the
/// injected upscaler was involved; a fault in the game's own exe is not evidence against it.
/// </summary>
public static class CrashReports
{
    public sealed record Report(string When, string App, string Module, string ModuleVersion, string Path);

    private static readonly string[] Roots =
    {
        @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive",
        @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue",
    };

    /// <summary>The newest report for this exe, or null when Windows has not recorded one recently.</summary>
    public static Report? Find(string exeName, TimeSpan window, DateTime? now = null)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return null;

        var until = now ?? DateTime.Now;
        var since = until - window;
        Report? newest = null;

        foreach (var root in Roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;

                foreach (var folder in Directory.EnumerateDirectories(root))
                {
                    var stamp = FolderTime(folder);
                    if (stamp is null || stamp < since || stamp > until.AddDays(1)) continue;

                    foreach (var file in Directory.EnumerateFiles(folder, "*.wer"))
                    {
                        var report = Parse(File.ReadAllText(file), stamp.Value, file);
                        if (report is null) continue;
                        if (!report.App.Equals(exeName, StringComparison.OrdinalIgnoreCase)) continue;

                        if (newest is null || string.CompareOrdinal(report.When, newest.When) > 0) newest = report;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Could not read crash reports under " + root + ": " + ex.Message);
            }
        }

        return newest;
    }

    /// <summary>Reads one .wer file. Null when it is not an application crash or names no module.</summary>
    public static Report? Parse(string text, DateTime fallbackTime, string path)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var signals = new Dictionary<int, string>();

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var cut = line.IndexOf('=');
            if (cut <= 0) continue;

            var key = line.Substring(0, cut);
            var value = line.Substring(cut + 1).Trim();

            if (key.StartsWith("Sig[", StringComparison.OrdinalIgnoreCase) && key.EndsWith("].Value", StringComparison.OrdinalIgnoreCase))
            {
                var number = key.Substring(4, key.Length - 4 - "].Value".Length);
                if (int.TryParse(number, out var index)) signals[index] = value;
                continue;
            }

            values[key] = value;
        }

        var eventType = values.TryGetValue("EventType", out var type) ? type : "";
        if (eventType.Length > 0 && !eventType.Equals("APPCRASH", StringComparison.OrdinalIgnoreCase)) return null;

        var app = signals.TryGetValue(0, out var name0) ? name0
            : values.TryGetValue("AppName", out var appName) ? appName
            : Path.GetFileName(values.TryGetValue("AppPath", out var appPath) ? appPath : "");

        if (string.IsNullOrWhiteSpace(app)) return null;

        // Sig[3] is the faulting module for an APPCRASH; Sig[1]/Sig[2] are the app version and stamp.
        var module = signals.TryGetValue(3, out var moduleName) ? moduleName : "";
        var moduleVersion = signals.TryGetValue(4, out var version) ? version : "";

        if (string.IsNullOrWhiteSpace(module))
        {
            module = values.TryGetValue("FaultingModule", out var faulting) ? faulting : "";
            if (string.IsNullOrWhiteSpace(moduleVersion) && values.TryGetValue("FaultingModuleVersion", out var faultingVersion))
                moduleVersion = faultingVersion;
        }

        var when = fallbackTime;
        if (values.TryGetValue("EventTime", out var eventTime) && long.TryParse(eventTime, out var fileTime) && fileTime > 0)
        {
            try { when = DateTime.FromFileTimeUtc(fileTime).ToLocalTime(); }
            catch { /* keep the folder time */ }
        }

        return new Report(
            when.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            app,
            string.IsNullOrWhiteSpace(module) ? "unknown module" : module,
            moduleVersion,
            path);
    }

    private static DateTime? FolderTime(string folder)
    {
        // Report folders are named ReportArchive\AppCrash_<exe>_<hash>\... or ReportQueue\ReportNNNN.wer
        try
        {
            var info = new DirectoryInfo(folder);
            if (info.Exists) return info.LastWriteTime;
        }
        catch
        {
            // A folder that vanishes mid-scan is not an error worth reporting.
        }

        return null;
    }

    /// <summary>One line the HUD can show, with no claim about the cause.</summary>
    public static string Describe(Report report)
    {
        var builder = new StringBuilder();
        builder.Append("A crash was recorded on ").Append(report.When);
        builder.Append(". Windows recorded the fault in ").Append(report.Module);
        if (!string.IsNullOrWhiteSpace(report.ModuleVersion)) builder.Append(" (").Append(report.ModuleVersion).Append(')');
        builder.Append('.');
        return builder.ToString();
    }
}
