using System.Diagnostics;
using Ilion.Client;

namespace IlionHud.Host;

public sealed record RunningGame(LibraryGame Game, string ExePath, string ExeDir, int ProcessId);

/// <summary>
/// Finds the game the player is in. Game Bar owns the foreground window while it is open,
/// so the foreground window is useless here: instead every running process is matched
/// against the game libraries ILION-Setup already knows about.
/// </summary>
public static class GameLocator
{
    private static readonly string[] Ignored =
    {
        "GameBar", "XboxGameBar", "IlionHud", "explorer", "steam", "steamwebhelper",
        "EpicGamesLauncher", "GalaxyClient", "Battle.net", "EADesktop", "UbisoftConnect", "RockstarService",
    };

    public static RunningGame? Detect(LibraryScan scan)
    {
        var candidates = new List<(RunningGame Game, bool Window, long WorkingSet)>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.Id == Environment.ProcessId) continue;
                var name = process.ProcessName;
                if (Ignored.Any(i => name.Contains(i, StringComparison.OrdinalIgnoreCase))) continue;

                var exe = process.MainModule?.FileName;
                if (string.IsNullOrEmpty(exe)) continue;

                var game = scan.Games.FirstOrDefault(g =>
                    exe.StartsWith(g.Root, StringComparison.OrdinalIgnoreCase));
                if (game is null) continue;

                var dir = Path.GetDirectoryName(exe);
                if (string.IsNullOrEmpty(dir)) continue;

                candidates.Add((new RunningGame(game, exe, dir, process.Id), process.MainWindowHandle != IntPtr.Zero, process.WorkingSet64));
            }
            catch
            {
                // Access denied on another user's process, or it exited mid-scan.
            }
            finally
            {
                process.Dispose();
            }
        }

        return candidates
            .OrderByDescending(c => c.Window)
            .ThenByDescending(c => c.WorkingSet)
            .Select(c => c.Game)
            .FirstOrDefault();
    }
}
