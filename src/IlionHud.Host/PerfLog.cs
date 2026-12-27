using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace IlionHud.Host;

/// <summary>
/// The per-session performance log. One JSON Lines file per session in %LOCALAPPDATA%\IlionHud\logs,
/// one row a second, written by a background timer so nothing in the game's path waits on it.
///
/// What is cheap and therefore in the row: process CPU, working set, and the context (game, profile,
/// time). What is not readable yet is listed in every row as unavailable rather than written as zero:
/// FPS, GPU power, latency and GPU load need ADLX and a frame-time source, which are the next step.
/// The schema and the reasons live in docs/PERF-LOG.md.
/// </summary>
public sealed class PerfLog : IDisposable
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private readonly object _gate = new();
    private readonly string _path;
    private readonly Func<string> _game;
    private readonly Func<string> _profile;
    private readonly Timer _timer;

    private Process? _process;
    private TimeSpan _lastCpu;
    private DateTime _lastAt;
    private bool _disposed;

    public PerfLog(Func<string> game, Func<string> profile)
    {
        _game = game;
        _profile = profile;

        Directory.CreateDirectory(AppPaths.Logs);
        _path = Path.Combine(AppPaths.Logs, "session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".jsonl");

        try
        {
            _process = Process.GetCurrentProcess();
            _lastCpu = _process.TotalProcessorTime;
            _lastAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            Log.Warn("The performance log cannot read this process: " + ex.Message);
        }

        Write(new Dictionary<string, object?>
        {
            ["kind"] = "header",
            ["t"] = DateTime.Now.ToString("o"),
            ["host"] = "0.2.0",
            ["note"] = "one row a second; a value that cannot be read is listed in 'unavailable', never written as zero",
            ["unavailable"] = new[] { "fps", "gpu_power_w", "latency", "gpu_util", "gpu_clock", "vram" },
        });

        _timer = new Timer(_ => Sample(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Log.Info("Performance log: " + _path);
    }

    public string Path_ => _path;

    private void Sample()
    {
        if (_disposed) return;

        double? cpu = null;
        double? ram = null;

        try
        {
            var process = _process;
            if (process is not null)
            {
                process.Refresh();
                var now = DateTime.UtcNow;
                var cpuNow = process.TotalProcessorTime;
                var elapsed = (now - _lastAt).TotalMilliseconds;
                if (elapsed > 250)
                {
                    var used = (cpuNow - _lastCpu).TotalMilliseconds;
                    cpu = Math.Round(Math.Max(0, used) / elapsed / Environment.ProcessorCount * 100.0, 1);
                    _lastCpu = cpuNow;
                    _lastAt = now;
                }

                ram = Math.Round(process.WorkingSet64 / 1024.0 / 1024.0, 1);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Performance log sample failed: " + ex.Message);
        }

        Write(new Dictionary<string, object?>
        {
            ["t"] = DateTime.Now.ToString("o"),
            ["game"] = Safe(_game),
            ["profile"] = Safe(_profile),
            ["cpu_pct"] = cpu,
            ["ram_mb"] = ram,
            ["unavailable"] = new[] { "fps", "gpu_power_w", "latency", "gpu_util", "gpu_clock", "vram" },
        });
    }

    private static string Safe(Func<string> read)
    {
        try { return read() ?? ""; }
        catch { return ""; }
    }

    private void Write(Dictionary<string, object?> row)
    {
        try
        {
            var line = JsonSerializer.Serialize(row, Options);
            lock (_gate) File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Log.Warn("Performance log write failed: " + ex.Message);
        }
    }

    /// <summary>Zips the whole log folder next to the user's Desktop and returns the file.</summary>
    public static string ZipLogs()
    {
        Directory.CreateDirectory(AppPaths.Logs);

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(desktop)) desktop = AppPaths.Root;

        var zip = Path.Combine(desktop, "ilion-hud-logs-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip");
        if (File.Exists(zip)) File.Delete(zip);

        ZipFile.CreateFromDirectory(AppPaths.Logs, zip, CompressionLevel.Optimal, false);
        return zip;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _timer.Dispose(); } catch { }
        try { _process?.Dispose(); } catch { }
    }
}
