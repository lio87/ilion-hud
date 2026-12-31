using System.Text.Json.Nodes;
using IlionHud.Contract;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.Foundation.Collections;

namespace IlionHud.Host;

/// <summary>
/// The host side of the widget bridge. The widget owns the app service; this process opens it
/// as a client, answers commands and pushes notices back on the same connection.
/// </summary>
internal sealed class Bridge
{
    private readonly IlionBackend _backend;
    private AppServiceConnection? _connection;

    private Bridge(IlionBackend backend) => _backend = backend;

    public static async Task<int> RunAsync(IlionBackend backend, CancellationToken token)
    {
        var bridge = new Bridge(backend);
        return await bridge.RunAsync(token);
    }

    private async Task<int> RunAsync(CancellationToken token)
    {
        string family;
        try
        {
            family = Package.Current.Id.FamilyName;
        }
        catch (Exception ex)
        {
            Log.Error("This process is not running inside the Xbox Ally X package, so it cannot reach the widget.", ex);
            return 3;
        }

        _connection = new AppServiceConnection
        {
            PackageFamilyName = family,
            AppServiceName = Protocol.ServiceName,
        };

        // The widget may still be wiring its side up when this process starts, so a first refusal is
        // not the answer: it is tried again for a few seconds before giving up.
        AppServiceConnectionStatus status = AppServiceConnectionStatus.Unknown;
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            status = await _connection.OpenAsync();
            if (status == AppServiceConnectionStatus.Success) break;
            Log.Warn($"AppService open attempt {attempt}: {status}");
            if (attempt < 6) await Task.Delay(1000, token);
        }

        if (status != AppServiceConnectionStatus.Success)
        {
            // The launcher works and this process runs; only the app service refuses. A folder both
            // sides can already read and write is enough to carry the same commands, so the widget
            // is not left with empty tabs over a handshake Windows will not complete.
            Log.Error($"AppService open failed after 6 attempts: {status}. Falling back to the folder bridge.");
            return await RunFolderBridgeAsync(token);
        }

        _connection.RequestReceived += OnRequestReceived;
        _connection.ServiceClosed += (_, _) => Log.Info("The widget closed the connection.");
        _backend.Notice += OnNotice;

        Log.Info("Connected to the widget.");

        try
        {
            await Task.Delay(Timeout.Infinite, token);
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        finally
        {
            _connection.RequestReceived -= OnRequestReceived;
            _backend.Notice -= OnNotice;
        }

        return 0;
    }

    private void OnNotice(JsonObject notice)
    {
        var connection = _connection;
        if (connection is null) return;

        _ = Task.Run(async () =>
        {
            try
            {
                var message = new ValueSet
                {
                    [Protocol.KeyCommand] = Protocol.CmdEvent,
                    [Protocol.KeyJson] = notice.ToJsonString(),
                };
                await connection.SendMessageAsync(message);
            }
            catch (Exception ex)
            {
                Log.Warn("Could not deliver notice: " + ex.Message);
            }
        });
    }

