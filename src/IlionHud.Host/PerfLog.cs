using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace IlionHud.Host;

/// <summary>
/// The per-session performance log. One JSON Lines file per session in %LOCALAPPDATA%\IlionHud\logs,
/// one row a second, written by a background timer so nothing in the game's path waits on it.
///
/// What is in the row: process CPU and memory, GPU 3D utilisation and dedicated VRAM from
/// Windows' own GPU performance counters, plus the game and profile the row belongs to.
/// What is not readable yet is listed in every row as unavailable rather than written as zero:
/// FPS and latency need OptiScaler's frame counters, and chip power needs ADLX. The schema and
/// the reasons live in docs/PERF-LOG.md.
/// </summary>
public sealed class PerfLog : IDisposable
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private static readonly string[] Unavailable = { "fps", "frametime", "gpu_power_w", "latency", "gpu_clock" };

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

        GpuCounters.Open();

        Write(new Dictionary<string, object?>
        {
            ["kind"] = "header",
            ["t"] = DateTime.Now.ToString("o"),
            ["host"] = "0.3.0",
            ["note"] = "one row a second; a value that cannot be read is listed in 'unavailable', never written as zero",
            ["gpu_counters"] = GpuCounters.Available,
            ["unavailable"] = Unavailable,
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

        var (gpuLoad, vram) = GpuCounters.Read();

        Write(new Dictionary<string, object?>
        {
            ["t"] = DateTime.Now.ToString("o"),
            ["game"] = Safe(_game),
            ["profile"] = Safe(_profile),
            ["cpu_pct"] = cpu,
            ["ram_mb"] = ram,
            ["gpu_pct"] = gpuLoad,
            ["vram_mb"] = vram,
            ["unavailable"] = Unavailable,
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
        GpuCounters.Close();
    }
}

/// <summary>
/// Windows' own GPU counters, through PDH: 3D engine utilisation and dedicated adapter memory.
/// No vendor SDK and no extra application. Every call is guarded: if the counter set is not
/// there (or PDH refuses it), the row says the value is unavailable rather than zero.
/// </summary>
internal static class GpuCounters
{
    private const uint FmtDouble = 0x00000200;
    private const uint MoreData = 0x800007D2;

    private static IntPtr _query;
    private static IntPtr _load;
    private static IntPtr _vram;
    private static bool _tried;
    private static bool _open;

    public static bool Available => _open;

    public static void Open()
    {
        if (_tried) return;
        _tried = true;

        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;

            var load = PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _load);
            var vram = PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _vram);

            _open = load == 0 || vram == 0;
            if (load != 0) _load = IntPtr.Zero;
            if (vram != 0) _vram = IntPtr.Zero;

            // The first collect only primes the counters; utilisation needs two samples.
            PdhCollectQueryData(_query);
            Log.Info("GPU counters: " + (_open ? "open" : "not available on this system"));
        }
        catch (Exception ex)
        {
            Log.Warn("GPU counters could not be opened: " + ex.Message);
            _open = false;
        }
    }

    public static (double? Load, double? VramMb) Read()
    {
        if (!_open || _query == IntPtr.Zero) return (null, null);

        try
        {
            if (PdhCollectQueryData(_query) != 0) return (null, null);

            double? load = _load == IntPtr.Zero ? null : Sum(_load);
            var bytes = _vram == IntPtr.Zero ? null : Sum(_vram);

            return (
                load is null ? null : Math.Round(Math.Min(100, Math.Max(0, load.Value)), 1),
                bytes is null ? null : Math.Round(bytes.Value / 1024.0 / 1024.0, 1));
        }
        catch (Exception ex)
        {
            Log.Warn("GPU counter read failed: " + ex.Message);
            return (null, null);
        }
    }

    private static double? Sum(IntPtr counter)
    {
        uint size = 0;
        var status = PdhGetFormattedCounterArray(counter, FmtDouble, ref size, out _, IntPtr.Zero);
        if (status != MoreData || size == 0) return null;

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, FmtDouble, ref size, out var count, buffer) != 0) return null;

            var stride = Marshal.SizeOf<CounterItem>();
            double total = 0;
            var any = false;

            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * stride);
                if (item.Status != 0) continue;
                total += item.Value;
                any = true;
            }

            return any ? total : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static void Close()
    {
        try
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        }
        catch
        {
            // Closing must never fail loudly.
        }

        _query = IntPtr.Zero;
        _open = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
