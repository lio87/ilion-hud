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

                var window = process.MainWindowHandle != IntPtr.Zero;

                var game = scan.Games.FirstOrDefault(g =>
                    exe.StartsWith(g.Root, StringComparison.OrdinalIgnoreCase));

                if (game is not null)
                {
                    // Every game the HUD recognises teaches the exe-name book its name, so a copy
                    // of the same game outside a launcher is still identified later.
                    var appId = game.Platform.Equals("Steam", StringComparison.OrdinalIgnoreCase) ? game.Id : null;
                    ExeNames.Learn(exe, game.Name, appId);
                }
                else
                {
                    if (!window) continue;
                    game = KnownElsewhere(exe);
                    if (game is null) continue;
                }

                var dir = Path.GetDirectoryName(exe);
                if (string.IsNullOrEmpty(dir)) continue;

                candidates.Add((new RunningGame(game, exe, dir, process.Id), window, process.WorkingSet64));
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

    /// <summary>
    /// A game that is not in any launcher library. Two things make it one: the exe-name book
    /// knows it, or its folder already carries ILION or OptiScaler. A window alone is never
    /// enough, so a browser or a launcher updater is not mistaken for a game.
    /// </summary>
    private static LibraryGame? KnownElsewhere(string exe)
    {
        var dir = Path.GetDirectoryName(exe);
        if (string.IsNullOrEmpty(dir)) return null;

        var learned = ExeNames.Find(exe);
        var installed = File.Exists(Path.Combine(dir, "OptiScaler.ini"))
                        || Directory.Exists(Path.Combine(dir, "ILION"));
        if (learned is null && !installed) return null;

        var title = learned is not null && learned.Title.Length > 0 ? learned.Title : ExeNames.TitleFrom(exe);
        if (string.IsNullOrWhiteSpace(title)) return null;

        var id = "exe:" + Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        return new LibraryGame(id, title, "Outside a launcher", dir, Path.GetFileName(exe));
    }
}
