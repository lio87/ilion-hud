using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IlionHud.Host;

public sealed class ExeNameEntry
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("appid")] public string? AppId { get; set; }
    [JsonPropertyName("seen")] public int Seen { get; set; }
    [JsonPropertyName("updated")] public string Updated { get; set; } = "";
}

public sealed class ExeNameBook
{
    [JsonPropertyName("note")]
    public string Note { get; set; } =
        "Learned on this device: every time the HUD recognises a game, it records its exe name here. " +
        "Nothing in this file comes from a third-party list, so it carries no licence and no outside claim.";

    [JsonPropertyName("entries")]
    public Dictionary<string, ExeNameEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The exe-name database. It answers one question: what game is this process?
///
/// Two halves. The learned half fills itself: every game the HUD finds in a launcher library
/// teaches it that exe name, so a second copy of that game (moved, repacked, portable) is still
/// named properly. The derived half handles the names games actually ship: "X-Win64-Shipping.exe"
/// is X, "Game.exe" is the folder above it. No third-party dataset is bundled, so there is no
/// licence to honour and no claim that came from somewhere else.
/// </summary>
public static class ExeNames
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly object Gate = new();
    private static ExeNameBook? _book;

    private static readonly string[] Noise =
    {
        "win64", "win32", "shipping", "x64", "x86", "dx11", "dx12", "vulkan", "retail",
        "steam", "mp", "sp", "client", "app", "bin", "launcher", "start", "play", "release",
    };

    private static readonly string[] Generic = { "", "game", "launcher", "client", "app", "bin", "start", "play", "ship" };

    private static readonly Regex Camel = new("(?<=[a-z0-9])(?=[A-Z])", RegexOptions.CultureInvariant);
    private static readonly Regex Digits = new("(?<=[A-Za-z])(?=[0-9])", RegexOptions.CultureInvariant);

    public static string File_ => Path.Combine(AppPaths.Root, "exe-names.json");

    private static ExeNameBook Book
    {
        get
        {
            lock (Gate)
            {
                if (_book is not null) return _book;
                try
                {
                    if (File.Exists(File_))
                        _book = JsonSerializer.Deserialize<ExeNameBook>(File.ReadAllText(File_), Options);
                }
                catch (Exception ex)
                {
                    Log.Warn("The exe-name book could not be read: " + ex.Message);
                }

                return _book ??= new ExeNameBook();
            }
        }
    }

    public static int Count => Book.Entries.Count;

    public static ExeNameEntry? Find(string exePath)
    {
        var key = Path.GetFileName(exePath);
        if (string.IsNullOrWhiteSpace(key)) return null;
        return Book.Entries.TryGetValue(key, out var entry) ? entry : null;
    }

    /// <summary>Records that this exe is this game. Cheap, idempotent, written once per game.</summary>
    public static void Learn(string exePath, string title, string? appId)
    {
        var key = Path.GetFileName(exePath);
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(title)) return;

        lock (Gate)
        {
            var book = Book;
            if (!book.Entries.TryGetValue(key, out var entry))
            {
                entry = new ExeNameEntry();
                book.Entries[key] = entry;
            }

            entry.Title = title;
            if (!string.IsNullOrWhiteSpace(appId)) entry.AppId = appId;
            entry.Seen++;
            entry.Updated = DateTime.Now.ToString("yyyy-MM-dd");

            try
            {
                Directory.CreateDirectory(AppPaths.Root);
                File.WriteAllText(File_, JsonSerializer.Serialize(book, Options));
            }
            catch (Exception ex)
            {
                Log.Warn("The exe-name book could not be saved: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// The best name we can give this exe: the learned one, else the exe name cleaned up,
    /// else the folder above it. Empty when nothing sensible can be made of it.
    /// </summary>
    public static string TitleFrom(string exePath)
    {
        var known = Find(exePath);
        if (known is not null && !string.IsNullOrWhiteSpace(known.Title)) return known.Title;

        var fromExe = Words(Path.GetFileNameWithoutExtension(exePath));
        if (!IsGeneric(fromExe)) return fromExe;

        var folder = Path.GetFileName(Path.GetDirectoryName(exePath) ?? "");
        var fromFolder = Words(folder);
        return IsGeneric(fromFolder) ? "" : fromFolder;
    }

    private static bool IsGeneric(string value) =>
        Generic.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);

    private static string Words(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";

        var cleaned = raw.Replace('_', ' ').Replace('.', ' ').Replace('-', ' ');
        var parts = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !Noise.Contains(part, StringComparer.OrdinalIgnoreCase))
            .ToArray();

        if (parts.Length == 0) return "";

        var spaced = string.Join(" ", parts.Select(part => Digits.Replace(Camel.Replace(part, " "), " ")));
        var words = spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpper(word[0], CultureInfo.InvariantCulture) + word.Substring(1));

        return string.Join(" ", words);
    }
}
