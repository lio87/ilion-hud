using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlionHud.Host;

/// <summary>One saved configuration for one game.</summary>
public sealed class Profile
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("basedOn")] public string BasedOn { get; set; } = "default";
    [JsonPropertyName("updated")] public string Updated { get; set; } = "";

    /// <summary>"Section/Key" to value, the same shape OptiScaler.ini uses.</summary>
    [JsonPropertyName("settings")] public Dictionary<string, string> Settings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>The profiles of one game, plus which one is active.</summary>
public sealed class ProfileStore
{
    [JsonPropertyName("game")] public string Game { get; set; } = "";
    [JsonPropertyName("active")] public string Active { get; set; } = "default";
    [JsonPropertyName("profiles")] public List<Profile> Profiles { get; set; } = new();
}

/// <summary>
/// Profiles live per game under %LOCALAPPDATA%\IlionHud\profiles, one file per game id.
/// Every game always has the Default profile, and it is the best-for-Z1E set: a new profile
/// is a copy of Default, never a copy of whatever the last game used.
/// </summary>
public static class ProfileFiles
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static Profile Default() => new()
    {
        Id = "default",
        Name = "Default (best for Z1E)",
        BasedOn = "default",
        Updated = DateTime.Now.ToString("yyyy-MM-dd"),
        Settings = BestZ1E.Map(),
    };

    private static string Folder => Path.Combine(AppPaths.Root, "profiles");

    private static string FileFor(string gameId)
    {
        var safe = new string(gameId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        return Path.Combine(Folder, safe + ".json");
    }

    public static ProfileStore Load(string gameId)
    {
        Directory.CreateDirectory(Folder);
        var path = FileFor(gameId);
        ProfileStore? store = null;
        if (File.Exists(path))
        {
            try { store = JsonSerializer.Deserialize<ProfileStore>(File.ReadAllText(path), Options); }
            catch (Exception ex) { Log.Warn("Profiles for " + gameId + " could not be read: " + ex.Message); }
        }

        store ??= new ProfileStore { Game = gameId };
        store.Game = gameId;

        // Default is not deletable and always exists; its values follow the shipped set.
        var standard = Default();
        var existing = store.Profiles.FirstOrDefault(p => p.Id == "default");
        if (existing is null) store.Profiles.Insert(0, standard);
        else
        {
            existing.Name = standard.Name;
            existing.Settings = standard.Settings;
        }

        if (store.Profiles.All(p => p.Id != store.Active)) store.Active = "default";
        return store;
    }

    public static void Save(ProfileStore store)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FileFor(store.Game), JsonSerializer.Serialize(store, Options));
    }

    /// <summary>A name that does not collide with an existing profile.</summary>
    public static string NewName(ProfileStore store, string wanted)
    {
        var name = string.IsNullOrWhiteSpace(wanted) ? "My config" : wanted.Trim();
        if (store.Profiles.All(p => !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return name;

        for (var i = 2; i < 100; i++)
        {
            var candidate = name + " " + i;
            if (store.Profiles.All(p => !string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
        }

        return name + " " + DateTime.Now.ToString("HHmm");
    }

    public static string NewId() => "p" + DateTime.Now.ToString("yyyyMMddHHmmss");
}
