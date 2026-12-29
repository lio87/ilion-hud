using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IlionHud.Host;

/// <summary>
/// What the OptiScaler wiki says about a game, as facts rather than text: is it listed as working,
/// does the wiki report a crash, does it name a specific loader, is it an online game.
///
/// Licence: OptiScaler is GPL-3.0 and its wiki carries no separate licence, so nothing from the
/// wiki is copied here. The file holds each game's name, status, inputs, whether OptiPatcher is
/// listed, and which kind of problem the wiki mentions, with the page as the source. The sentences
/// shown to the user are written here, not taken from the wiki.
/// </summary>
public static class GameNotes
{
    public sealed class Entry
    {
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("compatibility")] public string Compatibility { get; set; } = "unclear";
        [JsonPropertyName("issues")] public List<string> Issues { get; set; } = new();
        [JsonPropertyName("optipatcher")] public bool OptiPatcher { get; set; }
        [JsonPropertyName("inputs")] public string Inputs { get; set; } = "";
        [JsonPropertyName("source")] public string Source { get; set; } = "";
        [JsonPropertyName("checked")] public string Checked { get; set; } = "";
    }

    /// <summary>
    /// A known issue from MFG Unlocker's own release notes. Kept apart from the wiki entries on
    /// purpose: different source, different date, and it is the author's word, not the wiki's.
    /// </summary>
    public sealed class KnownIssue
    {
        /// <summary>Games it applies to; empty means it applies to any game.</summary>
        [JsonPropertyName("games")] public List<string> Games { get; set; } = new();
        [JsonPropertyName("text")] public string Text { get; set; } = "";
        [JsonPropertyName("source")] public string Source { get; set; } = "";
        [JsonPropertyName("checked")] public string Checked { get; set; } = "";
    }

    public sealed class Book
    {
        [JsonPropertyName("note")] public string Note { get; set; } = "";
        [JsonPropertyName("categories")] public Dictionary<string, string> Categories { get; set; } = new();
        [JsonPropertyName("games")] public List<Entry> Games { get; set; } = new();
        [JsonPropertyName("mfgKnownIssues")] public List<KnownIssue> MfgKnownIssues { get; set; } = new();
    }

    /// <summary>The MFG Unlocker known issues that apply to this game, general ones included.</summary>
    public static List<KnownIssue> KnownIssuesFor(string? gameName, Book? book = null)
    {
        var found = new List<KnownIssue>();
        var all = (book ?? Load()).MfgKnownIssues;
        if (all.Count == 0) return found;

        var name = Key(gameName ?? "");
        foreach (var issue in all)
        {
            if (issue.Games.Count == 0) { found.Add(issue); continue; }
            foreach (var applies in issue.Games)
                if (name.Length > 0 && name.Contains(Key(applies), StringComparison.Ordinal))
                {
                    found.Add(issue);
                    break;
                }
        }

        return found;
    }

    private static readonly Regex Noise = new("[^a-z0-9]", RegexOptions.CultureInvariant);
    private static Book? _book;

    public static Book Load()
    {
        if (_book is not null) return _book;

        try
        {
            var path = AppPaths.Bundled("game-notes.json");
            if (File.Exists(path))
            {
                _book = JsonSerializer.Deserialize<Book>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
        }
        catch (Exception ex)
        {
            Log.Warn("The game notes could not be read: " + ex.Message);
        }

        return _book ??= new Book();
    }

    /// <summary>The entry for this game, matched on the name with punctuation and case ignored.</summary>
    public static Entry? Find(string? gameName, Book? book = null)
    {
        if (string.IsNullOrWhiteSpace(gameName)) return null;

        var wanted = Key(gameName);
        if (wanted.Length < 3) return null;

        Entry? partial = null;
        foreach (var entry in (book ?? Load()).Games)
        {
            var key = Key(entry.Title);
            if (key.Length == 0) continue;

            if (key == wanted) return entry;

            // A game often shows up with a subtitle the wiki does not use ("Game: Deluxe" vs "Game").
            if (partial is null && wanted.StartsWith(key, StringComparison.Ordinal) && key.Length >= 6) partial = entry;
        }

        return partial;
    }

    /// <summary>One line for the HUD, built from the categories, with no claim beyond what is listed.</summary>
    public static string Describe(Entry entry, Book? book = null)
    {
        var parts = new List<string>();
        var categories = (book ?? Load()).Categories;

        foreach (var issue in entry.Issues)
        {
            if (categories.TryGetValue(issue, out var text) && text.Length > 0) parts.Add(text);
        }

        if (parts.Count == 0) return "The OptiScaler wiki lists this game as " + entry.Compatibility + ".";

        var head = entry.Compatibility == "not-working" ? "The OptiScaler wiki lists this game as not working" : "The OptiScaler wiki lists this game as working";
        return head + ", and notes that it " + string.Join("; and that it ", parts) + ".";
    }

    private static string Key(string value) => Noise.Replace(value.ToLowerInvariant(), "");
}
