using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IlionHud.Host;

/// <summary>
/// Updates without a USB drive: ask GitHub for the newest build of this public repository, download its
/// package and the framework packages it needs, and hand them to Windows to install.
///
/// It needs no account and no key: the repository is public. A key saved by an older build is
/// still used when it is there, so an install from those builds keeps working.
/// </summary>
public static class Updater
{
    private const string Repo = "lio87/ilion-hud";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public sealed record Release(string Tag, string Sha, string Notes, int Build, List<Asset> Assets);
    public sealed record Asset(string Name, long Size, string Url);

    public static string DownloadFolder => Path.Combine(AppPaths.Root, "update");

    /// <summary>The newest published build, or null when GitHub has none.</summary>
    public static Release? Latest(string? token, out string? error)
    {
        error = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases?per_page=10");
            if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("XboxAllyX", "1"));

            using var response = Http.Send(request);
            if (!response.IsSuccessStatusCode)
            {
                error = response.StatusCode switch
                {
                    System.Net.HttpStatusCode.Unauthorized => "GitHub refused the request. It needs no key: the repository is public.",
                    System.Net.HttpStatusCode.NotFound => "GitHub has no releases for this repository yet.",
                    _ => $"GitHub answered {(int)response.StatusCode}.",
                };
                return null;
            }

            using var stream = response.Content.ReadAsStream();
            using var document = JsonDocument.Parse(stream);

            Release? newest = null;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;

                var tag = item.GetProperty("tag_name").GetString() ?? "";
                var build = BuildNumber(tag);
                if (build <= 0) continue;
                if (newest is not null && build <= newest.Build) continue;

                var assets = new List<Asset>();
                if (item.TryGetProperty("assets", out var list))
                {
                    foreach (var asset in list.EnumerateArray())
                    {
                        assets.Add(new Asset(
                            asset.GetProperty("name").GetString() ?? "",
                            asset.TryGetProperty("size", out var size) ? size.GetInt64() : 0,
                            asset.GetProperty("url").GetString() ?? ""));
                    }
                }

