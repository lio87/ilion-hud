namespace IlionHud.Host;

public sealed record AntiCheatResult(bool Found, string[] Markers, bool Protected, bool Writable, string? Problem);

/// <summary>
/// Heuristic only: it looks for the anti-cheat installers that ship next to a game exe.
/// It cannot tell whether a game is played online, so the HUD always states the risk
/// instead of promising anything.
/// </summary>
public static class AntiCheat
{
    private static readonly string[] Markers =
    {
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BattlEye", "GameGuard", "start_protected_game.exe",
        "vanguard", "PnkBstrA.exe",
    };

    public static AntiCheatResult Scan(string exeDir)
    {
        var found = new List<string>();
        try
        {
            foreach (var marker in Markers)
            {
                if (Directory.Exists(Path.Combine(exeDir, marker)) || File.Exists(Path.Combine(exeDir, marker + ".exe")))
                    found.Add(marker);
            }

            // One level up catches launchers that keep the anti-cheat beside the game folder.
            var parent = Directory.GetParent(exeDir);
            if (parent is not null)
            {
                foreach (var marker in Markers)
                {
                    if (Directory.Exists(Path.Combine(parent.FullName, marker)) && !found.Contains(marker))
                        found.Add(marker);
                }
            }
        }
        catch (Exception ex)
        {
            return new AntiCheatResult(false, Array.Empty<string>(), IsProtected(exeDir), false, ex.Message);
        }

        var protectedFolder = IsProtected(exeDir);
        var writable = !protectedFolder && CanWrite(exeDir);
        string? problem = protectedFolder
            ? "Windows protects this folder (Xbox / Microsoft Store install). The HUD will not try to write there."
            : writable ? null : "The HUD cannot write in this folder. Try running ILION Setup once as administrator.";

        return new AntiCheatResult(found.Count > 0, found.ToArray(), protectedFolder, writable, problem);
    }

    public static bool IsProtected(string dir) =>
        dir.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) ||
        dir.Contains(@"\WindowsApps", StringComparison.OrdinalIgnoreCase) &&
        dir.EndsWith(@"\WindowsApps", StringComparison.OrdinalIgnoreCase);

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".ilionhud-" + Guid.NewGuid().ToString("N")[..8]);
            using (var fs = File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
