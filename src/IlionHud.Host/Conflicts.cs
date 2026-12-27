using System.Diagnostics;

namespace IlionHud.Host;

/// <summary>
/// Things on an Ally that fight ILION, found by looking only: a process that injects or limits
/// frames, and a second proxy DLL sitting beside the game's exe. Nothing here changes a setting on
/// his machine; the widget says what it sees and he decides.
///
/// The rules are separated from the reading, so they can be tested without a PC full of overlays.
/// </summary>
public static partial class Conflicts
{
    public sealed record Conflict(string What, string Why);

    /// <summary>Process names (without .exe) that inject, limit or take frames away from the game.</summary>
    public static readonly (string Name, string Why)[] KnownProcesses =
    {
        ("ArmouryCrate", "Armoury Crate sets the power profile and can hold its own FPS limit; two limiters fight and the lower one wins"),
        ("ArmouryCrateSE", "Armoury Crate SE sets the power profile and can hold its own FPS limit; two limiters fight and the lower one wins"),
        ("CommandCenter", "ASUS Command Center also holds framework files, which is why an install can fail while it runs"),
        ("RTSS", "RivaTuner holds its own frame limiter, and its overlay is drawn before ILION's frames are counted"),
        ("SpecialK", "Special K injects into the same swap chain and can replace the frame pacing ILION sets"),
        ("MSIAfterburner", "Afterburner's overlay and limiter can override the 60 cap ILION writes"),
    };

    /// <summary>DLL names a game loads in place of the system one. dxgi is ILION's own, so it is only
    /// reported when ILION is not the one in the folder.</summary>
    public static readonly string[] ProxyNames =
    {
        "dxgi.dll", "d3d12.dll", "d3d11.dll", "winmm.dll", "dinput8.dll",
        "version.dll", "winhttp.dll", "wininet.dll", "dbghelp.dll",
    };

    /// <summary>What a list of running processes and a list of file names in the game folder add up to.</summary>
    public static List<Conflict> From(IEnumerable<string> runningProcesses, IEnumerable<string> filesInGameFolder, bool ilionInstalled)
    {
        var found = new List<Conflict>();

        var processes = runningProcesses
            .Select(p => Path.GetFileNameWithoutExtension(p.Trim()))
            .Where(p => p.Length > 0)
            .ToList();

        foreach (var (name, why) in KnownProcesses)
        {
            var hit = processes.FirstOrDefault(p => p.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) found.Add(new Conflict(hit, why));
        }

        foreach (var file in filesInGameFolder)
        {
            var name = Path.GetFileName(file);
            var known = ProxyNames.FirstOrDefault(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (known is null) continue;

            // In an ILION game the dxgi.dll in the folder is the engine itself.
            if (ilionInstalled && known.Equals("dxgi.dll", StringComparison.OrdinalIgnoreCase)) continue;

            found.Add(new Conflict(name,
                "the game loads one proxy DLL with this name; if another tool put this one here, ILION's is not the one that loads"));
        }

        return found;
    }
}
