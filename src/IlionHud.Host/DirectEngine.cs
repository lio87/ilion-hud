using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharpCompress.Archives;

namespace IlionHud.Host;

/// <summary>
/// OptiScaler installed by the widget itself, with no ILION in between.
///
/// Every pin below was taken from the author's own release and checked against it before it was
/// written down: the package hash is the one GitHub publishes for the asset, and each file hash is
/// of the file as it comes out of that package. Nothing here is downloaded and trusted; a mismatch
/// stops the install before anything is written into the game.
///
/// The layout is the author's own: OptiScaler.dll renamed to a proxy name beside the game exe, and
/// an OptiScaler folder holding the libraries it loads. cyboman's FSR 4 build replaces
/// OptiScaler\amd_fidelityfx_upscaler_dx12.dll, which is where OptiScaler looks for it by default
/// (OptiDllPath=auto means .\OptiScaler). MFG Unlocker goes in as an ASI plugin.
/// </summary>
public static class DirectEngine
{
    // ---------------------------------------------------------------- pins

    /// <summary>The OptiScaler build this installer places. Newest nightly at the time of pinning.</summary>
    public const string OptiVersion = "nightly-20261231";

    public const string OptiPackage = "OptiScaler_v10.0.1-pre1_20261231_248994c9.7z";
    public const long OptiPackageSize = 73_086_023;
    public const string OptiPackageSha = "b242b9df1a7311bacdc3f0bac102183c1e515133ce45fb84ef038be9a38427c0";
    public const string OptiUrl =
        "https://github.com/optiscaler/OptiScaler-nightly/releases/download/nightly-20261231/" + OptiPackage;

    /// <summary>MFG Unlocker, the author's newest. MIT, with Intel's XeSS terms in its NOTICE.</summary>
    public const string MfgVersion = "1.8.2";
    public const string MfgZip = "MFGUnlocker-v1.8.2.zip";
    public const long MfgZipSize = 7_198_261;
    public const string MfgZipSha = "b8cd74e4aed75478e0a93e81e66c26fcb3e4ee22ea4533e3d95df4b2f16c1a35";
    public const string MfgDllSha = "b61d7f8441a369b2b2c795b73ed4a17d2ca379ed26ab48f45bd31c50a442089a";
    public const string MfgUrl = "https://github.com/dashdogy/MFG-Unlocker/releases/download/v1.8.2/" + MfgZip;

    /// <summary>cyboman's FSR 4 Lite lossy build for RDNA 3 / 3.5 graphics built into the processor.</summary>
    public const string LossyVariant = "4.1.2l-lossy";
    public const string LossyZipUrl =
        "https://github.com/zgauthier2000/fsr4-shader-performance-overrides/releases/download/dll-2026-11-22/fsr4.1.2-igpu-cyboman-rdna3-2026-11-22.zip";
    public const string LossyZipSha = "d56a5c473b33ad7197beb52a09ee6a664abe6d84c29044068564c27962912e7d";
    public const string LossyDllSha = "29785bbb18e2f32a5574138b635ff7ace8dd3c4d1eebe469036d9e6e3343b8db";

    /// <summary>What the package holds, what we place, and where. Sizes are the extracted sizes.</summary>
    public sealed record Placed(string From, string To, long Size, string Sha, bool VulkanOnly = false);

