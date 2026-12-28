namespace IlionHud.Host;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        AppPaths.EnsureCreated();

        // Proves the host binary runs from where it was installed, without needing a widget or a
        // game. CI runs this from the installed package; he can run it too and send the line.
        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("{\"ok\":true,\"host\":\"IlionHud.Host\",\"version\":\"" + Environment.Version +
                              "\",\"root\":\"" + AppPaths.Root.Replace("\\", "\\\\") +
                              "\",\"data\":\"" + Directory.Exists(Path.Combine(AppContext.BaseDirectory, "data")) +
                              "\",\"schema\":\"" + File.Exists(AppPaths.SchemaFile) + "\"}");
            return 0;
        }

        // A marker in the folder the widget can read: it separates "the host never started" from
        // "the host started and could not reach the widget", which look identical on screen.
        try
        {
            var shared = Log.SharedFolder();
            if (shared is not null)
                File.WriteAllText(Path.Combine(shared, "host.started"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " pid " + Environment.ProcessId);
                // A stale heartbeat from a host that died must not outlive this start.
                File.WriteAllText(Path.Combine(shared, "host.alive"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " pid " + Environment.ProcessId);
        }
        catch
        {
            // The marker is a courtesy, never a reason to fail.
        }

        using var single = new Mutex(true, @"Local\IlionHud.Host", out var isFirst);
        if (!isFirst)
        {
            Log.Info("Another host instance is already running; exiting.");
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("Unhandled", e.ExceptionObject as Exception);

        try
        {
            using var backend = new IlionBackend();
            using var cts = new CancellationTokenSource();

            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            var code = Bridge.RunAsync(backend, cts.Token).GetAwaiter().GetResult();
            Log.Info($"Host exiting with {code}.");
            return code;
        }
        catch (Exception ex)
        {
            Log.Error("Host failed to start", ex);
            return 1;
        }
    }
}
