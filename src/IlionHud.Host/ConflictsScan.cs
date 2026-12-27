using System.Diagnostics;
using Ilion.Setup;

namespace IlionHud.Host;

/// <summary>
/// The half that looks at the real machine. Kept apart from the rules so the rules can be tested
/// without a PC full of overlays.
/// </summary>
public static partial class Conflicts
{
    /// <summary>The rules, against this machine and this game folder.</summary>
    public static List<Conflict> Scan(string? exeDir)
    {
        var processes = new List<string>();
        try
        {
            foreach (var process in Process.GetProcesses())
            {
                try { processes.Add(process.ProcessName); }
                catch { /* a process that ended while we looked */ }
                finally { process.Dispose(); }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Could not list processes: " + ex.Message);
        }

        var files = new List<string>();
        var ilion = false;
        if (exeDir is not null && Directory.Exists(exeDir))
        {
            try { files.AddRange(Directory.GetFiles(exeDir).Select(Path.GetFileName)!); }
            catch (Exception ex) { Log.Warn("Could not list the game folder: " + ex.Message); }
            ilion = SetupEngine.InstalledIlion(exeDir) is not null;
        }

        return From(processes, files, ilion);
    }
}