    public static readonly Placed[] Files =
    {
        new("OptiScaler.dll", "OptiScaler.dll", 30_419_456, "6a8557068db813dd0276ff70be64a27c453c860eff1408df01112cc81bb55978"),
        new("OptiScaler.ini", "OptiScaler.ini", 69_523, "b7becfdd3354a05b80ec43353d58acc732a71ff8ef7f47800eb7f1c3c97880e8"),
        new("OptiScaler/amd_fidelityfx_upscaler_dx12.dll", "OptiScaler/amd_fidelityfx_upscaler_dx12.dll", 57_664_272,
            "aad4fccccb29084a655f9a4f9f613bd22c8c03fb4a0f8840148cc6543b4ccace"),
        new("OptiScaler/amd_fidelityfx_framegeneration_dx12.dll", "OptiScaler/amd_fidelityfx_framegeneration_dx12.dll",
            29_679_376, "e6843252f58b0341a0d80f6a20bc0d840643ee95bc48c22cac08745344577bb6"),
        new("OptiScaler/amd_fidelityfx_loader_dx12.dll", "OptiScaler/amd_fidelityfx_loader_dx12.dll", 39_184,
            "e2191d3c0828be45eb8affd4e3ec0378f2293adc345b772a7170edcf3b021ecb"),
        new("OptiScaler/libxess.dll", "OptiScaler/libxess.dll", 77_795_704, "251659dd84a3e84de67c886a4186e01f3eca49b00641906fe38bb6b807e5d5b7"),
        new("OptiScaler/libxess_dx11.dll", "OptiScaler/libxess_dx11.dll", 156_016, "c7cfe86f0c9d94e4fb3696d3cd5035e2bbb6a8b1b0572f8b7395a4cdfd0c625e"),
        new("OptiScaler/libxess_fg.dll", "OptiScaler/libxess_fg.dll", 22_957_432, "ec5e0c65e075570c6ede72618bb666d0be0c2e10b2ea9762c0fe8cb8e375ab27"),
        new("OptiScaler/libxell.dll", "OptiScaler/libxell.dll", 415_368, "d2030dcd694fda8f2ec7e044b13e6db8f0b56d4ba9113a5efad334e3f3ded8c7"),
        new("OptiScaler/dlssg_to_fsr3_amd_is_better.dll", "OptiScaler/dlssg_to_fsr3_amd_is_better.dll", 3_041_792,
            "14e83096f4e7648b89a724208c6219508b44563ce8c44967c60a5fa46a9221e2"),
        new("OptiScaler/D3D12_OptiScaler/D3D12Core.dll", "OptiScaler/D3D12_OptiScaler/D3D12Core.dll", 3_351_064,
            "07d286c306f8117321422affd9e6388c12d0fb4be1c7fc689d9e899324feeb24"),
        new("Licenses/DirectX_LICENSE.txt", "OptiScaler/Licenses/DirectX_LICENSE.txt", 13_147,
            "5239850894610071566f7ecee0b751fde43c862032d92b99d7d0f596b3433ebd"),
        new("Licenses/FidelityFX_v1_LICENSE.md", "OptiScaler/Licenses/FidelityFX_v1_LICENSE.md", 1_142,
            "a335c2bb2bd28184b9a30b6e35b0c7e4aa7826abd1c388fc2aa02405e9d04f03"),
        new("Licenses/FidelityFX_v2_LICENSE.md", "OptiScaler/Licenses/FidelityFX_v2_LICENSE.md", 66_649,
            "faeb8ef30681785235183e6393c920ad070955c2d2cae6c4b3a91b6a712767b7"),
        new("Licenses/XeSS_LICENSE.txt", "OptiScaler/Licenses/XeSS_LICENSE.txt", 4_194,
            "784be42c39a4a4d03cf85d88e15e59d75828fca773ce45b8dbfffbd7eaf208df"),

        // Vulkan only, and skipped unless the game is a Vulkan game: 73 MB of libraries a DirectX
        // game never opens, on a handheld where every game keeps its own copy.
        new("OptiScaler/amd_fidelityfx_upscaler_vk.dll", "OptiScaler/amd_fidelityfx_upscaler_vk.dll", 36_135_696,
            "4a7e895af6e0b615d40a84d59eb8c2b1054ad91cdd0c739567940270d51bdab7", true),
        new("OptiScaler/amd_fidelityfx_framegeneration_vk.dll", "OptiScaler/amd_fidelityfx_framegeneration_vk.dll",
            36_806_928, "d002dabff8c5e71eaa715fc99438cd4dc81230262a7897b16bc402efec3498b4", true),
        new("OptiScaler/amd_fidelityfx_loader_vk.dll", "OptiScaler/amd_fidelityfx_loader_vk.dll", 39_184,
            "38a56a01fb3565c0757d9f5c1e4e69de4b65e5f2e5769b323b200dc1f142bab9", true),
    };

    /// <summary>Proxy names OptiScaler can be renamed to, in the order the author's guide prefers.</summary>
    public static readonly string[] ProxyNames = { "dxgi.dll", "winmm.dll", "d3d12.dll", "version.dll", "winhttp.dll" };

    private static string CacheFolder => Path.Combine(AppPaths.Root, "engine", "cache");
    private static string JournalFolder => Path.Combine(AppPaths.Root, "engine", "games");

    // ---------------------------------------------------------------- status

