using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;
using Windows.Management.Deployment;

namespace IlionHud.Setup;

/// <summary>
/// The whole install in one file: trust the certificate, add the framework packages the app needs,
/// then add the app itself. Runs elevated because the manifest asks for it, so Windows shows one
/// permission prompt and there is no script for a policy to block.
///
/// Every failure ends with a sentence a person can act on, and the window waits for them to read it.
/// --quiet does the same work with no windows and an exit code, which is how CI tests it.
/// </summary>
internal static class Program
{
    private const string AppName = "Xbox Ally X";

    [STAThread]
    private static int Main(string[] args)
    {
        var quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase));

        try
        {
            var result = Install(quiet).GetAwaiter().GetResult();
            if (!quiet)
            {
                if (result.Code == 0)
                    Show("Xbox Ally X is installed.\n\nOpen Xbox Game Bar, open the widgets list, and pick \"Xbox Ally X\".\n\nTo remove it later: Settings > Apps > Installed apps > Xbox Ally X > Uninstall.", "Installed", MessageBoxIcon.Information);
                else
                    Show(result.Message + "\n\nNothing was left half-installed; run this setup again once the problem above is fixed.", "Install failed", MessageBoxIcon.Warning);
            }
            return result.Code;
        }
        catch (Exception ex)
        {
            if (!quiet) Show("The install stopped: " + ex.Message, "Install failed", MessageBoxIcon.Error);
            return 1;
        }
    }

    private sealed record Outcome(int Code, string Message);

    private static async Task<Outcome> Install(bool quiet)
    {
        var payload = Path.Combine(AppContext.BaseDirectory, "payload");
        if (!Directory.Exists(payload)) payload = AppContext.BaseDirectory;

        var msix = Newest(payload, "*.msix");
        var cer = Newest(payload, "*.cer");
        var appx = Directory.GetFiles(payload, "*.appx")
            .Where(f => !Path.GetFileName(f).Contains("arm", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (msix is null) return new Outcome(1, "The package is missing from this file, so it cannot install. Download the setup file again.");
        if (cer is null) return new Outcome(1, "The certificate is missing from this file, so Windows would refuse the package. Download the setup file again.");

        Step(quiet, "Trusting the certificate...");
        Trust(cer);

        Step(quiet, "Adding the Windows pieces the app needs...");
        var installed = new List<Uri>();
        foreach (var file in appx)
        {
            var outcome = await Add(new Uri(file), null, quiet);
            if (outcome is null) installed.Add(new Uri(file));
            else if (!quiet) Step(false, "  skipped " + Path.GetFileName(file) + ": " + outcome);
        }

        Step(quiet, "Installing Xbox Ally X...");
        var failure = await Add(new Uri(msix), installed.Count > 0 ? installed : null, quiet);

        // A missing dependency reports as a dependency error; try once more with every framework
        // file, in case one was skipped above because another app was holding it.
        if (failure is not null && appx.Length > 0)
            failure = await Add(new Uri(msix), appx.Select(f => new Uri(f)).ToList(), quiet);

        if (failure is not null) return new Outcome(1, failure);

        var version = InstalledVersion();
        return new Outcome(0, version is null
            ? "Installed."
            : "Installed Xbox Ally X " + version + ".");
    }

    /// <summary>Puts the certificate in the machine's Trusted People store, which is what sideloading needs.</summary>
    private static void Trust(string cerPath)
    {
        var certificate = new X509Certificate2(cerPath);
        using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        var already = store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false);
        if (already.Count == 0) store.Add(certificate);
    }

    /// <summary>Adds one package. Returns null on success, or a sentence explaining the failure.</summary>
    private static async Task<string?> Add(Uri package, List<Uri>? dependencies, bool quiet)
    {
        try
        {
            var manager = new PackageManager();
            var operation = manager.AddPackageAsync(package, dependencies, DeploymentOptions.ForceApplicationShutdown);
            await operation;
            return null;
        }
        catch (Exception ex)
        {
            var code = (uint)ex.HResult;
            Step(quiet, "  " + Path.GetFileName(package.LocalPath) + " failed: 0x" + code.ToString("X8") + " " + ex.Message);
            return Explain(code, ex);
        }
    }

    private static string Explain(uint code, Exception ex) => code switch
    {
        0x80073D02 => "Another app is using one of the files, usually Armoury Crate or Command Center. Close them and run this setup again.",
        0x80073D06 or 0x80073CFB => "A newer version of Xbox Ally X is already installed, so there is nothing to do.",
        0x800B0109 or 0x800B0100 => "Windows does not trust the certificate in this file yet. Run the setup again; if it keeps saying this, the file was changed after it was built.",
        0x80073CF3 => "A Windows piece this app needs could not be installed. Close Armoury Crate and Command Center, then run this setup again.",
        _ => "Windows refused the install (0x" + code.ToString("X8") + "): " + ex.Message,
    };

    private static string? InstalledVersion()
    {
        try
        {
            var manager = new PackageManager();
            var package = manager.FindPackages("IlionHud").FirstOrDefault();
            return package?.Id.Version.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? Newest(string folder, string pattern)
    {
        var files = Directory.GetFiles(folder, pattern);
        if (files.Length == 0) return null;
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        return files[^1];
    }

    private static void Step(bool quiet, string text)
    {
        if (!quiet) Console.WriteLine(text);
    }

    private static void Show(string text, string caption, MessageBoxIcon icon)
    {
        MessageBox.Show(text, caption, MessageBoxButtons.OK, icon);
    }
}
