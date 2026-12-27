using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlionHud.Host;

/// <summary>One control the HUD can offer, loaded from settings.schema.json.</summary>
public sealed class SettingRow
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("sub")] public string Sub { get; set; } = "";
    [JsonPropertyName("section")] public string Section { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "choice";

    /// <summary>Empty for rows that apply to every game; otherwise the API the row belongs to.</summary>
    [JsonPropertyName("api")] public string Api { get; set; } = "";
    [JsonPropertyName("options")] public string[] Options { get; set; } = Array.Empty<string>();
    [JsonPropertyName("step")] public double Step { get; set; } = 1;
    [JsonPropertyName("min")] public double Min { get; set; } = 0;
    [JsonPropertyName("max")] public double Max { get; set; } = 100;
}

public sealed class SettingsSchema
{
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("rows")] public List<SettingRow> Rows { get; set; } = new();

    public static SettingsSchema Load(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SettingsSchema>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
               ?? throw new InvalidOperationException("settings.schema.json is empty");
    }
}
