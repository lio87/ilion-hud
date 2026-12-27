namespace IlionHud.Host;

/// <summary>Everything the host writes lives under %LOCALAPPDATA%\IlionHud.</summary>
public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IlionHud");

    /// <summary>SetupEngine's own data folder: staging, backups and the operation log.</summary>
    public static string EngineData => Path.Combine(Root, "ilion");

    public static string Logs => Path.Combine(Root, "logs");

    /// <summary>Last game the HUD was used with, so it still shows something before a game starts.</summary>
    public static string StateFile => Path.Combine(Root, "state.json");

    /// <summary>Files shipped next to the exe (manifests, schema).</summary>
    public static string Bundled(string name) =>
        Path.Combine(AppContext.BaseDirectory, "data", name);

    public static string SchemaFile => Path.Combine(AppContext.BaseDirectory, "settings.schema.json");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(EngineData);
        Directory.CreateDirectory(Logs);
    }
}