    /// <summary>What is in this game right now, from files only. Nothing here is assumed.</summary>
    public static JsonObject Status(string exeDir)
    {
        var proxy = ProxyNames.FirstOrDefault(p => File.Exists(Path.Combine(exeDir, p)));
        var optiDll = proxy is null ? null : Path.Combine(exeDir, proxy);
        var fsr = Path.Combine(exeDir, "OptiScaler", "amd_fidelityfx_upscaler_dx12.dll");
        var plugin = Path.Combine(exeDir, "OptiScaler", "plugins", "MFGUnlocker.asi");
        var ini = Path.Combine(exeDir, "OptiScaler.ini");

        var fsrSha = HashOf(fsr);
        var result = new JsonObject
        {
            ["engine"] = "optiscaler",
            ["pinned"] = new JsonObject
            {
                ["optiscaler"] = OptiVersion,
                ["mfgUnlocker"] = MfgVersion,
                ["fsr4"] = LossyVariant,
            },
            ["installed"] = proxy is not null,
            ["proxy"] = proxy,
            ["optiscalerVersion"] = optiDll is null ? null : System.Diagnostics.FileVersionInfo.GetVersionInfo(optiDll).FileVersion,
            ["ini"] = File.Exists(ini),
            ["frameGenPlugin"] = File.Exists(plugin),
            ["fsr4"] = fsrSha is null
                ? "missing"
                : fsrSha.Equals(LossyDllSha, StringComparison.OrdinalIgnoreCase) ? LossyVariant : "optiscaler's own",
            ["fsr4Sha256"] = fsrSha,
        };

        var journal = ReadJournal(exeDir);
        if (journal is not null) result["journal"] = journal;

        result["log"] = LogSummary(exeDir);

        return result;
    }

    // ---------------------------------------------------------------- what the log says

    /// <summary>
    /// The lines of OptiScaler.log that answer the three questions a first run leaves open: did the
    /// FSR 4 runtime load, which model did it pick on this chip, and did the frame generation plugin
    /// load. Read from the file OptiScaler writes itself; nothing here is inferred from a version.
    /// </summary>
    public static JsonObject LogSummary(string exeDir)
    {
        var path = Path.Combine(exeDir, "OptiScaler.log");
        if (!File.Exists(path)) return new JsonObject { ["present"] = false };

        string[] lines;
        try
        {
            // The tail is what matters: a long session writes a lot, and the first run's lines are
            // at the start of it, so the whole file up to a sane ceiling is read.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var take = (int)Math.Min(stream.Length, 1_048_576);
            var buffer = new byte[take];
            stream.ReadExactly(buffer, 0, take);
            lines = System.Text.Encoding.UTF8.GetString(buffer).Split('\n');
        }
        catch (Exception ex)
        {
            Log.Warn("Could not read OptiScaler.log: " + ex.Message);
            return new JsonObject { ["present"] = true, ["error"] = ex.Message };
        }

        string? First(string needle)
        {
            foreach (var line in lines)
                if (line.Contains(needle, StringComparison.OrdinalIgnoreCase))
                    return Clip(line);
            return null;
        }

        var errors = lines.Count(l => l.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                                      l.Contains("fail", StringComparison.OrdinalIgnoreCase));

        return new JsonObject
        {
            ["present"] = true,
            ["lines"] = lines.Length,
            ["fsrRuntime"] = First("FSR runtime loaded"),
            ["fsrContext"] = First("FSR context created"),
            ["upscalerSupport"] = First("Upscaler support"),
            ["upscalerDll"] = First("amd_fidelityfx_upscaler_dx12.dll"),
            ["driverComponent"] = First("amdxcffx64"),
            ["plugin"] = First("MFGUnlocker") ?? First("plugin"),
            ["frameGen"] = First("FGOutput") ?? First("FrameGen"),
            ["errors"] = errors,
        };
    }

    private static string Clip(string line)
    {
        var text = line.Trim();
        // OptiScaler stamps every line with a time and level; keep the message readable in a row.
        var cut = text.IndexOf("] ", StringComparison.Ordinal);
        if (cut > 0 && cut < 40) text = text.Substring(cut + 2);
        return text.Length <= 160 ? text : text[..160];
    }

    // ---------------------------------------------------------------- install

