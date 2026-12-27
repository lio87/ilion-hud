using System.Text.Json;

namespace IlionHud.Host;

/// <summary>
/// Steam's own Steam Deck compatibility rating for a game, asked for by app id and cached for a
/// month. It is one of the few per-game signals that exists for almost every game on this device,
/// and it is the only Deck source used here: Steam rates the game itself, so the widget can say
/// "Steam says Verified on Deck" without repeating anyone's opinion.
///
/// What it is not: a rating of this chip. Deck runs SteamOS on a different APU, so a Verified
/// game is a game that works with a controller and readable text on a small screen, not a game
/// proven to hit 60 at 17 W here. The widget prints the source next to the word.
/// </summary>
public static class DeckRating
{
    private const string Endpoint = "https://store.steampowered.com/saleaction/ajaxgetdeckappcompatibilityreport?l=english&nAppID=";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly Dictionary<uint, (string Rating, DateTime At)> Cache = new();
    private static readonly HashSet<uint> InFlight = new();
    private static readonly object Gate = new();

    public static string CacheFile => Path.Combine(AppPaths.Root, "deck-ratings.json");

    /// <summary>Verified, Playable or Unsupported, from the cache only. Null means not looked up yet.</summary>
    public static string? Cached(uint appId)
    {
        lock (Gate)
        {
            if (Cache.Count == 0) Load();
            if (!Cache.TryGetValue(appId, out var entry)) return null;
            if (DateTime.UtcNow - entry.At > TimeSpan.FromDays(30)) return null;
            return entry.Rating;
        }
    }

    /// <summary>Asks Steam once per app id, in the background. Never throws, never blocks the HUD.</summary>
    public static void RefreshInBackground(uint appId)
    {
        lock (Gate)
        {
            if (Cached(appId) is not null) return;
            if (!InFlight.Add(appId)) return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var body = await Http.GetStringAsync(Endpoint + appId).ConfigureAwait(false);
                using var document = JsonDocument.Parse(body);

                if (!document.RootElement.TryGetProperty("results", out var results)) return;
                if (!results.TryGetProperty("resolved_category", out var category)) return;

                var rating = category.GetInt32() switch
                {
                    1 => "Unsupported",
                    2 => "Playable",
                    3 => "Verified",
                    _ => null,
                };

                if (rating is null) return;

                lock (Gate)
                {
                    Cache[appId] = (rating, DateTime.UtcNow);
                    Save();
                }
            }
            catch (Exception ex)
            {
                Log.Info("No Deck rating for app " + appId + ": " + ex.Message);
            }
            finally
            {
                lock (Gate) InFlight.Remove(appId);
            }
        });
    }

    private static void Load()
    {
        try
        {
            if (!File.Exists(CacheFile)) return;
            var stored = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CacheFile));
            if (stored is null) return;

            foreach (var pair in stored)
            {
                if (!uint.TryParse(pair.Key, out var appId)) continue;
                var at = File.GetLastWriteTimeUtc(CacheFile);
                Cache[appId] = (pair.Value, at);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("The Deck rating cache could not be read: " + ex.Message);
        }
    }

    private static void Save()
    {
        try
        {
            var stored = new Dictionary<string, string>();
            foreach (var pair in Cache) stored[pair.Key.ToString()] = pair.Value.Rating;

            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(CacheFile, JsonSerializer.Serialize(stored, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Log.Warn("The Deck rating cache could not be saved: " + ex.Message);
        }
    }
}