                var notes = item.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
                newest = new Release(tag, notes.Length > 0 ? notes : "", notes, build, assets);
            }

            if (newest is null) error = "No published build found.";
            return newest;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Downloads the package and the x64 framework packages into the update folder.</summary>
    public static List<string> Download(Release release, string? token, out string? error)
    {
        error = null;
        var files = new List<string>();

        try
        {
            Directory.CreateDirectory(DownloadFolder);

            foreach (var asset in release.Assets)
            {
                var wanted = asset.Name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase) ||
                             (asset.Name.EndsWith(".appx", StringComparison.OrdinalIgnoreCase) && asset.Name.Contains("x64", StringComparison.OrdinalIgnoreCase)) ||
                             asset.Name.Equals("ilionhud.cer", StringComparison.OrdinalIgnoreCase) ||
                             asset.Name.Equals("install.ps1", StringComparison.OrdinalIgnoreCase) ||
                             asset.Name.Equals("install.cmd", StringComparison.OrdinalIgnoreCase) ||
                             asset.Name.Equals("XaxSetup.exe", StringComparison.OrdinalIgnoreCase);
                if (!wanted) continue;

                var target = Path.Combine(DownloadFolder, asset.Name);
                if (File.Exists(target) && new FileInfo(target).Length == asset.Size)
                {
                    files.Add(target);
                    continue;
                }

                using var request = new HttpRequestMessage(HttpMethod.Get, asset.Url);
                if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
                request.Headers.UserAgent.Add(new ProductInfoHeaderValue("XboxAllyX", "1"));

                using var response = Http.Send(request);
                if (!response.IsSuccessStatusCode)
                {
                    error = $"Could not download {asset.Name}: GitHub answered {(int)response.StatusCode}.";
                    return files;
                }

                using var file = File.Create(target);
                response.Content.ReadAsStream().CopyTo(file);
                files.Add(target);
            }

            return files;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return files;
        }
    }

    /// <summary>
    /// Hands the downloaded package to Windows. ForceApplicationShutdown is deliberate: the running
    /// widget is the package being replaced, so Windows closes it and installs the new one. The call
    /// is made on a background thread and the answer goes out first, because our own process is
    /// closed as part of it.
    /// </summary>
    public static void InstallInBackground(List<string> files, Action<string> report)
    {
        var msix = files.FirstOrDefault(f => f.EndsWith(".msix", StringComparison.OrdinalIgnoreCase));
        if (msix is null)
        {
            report("The download does not contain a package.");
            return;
        }

        // The release's one-file setup does the whole job: certificate, framework packages, in-use
        // files and the package itself. Prefer it when it is there, and let Windows ask for the one
        // permission prompt it needs.
        var setup = files.FirstOrDefault(f => Path.GetFileName(f).Equals("XaxSetup.exe", StringComparison.OrdinalIgnoreCase));
        if (setup is not null)
        {
            Task.Run(() =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                    });
                    report("Windows needs one permission tap: accept it and the update installs.");
                }
                catch (Exception ex)
                {
                    Log.Error("Setup file did not start", ex);
                    report("Windows refused the update: " + ex.Message);
                }
            });
            return;
        }

        var dependencies = files.Where(f => f.EndsWith(".appx", StringComparison.OrdinalIgnoreCase)).Select(f => new Uri(f)).ToList();

        Task.Run(async () =>
        {
            try
            {
                var manager = new Windows.Management.Deployment.PackageManager();
                var operation = manager.AddPackageAsync(new Uri(msix), dependencies,
                    Windows.Management.Deployment.DeploymentOptions.ForceApplicationShutdown);
                await operation;
                report("Update installed. Open Game Bar again.");
            }
            catch (Exception ex)
            {
                // The usual reason: this build was signed with a certificate Windows has not been
                // told to trust, because every CI run makes its own. The release ships the
                // certificate and install.ps1 next to the package, so one elevated run fixes it.
                Log.Error("Update install failed, trying the release's install script", ex);
                var script = Path.Combine(DownloadFolder, "install.ps1");
                var cer = files.FirstOrDefault(f => f.EndsWith(".cer", StringComparison.OrdinalIgnoreCase));
                if (File.Exists(script))
                {
                    try
                    {
                        var args = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -MsixPath \"" + msix + "\"";
                        if (cer is not null) args += " -CerPath \"" + cer + "\"";
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", args)
                        {
                            UseShellExecute = true,
                            Verb = "runas",
                            WorkingDirectory = DownloadFolder,
                        });
                        report("Windows needs one permission tap: accept it and the update installs. " + ex.Message);
                        return;
                    }
                    catch (Exception inner)
                    {
                        Log.Error("Elevated install did not start", inner);
                    }
                }
                report("Windows refused the update: " + ex.Message);
            }
        });
    }

    /// <summary>
    /// The build number inside a package version: 0.1.&lt;run&gt;.0. A build from before the version
    /// was stamped reports 0, and any published build is newer than that.
    /// </summary>
    public static int BuildOf(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return 0;
        var parts = version.Split('.');
        return parts.Length >= 3 && int.TryParse(parts[2], out var number) ? number : 0;
    }

    /// <summary>The installed package's version, from the running package.</summary>
    public static string InstalledVersion()
    {
        try
        {
            var package = Windows.ApplicationModel.Package.Current;
            return package.Id.Version.ToString();
        }
        catch
        {
            return "unknown";
        }
    }

    /// <summary>The build number this package was made in, stamped by CI. 0 when it is not stamped.</summary>
    public static int LocalBuild
    {
        get
        {
            try
            {
                var path = AppPaths.Bundled("build.txt");
                if (!File.Exists(path)) return 0;
                return int.TryParse(File.ReadAllText(path).Trim(), out var number) ? number : 0;
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>"build-31" to 31, anything else to 0.</summary>
    public static int BuildNumber(string tag)
    {
        var cut = tag.LastIndexOf('-');
        if (cut < 0) return 0;
        return int.TryParse(tag.Substring(cut + 1), out var number) ? number : 0;
    }
}