    /// <summary>
    /// Downloads, verifies and places the whole stack. Anything already in the game is backed up
    /// first, and a failed verify leaves the game untouched: the files are checked in a staging
    /// folder and only then copied in.
    /// </summary>
    public static JsonObject Install(string exeDir, string gameName, string proxy, bool lossy, bool vulkan,
        Action<string>? progress = null)
    {
        if (!ProxyNames.Contains(proxy, StringComparer.OrdinalIgnoreCase))
            return Fail($"'{proxy}' is not one of the names OptiScaler can take. Use dxgi.dll or winmm.dll.");

        Directory.CreateDirectory(CacheFolder);
        Directory.CreateDirectory(JournalFolder);

        var staging = Path.Combine(Path.GetTempPath(), "xax-opti-" + Guid.NewGuid().ToString("n")[..8]);
        try
        {
            // 1. The package, by hash, before anything is unpacked.
            progress?.Invoke("Downloading OptiScaler " + OptiVersion + " (73 MB).");
            var package = Fetch(OptiUrl, OptiPackage, OptiPackageSize, OptiPackageSha, progress);
            if (package.Error is { } packageError) return Fail(packageError);
            var packagePath = package.LocalPath!;

            // 2. Unpack and check every file we place against the hash taken from that package.
            progress?.Invoke("Checking the package's files.");
            var wanted = Files.Where(f => vulkan || !f.VulkanOnly).ToArray();
            var missing = ExtractVerified(packagePath, staging, wanted);
            if (missing is { } bad) return Fail(bad);

            // 3. The two mods, each by its own hash.
            progress?.Invoke("Downloading MFG Unlocker " + MfgVersion + ".");
            var mfg = Fetch(MfgUrl, MfgZip, MfgZipSize, MfgZipSha, progress);
            if (mfg.Error is { } mfgError) return Fail(mfgError);
            var mfgDll = Path.Combine(staging, "MFGUnlocker.dll");
            if (!ExtractOne(mfg.LocalPath!, "MFGUnlocker.dll", mfgDll)) return Fail("MFG Unlocker's zip did not contain MFGUnlocker.dll.");
            if (HashOf(mfgDll) is not { } mfgSha || !mfgSha.Equals(MfgDllSha, StringComparison.OrdinalIgnoreCase))
                return Fail("MFG Unlocker's DLL does not match the author's SHA-256, so nothing was written.");

            string? lossyDll = null;
            if (lossy)
            {
                progress?.Invoke("Downloading cyboman's FSR 4 Lite lossy build.");
                var zip = Fetch(LossyZipUrl, "fsr4-cyboman.zip", 0, LossyZipSha, progress);
                if (zip.Error is { } zipError) return Fail(zipError);
                lossyDll = Path.Combine(staging, "cyboman-lossy.dll");
                if (!ExtractOne(zip.LocalPath!, "4.1.2l-lossy/amd_fidelityfx_upscaler_dx12.dll", lossyDll))
                    return Fail("The archive did not contain 4.1.2l-lossy/amd_fidelityfx_upscaler_dx12.dll.");
                if (HashOf(lossyDll) is not { } lossySha || !lossySha.Equals(LossyDllSha, StringComparison.OrdinalIgnoreCase))
                    return Fail("cyboman's FSR dll does not match the author's SHA-256, so nothing was written.");
            }

            // 4. Back up what is here, before a single file is replaced.
            var journal = new JsonObject
            {
                ["engine"] = "optiscaler",
                ["version"] = OptiVersion,
                ["game"] = gameName,
                ["root"] = exeDir,
                ["proxy"] = proxy,
                ["when"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["written"] = new JsonArray(),
                ["replaced"] = new JsonArray(),
            };

            var existing = ProxyNames.FirstOrDefault(p => File.Exists(Path.Combine(exeDir, p)));
            if (existing is not null)
            {
                var backup = OldOptiScalerBackup.Create(exeDir, gameName, Path.Combine(exeDir, existing), null);
                if (backup is null)
                    return Fail("OptiScaler is already in this game and could not be backed up, so nothing was changed.");
                journal["backup"] = backup.Id;
            }

            // 5. Place. OptiScaler.dll takes the proxy name; everything else keeps its own path.
            progress?.Invoke("Installing into " + exeDir + ".");
            foreach (var file in wanted)
            {
                var from = Path.Combine(staging, file.From.Replace('/', Path.DirectorySeparatorChar));
                var to = file.To.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase)
                    ? Path.Combine(exeDir, proxy)
                    : Path.Combine(exeDir, file.To.Replace('/', Path.DirectorySeparatorChar));

                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (File.Exists(to))
                {
                    var previous = to + ".xax-backup";
                    if (!File.Exists(previous)) File.Copy(to, previous);
                    (journal["replaced"] as JsonArray)!.Add(to);
                }
                else
                {
                    (journal["written"] as JsonArray)!.Add(to);
                }

                File.Copy(from, to, true);
            }

            // 6. cyboman's build replaces OptiScaler's own upscaler library, kept beside it so the
            //    exact build is one copy away.
            if (lossyDll is not null)
            {
                var target = Path.Combine(exeDir, "OptiScaler", "amd_fidelityfx_upscaler_dx12.dll");
                var original = target + ".optiscaler";
                if (!File.Exists(original)) File.Copy(target, original);
                File.Copy(lossyDll, target, true);
                (journal["replaced"] as JsonArray)!.Add(target);
                journal["fsr4"] = LossyVariant;
            }
            else
            {
                journal["fsr4"] = "optiscaler's own";
            }

            // 7. MFG Unlocker as an ASI plugin, in the folder OptiScaler scans by default.
            var plugins = Path.Combine(exeDir, "OptiScaler", "plugins");
            Directory.CreateDirectory(plugins);
            var pluginPath = Path.Combine(plugins, "MFGUnlocker.asi");
            File.Copy(mfgDll, pluginPath, true);
            (journal["written"] as JsonArray)!.Add(pluginPath);
            journal["frameGenPlugin"] = MfgVersion;

            WriteJournal(exeDir, journal);

            Log.Info($"OptiScaler {OptiVersion} installed to {exeDir} as {proxy}" + (lossy ? " with " + LossyVariant : ""));
            return Ok(new JsonObject
            {
                ["path"] = exeDir,
                ["proxy"] = proxy,
                ["optiscaler"] = OptiVersion,
                ["mfgUnlocker"] = MfgVersion,
                ["fsr4"] = lossy ? LossyVariant : "optiscaler's own",
                ["files"] = wanted.Length,
                ["journal"] = journal,
                ["message"] = $"OptiScaler {OptiVersion} installed as {proxy}, MFG Unlocker {MfgVersion} as a plugin" +
                              (lossy ? $", FSR 4 {LossyVariant}." : "."),
            });
        }
        catch (Exception ex)
        {
            Log.Error("OptiScaler install failed", ex);
            return Fail("Could not install it: " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
        }
    }

    /// <summary>Takes back out exactly what this installer put in, and restores what it replaced.</summary>
    public static JsonObject Uninstall(string exeDir, string gameName)
    {
        var journal = ReadJournal(exeDir);
        if (journal is null) return Fail("The widget did not install OptiScaler in this game, so it has nothing to remove.");

        var removed = 0;
        if (journal["written"] is JsonArray written)
            foreach (var node in written)
            {
                var path = node?.GetValue<string>();
                if (path is null || !File.Exists(path)) continue;
                try { File.Delete(path); removed++; }
                catch (Exception ex) { Log.Warn("Could not remove " + path + ": " + ex.Message); }
            }

        if (journal["replaced"] is JsonArray replaced)
            foreach (var node in replaced)
            {
                var path = node?.GetValue<string>();
                if (path is null) continue;
                var backup = path + ".xax-backup";
                if (!File.Exists(backup)) continue;
                try { File.Copy(backup, path, true); File.Delete(backup); }
                catch (Exception ex) { Log.Warn("Could not restore " + path + ": " + ex.Message); }
            }

        var fsr = Path.Combine(exeDir, "OptiScaler", "amd_fidelityfx_upscaler_dx12.dll");
        if (File.Exists(fsr + ".optiscaler"))
        {
            try { File.Copy(fsr + ".optiscaler", fsr, true); File.Delete(fsr + ".optiscaler"); }
            catch (Exception ex) { Log.Warn("Could not restore OptiScaler's own FSR dll: " + ex.Message); }
        }

        try { File.Delete(JournalPath(exeDir)); } catch { }

        Log.Info($"OptiScaler removed from {exeDir}: {removed} files.");
        return Ok(new JsonObject
        {
            ["removed"] = removed,
            ["message"] = removed == 0 ? "Nothing of the widget's install was left to remove." : $"Removed {removed} files.",
        });
    }

    // ---------------------------------------------------------------- download and verify

    private sealed record Fetched(string? LocalPath, string? Error);

    /// <summary>
    /// One download, cached by hash. A file already in the cache that matches is not fetched again:
    /// the package is 73 MB and this runs on a handheld.
    /// </summary>
    private static Fetched Fetch(string url, string name, long size, string sha, Action<string>? progress)
    {
        Directory.CreateDirectory(CacheFolder);
        var cached = Path.Combine(CacheFolder, sha[..16] + "-" + name);
        if (File.Exists(cached) && HashOf(cached) is { } cachedSha && cachedSha.Equals(sha, StringComparison.OrdinalIgnoreCase))
        {
            progress?.Invoke(name + " is already downloaded and matches its hash.");
            return new Fetched(cached, null);
        }

        var temp = cached + ".part";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using var response = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
                return new Fetched(null, $"The author's release answered {(int)response.StatusCode} for {name}. Nothing was written.");

            using (var file = File.Create(temp))
                response.Content.CopyToAsync(file).GetAwaiter().GetResult();

            var actual = HashOf(temp) ?? "";
            if (!actual.Equals(sha, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temp);
                return new Fetched(null, $"{name} does not match its pinned SHA-256, so nothing was written.");
            }
            if (size > 0 && new FileInfo(temp).Length != size)
            {
                File.Delete(temp);
                return new Fetched(null, $"{name} is not the size the author published, so nothing was written.");
            }

            File.Move(temp, cached, true);
            return new Fetched(cached, null);
        }
        catch (Exception ex)
        {
            Log.Error("Download failed: " + url, ex);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return new Fetched(null, "Could not download " + name + ": " + ex.Message);
        }
    }

