using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlionHud.Host;

/// <summary>
/// A backup of an OptiScaler that was already in the game before ILION touched it: the loader it
/// uses, its config (wherever it keeps it), and the folder beside it that holds plugins, custom
/// upscalers and streamline files.
///
/// Why it exists: the engine already backs up every file it replaces, but that backup is tied to
/// an install operation and lives inside ILION's own history. This one is independent of ILION,
/// is taken before anything changes, and can be put back even if ILION's history is gone.
///
/// Every file is recorded with its SHA-256, and a restore checks the backup's own bytes against
/// the manifest before writing anything back.
/// </summary>
public static class OldOptiScalerBackup
{
    /// <summary>The names an OptiScaler install can use as its loader, same list the detector reads.</summary>
    public static readonly string[] LoaderNames =
    {
        "dxgi.dll", "winmm.dll", "d3d12.dll", "dbghelp.dll", "version.dll",
        "wininet.dll", "winhttp.dll", "nvngx.dll", "OptiScaler.asi", "OptiScaler.dll",
    };

    private static readonly string[] ConfigPaths =
    {
        "OptiScaler.ini",
        @"OptiScaler\OptiScaler.ini",
        @"ILION\OptiScaler.ini",
    };

    /// <summary>Nothing above this gets copied; a modded game with a huge OptiScaler folder is refused rather than half-saved.</summary>
    private const long MaxBytes = 512L * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public sealed class FileEntry
    {
        [JsonPropertyName("path")] public string Path { get; set; } = "";
        [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
        [JsonPropertyName("size")] public long Size { get; set; }
    }

    public sealed class Manifest
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("game")] public string Game { get; set; } = "";
        [JsonPropertyName("root")] public string Root { get; set; } = "";
        [JsonPropertyName("when")] public string When { get; set; } = "";
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("files")] public List<FileEntry> Files { get; set; } = new();
    }

    public static string Root => Path.Combine(AppPaths.Root, "backups", "optiscaler");

    /// <summary>Copies the loader, the config files and the OptiScaler folder. Returns null when there is nothing to save.</summary>
    public static Manifest? Create(string exeDir, string gameName, string? detectedBinary, string? version, string? root = null)
    {
        var backupRoot = root ?? Root;
        var files = new List<(string Relative, string Full)>();

        foreach (var name in LoaderNames)
        {
            var path = Path.Combine(exeDir, name);
            if (File.Exists(path)) files.Add((name, path));
        }

        foreach (var relative in ConfigPaths)
        {
            var path = Path.Combine(exeDir, relative);
            if (File.Exists(path)) files.Add((relative, path));
        }

        var folder = Path.Combine(exeDir, "OptiScaler");
        if (Directory.Exists(folder))
        {
            foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                files.Add((Path.GetRelativePath(exeDir, path), path));
        }

        if (files.Count == 0) return null;

        var total = files.Sum(f => new FileInfo(f.Full).Length);
        if (total > MaxBytes)
            throw new IOException($"That OptiScaler folder is {total / 1024 / 1024} MB, larger than the {MaxBytes / 1024 / 1024} MB limit for a backup.");

        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Safe(gameName);
        var target = Path.Combine(backupRoot, id);
        Directory.CreateDirectory(target);

        var manifest = new Manifest
        {
            Id = id,
            Game = gameName,
            Root = exeDir,
            When = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Version = version,
        };

        foreach (var (relative, full) in files)
        {
            var destination = Path.Combine(target, "files", relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(full, destination, true);

            manifest.Files.Add(new FileEntry
            {
                Path = relative,
                Sha256 = Hash(full),
                Size = new FileInfo(full).Length,
            });
        }

        File.WriteAllText(Path.Combine(target, "manifest.json"), JsonSerializer.Serialize(manifest, Options));
        Log.Info($"Backed up the OptiScaler in {gameName}: {manifest.Files.Count} file(s) in {id}");
        return manifest;
    }

    public static List<Manifest> List(string gameName, string? root = null)
    {
        var backupRoot = root ?? Root;
        var result = new List<Manifest>();
        if (!Directory.Exists(backupRoot)) return result;

        foreach (var folder in Directory.EnumerateDirectories(backupRoot).OrderDescending())
        {
            try
            {
                var file = Path.Combine(folder, "manifest.json");
                if (!File.Exists(file)) continue;
                var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(file), Options);
                if (manifest is null) continue;
                if (!manifest.Game.Equals(gameName, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(manifest);
            }
            catch (Exception ex)
            {
                Log.Warn("A backup could not be read: " + ex.Message);
            }
        }

        return result;
    }

    /// <summary>Puts the backed-up files back, checking each backup file against the manifest first.</summary>
    public static List<string> Restore(string exeDir, string id, string? root = null)
    {
        var backupRoot = root ?? Root;
        var folder = Path.Combine(backupRoot, id);
        var manifestFile = Path.Combine(folder, "manifest.json");
        if (!File.Exists(manifestFile)) throw new IOException("That backup is not there any more.");

        var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(manifestFile), Options)
                       ?? throw new IOException("That backup cannot be read.");

        var restored = new List<string>();
        foreach (var entry in manifest.Files)
        {
            var source = Path.Combine(folder, "files", entry.Path);
            if (!File.Exists(source)) throw new IOException("The backup is missing " + entry.Path + ", so nothing was restored.");
            if (!Hash(source).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The backup of " + entry.Path + " does not match its recorded hash, so nothing was restored.");

            var destination = Path.Combine(exeDir, entry.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, true);
            restored.Add(entry.Path);
        }

        Log.Info($"Restored the OptiScaler backup {id}: {restored.Count} file(s)");
        return restored;
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string Safe(string name)
    {
        var cleaned = new string(name.Where(c => char.IsLetterOrDigit(c)).ToArray());
        return cleaned.Length > 24 ? cleaned.Substring(0, 24) : cleaned;
    }
}
