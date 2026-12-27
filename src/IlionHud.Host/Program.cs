namespace IlionHud.Host;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        AppPaths.EnsureCreated();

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