    private void OnRequestReceived(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
    {
        var deferral = args.GetDeferral();
        _ = Task.Run(async () =>
        {
            var response = new ValueSet();
            try
            {
                var request = args.Request.Message;
                var command = request.TryGetValue(Protocol.KeyCommand, out var raw) ? raw as string : null;
                var payload = request.TryGetValue(Protocol.KeyJson, out var body) ? body as string : null;

                var result = Dispatch(command, payload);
                response[Protocol.KeyOk] = result["ok"]?.GetValue<bool>() ?? false;
                if (result["json"] is { } json) response[Protocol.KeyJson] = json.GetValue<string>();
                if (result["error"] is { } error) response[Protocol.KeyError] = error.GetValue<string>();
            }
            catch (Exception ex)
            {
                Log.Error("Command failed", ex);
                response[Protocol.KeyOk] = false;
                response[Protocol.KeyError] = ex.Message;
            }
            finally
            {
                try
                {
                    await args.Request.SendResponseAsync(response);
                }
                catch (Exception ex)
                {
                    Log.Warn("Could not answer the widget: " + ex.Message);
                }

                deferral.Complete();
            }
        });
    }

    /// <summary>
    /// Commands over files in the folder the widget and this process both own: the widget writes
    /// req-&lt;id&gt;.json, this answers res-&lt;id&gt;.json, and both sides poll. Slower than the app
    /// service and far more reliable, because it needs nothing from Windows but the file system.
    /// </summary>
    private async Task<int> RunFolderBridgeAsync(CancellationToken token)
    {
        var shared = Log.SharedFolder();
        if (shared is null)
        {
            Log.Error("No package folder to bridge through.");
            return 2;
        }

        var folder = Path.Combine(shared, "bridge");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(shared, "host.ready"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " pid " + Environment.ProcessId);

        // The widget reads this to tell "the command is slow" (a download can take minutes) from
        // "the host died and this request will never be answered". A thread of its own, because the
        // loop below blocks for the length of a command.
        var alive = Path.Combine(shared, "host.alive");
        var beating = true;
        var beat = new Thread(() =>
        {
            while (beating)
            {
                try
                {
                    File.WriteAllText(alive, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " pid " + Environment.ProcessId);
                }
                catch
                {
                    // The heartbeat is a courtesy, never a reason to fail.
                }
                Thread.Sleep(5000); // five seconds: well inside the widget's twenty-second staleness check, and one write instead of two
            }
        })
        { IsBackground = true, Name = "heartbeat" };
        beat.Start();

        Log.Info("Folder bridge ready at " + folder);

        while (!token.IsCancellationRequested)
        {
            try
            {
                foreach (var request in Directory.GetFiles(folder, "req-*.json"))
                {
                    var name = Path.GetFileNameWithoutExtension(request);
                    var id = name.Substring(4);
                    JsonObject answer;
                    string? command = null;
                    string? payload = null;
                    try
                    {
                        var body = JsonNode.Parse(File.ReadAllText(request)) as JsonObject;
                        command = body?["cmd"]?.GetValue<string>();
                        payload = body?["json"]?.GetValue<string>();
                    }
                    catch (Exception ex)
                    {
                        answer = new JsonObject { ["ok"] = false, ["error"] = "Bad request: " + ex.Message };
                        File.WriteAllText(Path.Combine(folder, "res-" + id + ".json"), answer.ToJsonString());
                        try { File.Delete(request); } catch { }
                        continue;
                    }

                    // A command that throws answers with its own words, the same as the app service
                    // does; "Bad request" is only for a request this process could not read.
                    try
                    {
                        answer = Dispatch(command, payload);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Command failed over the folder bridge: " + command, ex);
                        answer = new JsonObject { ["ok"] = false, ["error"] = ex.Message };
                    }

                    File.WriteAllText(Path.Combine(folder, "res-" + id + ".json"), answer.ToJsonString());
                    try { File.Delete(request); } catch { }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Folder bridge: " + ex.Message);
            }

            await Task.Delay(200, token);
        }

        beating = false;
        try { File.Delete(alive); } catch { }
        return 0;
    }

    private JsonObject Dispatch(string? command, string? payload)
    {
        JsonNode? args = null;
        if (!string.IsNullOrWhiteSpace(payload))
        {
            try
            {
                args = JsonNode.Parse(payload!);
            }
            catch (Exception ex)
            {
                return new JsonObject { ["ok"] = false, ["error"] = "Bad payload: " + ex.Message };
            }
        }

        switch (command)
        {
            case Protocol.CmdPing:
                return new JsonObject
                {
                    ["ok"] = true,
                    ["json"] = new JsonObject { ["version"] = Protocol.Version, ["host"] = "0.1.0" }.ToJsonString(),
                };

            case Protocol.CmdStatus:
                return new JsonObject { ["ok"] = true, ["json"] = _backend.Status().ToJsonString() };

            case Protocol.CmdSaveReport:
                return _backend.SaveReport(args as JsonObject);

            case Protocol.CmdVerify:
                return _backend.Verify();

            case Protocol.CmdInstall:
                return _backend.Install(args?["proxy"]?.GetValue<string>() ?? "dxgi.dll");

            case Protocol.CmdRollback:
                return _backend.Rollback();

            case Protocol.CmdUninstall:
                return _backend.Uninstall();
            case Protocol.CmdMfgVariant:
                return _backend.AddMfgVariant();

            case Protocol.CmdModVersions:
                return _backend.ModVersions();

            case Protocol.CmdAddNoExcuse:
                return _backend.AddNoExcuse();

            case Protocol.CmdSetSetting:
            {
                var id = args?["id"]?.GetValue<string>();
                var value = args?["value"]?.GetValue<string>();
                if (id is null || value is null) return new JsonObject { ["ok"] = false, ["error"] = "id and value are required." };
                return _backend.SetSetting(id, value);
            }

            case Protocol.CmdApplyBest:
                return _backend.ApplyBest();

            case Protocol.CmdProfiles:
                return _backend.Profiles();

            case Protocol.CmdSaveProfile:
                return _backend.SaveProfile(args?["name"]?.GetValue<string>());

            case Protocol.CmdApplyProfile:
                return _backend.ApplyProfile(args?["id"]?.GetValue<string>());

            case Protocol.CmdDeleteProfile:
                return _backend.DeleteProfile(args?["id"]?.GetValue<string>());

            case Protocol.CmdZipLogs:
                return _backend.ZipLogs();

            case Protocol.CmdAddLossy:
                return _backend.AddLiteLossy();

            case Protocol.CmdRestart:
                return _backend.RestartGame();

            case Protocol.CmdBackupOld:
                return _backend.BackupOld();

            case Protocol.CmdRestoreOld:
                return _backend.RestoreOld(args?["id"]?.GetValue<string>());

            case Protocol.CmdRestoreIni:
                return _backend.RestoreIniBackup();

            case Protocol.CmdKeyStatus:
                return _backend.KeyStatus();

            case Protocol.CmdOptiStatus:
                return _backend.EngineStatus();

            case Protocol.CmdOptiInstall:
                return _backend.EngineInstall(
                    args?["proxy"]?.GetValue<string>(),
                    args?["lossy"]?.GetValue<bool>() ?? true);

            case Protocol.CmdOptiUninstall:
                return _backend.EngineUninstall();

            case Protocol.CmdSaveKey:
                return _backend.SaveKey(args?["token"]?.GetValue<string>());

            case Protocol.CmdUpdateCheck:
                return _backend.UpdateCheck();

            case Protocol.CmdUpdateDownload:
                return _backend.UpdateDownload();

            case Protocol.CmdUpdateInstall:
                return _backend.UpdateInstall();

            case Protocol.CmdOpenLogFolder:
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = AppPaths.Logs,
                    UseShellExecute = true,
                });
                return new JsonObject { ["ok"] = true, ["json"] = "{}" };

            default:
                return new JsonObject { ["ok"] = false, ["error"] = $"Unknown command '{command}'." };
        }
    }
}