    /// <summary>Unpacks the wanted files and checks each against its pinned hash. Returns an error, or null.</summary>
    private static string? ExtractVerified(string package, string staging, Placed[] wanted)
    {
        try
        {
            using var archive = ArchiveFactory.OpenArchive(package);
            foreach (var file in wanted)
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    !e.IsDirectory && string.Equals(e.Key?.Replace('\\', '/'), file.From, StringComparison.OrdinalIgnoreCase));
                if (entry is null) return $"The package does not contain {file.From}.";

                var to = Path.Combine(staging, file.From.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using (var input = entry.OpenEntryStream())
                using (var output = File.Create(to))
                    input.CopyTo(output);

                var sha = HashOf(to) ?? "";
                if (!sha.Equals(file.Sha, StringComparison.OrdinalIgnoreCase))
                    return $"{file.From} does not match the hash taken from this package, so nothing was written.";
                if (new FileInfo(to).Length != file.Size)
                    return $"{file.From} is not the size it should be, so nothing was written.";
            }
            return null;
        }
        catch (Exception ex)
        {
            Log.Error("Could not read the OptiScaler package", ex);
            return "Could not read the package: " + ex.Message;
        }
    }

    /// <summary>Pulls one file out of a zip, whatever folder it sits in.</summary>
    private static bool ExtractOne(string zip, string entryName, string destination)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zip);
            var entry = archive.Entries.FirstOrDefault(e =>
                string.Equals(e.FullName.Replace('\\', '/'), entryName, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, true);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Could not read " + zip, ex);
            return false;
        }
    }

    // ---------------------------------------------------------------- journal

    private static string JournalPath(string exeDir)
    {
        var name = exeDir.TrimEnd(Path.DirectorySeparatorChar).Replace(':', '_').Replace('\\', '_').Replace('/', '_');
        return Path.Combine(JournalFolder, name + ".json");
    }

    private static JsonObject? ReadJournal(string exeDir)
    {
        try
        {
            var path = JournalPath(exeDir);
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        catch (Exception ex)
        {
            Log.Warn("Could not read the install journal: " + ex.Message);
            return null;
        }
    }

    private static void WriteJournal(string exeDir, JsonObject journal)
    {
        Directory.CreateDirectory(JournalFolder);
        File.WriteAllText(JournalPath(exeDir), journal.ToJsonString());
    }

    // ---------------------------------------------------------------- small helpers

    private static string? HashOf(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    private static JsonObject Ok(JsonObject payload) => new() { ["ok"] = true, ["json"] = payload.ToJsonString() };

    private static JsonObject Fail(string message) => new() { ["ok"] = false, ["error"] = message };
}
