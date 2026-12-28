using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using IlionHud.Contract;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.Data.Json;
using Windows.Foundation.Collections;

namespace IlionHud.Widget.Services
{
    /// <summary>
    /// The widget side of the bridge. It starts the full-trust host on first use, then sends
    /// commands over the app service and waits for the answer.
    /// </summary>
    public sealed class HostBridge
    {
        private static readonly HostBridge Instance = new HostBridge();

        public static HostBridge Current { get { return Instance; } }

        private AppServiceConnection _connection;
        private TaskCompletionSource<AppServiceConnection> _waiting;

        /// <summary>Raised when the host pushes something on its own, such as an install that finished.</summary>
        public event Action<JsonObject> Notice;

        private HostBridge() { }

        public bool Connected { get { return _connection != null; } }

        /// <summary>The reason the host did not start, in the words Windows used. Shown on screen.</summary>
        public string LastStartError { get; private set; } = "";

        public void Attach(AppServiceConnection connection)
        {
            if (connection == null || _connection != null) return;

            _connection = connection;
            connection.RequestReceived += OnRequestReceived;

            var waiting = _waiting;
            if (waiting != null) waiting.TrySetResult(connection);
        }

        public void Detach()
        {
            if (_connection == null) return;
            try { _connection.RequestReceived -= OnRequestReceived; }
            catch { }
            _connection = null;
        }

        private bool _folderBridge;

        public async Task<JsonObject> CallAsync(string command, JsonObject payload, int timeoutMs)
        {
            // The first start of the host on a handheld is slow: a self-contained .NET app of about
            // 160 MB coming off the package folder, with antivirus reading every file. Twenty-five
            // seconds was not enough to tell "slow" from "broken", so the wait is a minute and a half
            // and the widget says it is still working.
            var connection = _folderBridge ? null : await EnsureAsync(20000);
            if (connection == null)
            {
                // The host is up (it wrote its start marker) but the app service will not open:
                // same commands, carried by files in the folder both sides own. If the host never
                // started at all, say so now instead of letting the call sit until it times out.
                if (StartedMarker().Length == 0)
                    throw new InvalidOperationException(LastStartError.Length > 0
                        ? "The ILION host did not start: " + LastStartError
                        : "The ILION host did not start (no start marker in the package folder).");

                _folderBridge = true;
                return await CallOverFilesAsync(command, payload, timeoutMs);
            }

            var message = new ValueSet();
            message[Protocol.KeyCommand] = command;
            if (payload != null) message[Protocol.KeyJson] = payload.Stringify();

            var send = connection.SendMessageAsync(message).AsTask();
            var finished = await Task.WhenAny(send, Task.Delay(timeoutMs));
            if (finished != send) throw new TimeoutException("The ILION host did not answer in time.");

            var response = await send;
            if (response.Status != AppServiceResponseStatus.Success)
                throw new InvalidOperationException("The ILION host answered " + response.Status + ".");

            var values = response.Message;
            object rawOk;
            var ok = values.TryGetValue(Protocol.KeyOk, out rawOk) && rawOk is bool && (bool)rawOk;
            if (!ok)
            {
                object rawError;
                var error = values.TryGetValue(Protocol.KeyError, out rawError) && rawError is string
                    ? (string)rawError
                    : "The ILION host refused the request.";
                throw new InvalidOperationException(error);
            }

            object rawJson;
            if (values.TryGetValue(Protocol.KeyJson, out rawJson) && rawJson is string)
            {
                var text = (string)rawJson;
                if (text.Length > 0) return JsonObject.Parse(text);
            }

            return new JsonObject();
        }

        private async Task<AppServiceConnection> EnsureAsync(int timeoutMs)
        {
            if (_connection != null) return _connection;

            var waiting = new TaskCompletionSource<AppServiceConnection>();
            _waiting = waiting;

            LastStartError = "";
            try
            {
                await Windows.ApplicationModel.FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync(Protocol.FullTrustGroup);
            }
            catch (Exception first)
            {
                // Say why instead of swallowing it: "did not start" with no reason cost him a test.
                LastStartError = "launch with group failed: 0x" + first.HResult.ToString("X8") + " " + first.Message;
                try
                {
                    // A build without the parameter group still has a plain launcher.
                    await Windows.ApplicationModel.FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();
                    LastStartError = "launch with group failed (0x" + first.HResult.ToString("X8") + "), plain launch worked";
                }
                catch (Exception second)
                {
                    LastStartError = "launch failed: 0x" + second.HResult.ToString("X8") + " " + second.Message;
                }
            }

            // Wait for the app service, but do not sit on it: as soon as the host writes its start
            // marker, give the handshake a couple of seconds and then move to the folder bridge.
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline && !waiting.Task.IsCompleted)
            {
                if (StartedMarker().Length > 0)
                {
                    await Task.Delay(2500);
                    break;
                }
                await Task.Delay(250);
            }

            _waiting = null;
            if (!waiting.Task.IsCompleted)
            {
                if (LastStartError.Length == 0)
                {
                    var marker = StartedMarker();
                    LastStartError = marker.Length > 0
                        ? "the host started (" + marker + ") but never reached the widget"
                        : "the host never started at all (no marker in the package folder)";
                }
                return null;
            }
            LastStartError = "";
            return waiting.Task.Result;
        }

        /// <summary>
        /// One command over files: write req-&lt;id&gt;.json, wait for res-&lt;id&gt;.json. The host
        /// polls the same folder, so this works with nothing from Windows but the file system.
        /// </summary>
        private async Task<JsonObject> CallOverFilesAsync(string command, JsonObject payload, int timeoutMs)
        {
            var folder = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "bridge");
            System.IO.Directory.CreateDirectory(folder);

            var id = Guid.NewGuid().ToString("N");
            var request = new JsonObject();
            request["cmd"] = JsonValue.CreateStringValue(command);
            request["json"] = JsonValue.CreateStringValue(payload == null ? "" : payload.Stringify());
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "req-" + id + ".json"), request.Stringify());

            var answerPath = System.IO.Path.Combine(folder, "res-" + id + ".json");
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            var began = DateTime.UtcNow;
            while (DateTime.UtcNow < deadline)
            {
                if (System.IO.File.Exists(answerPath))
                {
                    var text = System.IO.File.ReadAllText(answerPath);
                    try { System.IO.File.Delete(answerPath); } catch { }
                    var result = JsonObject.Parse(text);
                    var ok = result.ContainsKey("ok") && result["ok"].GetBoolean();
                    if (!ok)
                    {
                        var error = result.ContainsKey("error") ? result["error"].GetString() : "The host refused the request.";
                        throw new InvalidOperationException(error);
                    }
                    if (result.ContainsKey("json"))
                    {
                        var inner = result["json"].GetString();
                        if (!string.IsNullOrEmpty(inner)) return JsonObject.Parse(inner);
                    }
                    return new JsonObject();
                }

                // A host that died leaves the request unanswered. Its heartbeat is what tells that
                // apart from a command that is simply slow (a download can take minutes), so the
                // screen says the host stopped instead of spinning until the timeout.
                var age = HeartbeatAge();
                if (age.HasValue && age.Value > TimeSpan.FromSeconds(20))
                    throw new InvalidOperationException("The ILION host stopped answering (last heartbeat " +
                        age.Value.TotalSeconds.ToString("0") + "s ago). Reopen the widget to start it again.");
                if (!age.HasValue && DateTime.UtcNow - began > TimeSpan.FromSeconds(30))
                    throw new InvalidOperationException("The ILION host is not running (nothing in the package folder). Reopen the widget to start it again.");

                await Task.Delay(200);
            }

            throw new TimeoutException("The ILION host did not answer in time.");
        }

        /// <summary>How long ago the host last wrote its heartbeat, or null when it never has.</summary>
        private static TimeSpan? HeartbeatAge()
        {
            try
            {
                var path = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "host.alive");
                if (!System.IO.File.Exists(path)) return null;
                var text = System.IO.File.ReadAllText(path).Trim();
                if (text.Length < 19) return null;
                DateTime stamp;
                if (!DateTime.TryParseExact(text.Substring(0, 23),
                        new[] { "yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd HH:mm:ss" },
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out stamp))
                    return null;
                var age = DateTime.Now - stamp;
                return age < TimeSpan.Zero ? TimeSpan.Zero : age;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>What the host wrote into the package folder when it started, if it did.</summary>
        private static string StartedMarker()
        {
            try
            {
                var path = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "host.started");
                return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path).Trim() : "";
            }
            catch
            {
                return "";
            }
        }

        private void OnRequestReceived(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
        {
            var deferral = args.GetDeferral();
            try
            {
                var message = args.Request.Message;
                object rawCommand;
                var command = message.TryGetValue(Protocol.KeyCommand, out rawCommand) ? rawCommand as string : null;

                if (command == Protocol.CmdEvent)
                {
                    object rawPayload;
                    if (message.TryGetValue(Protocol.KeyJson, out rawPayload) && rawPayload is string)
                    {
                        var handler = Notice;
                        if (handler != null)
                        {
                            try { handler(JsonObject.Parse((string)rawPayload)); }
                            catch { }
                        }
                    }
                }

                var response = new ValueSet();
                response[Protocol.KeyOk] = true;
                var sending = args.Request.SendResponseAsync(response);
            }
            finally
            {
                deferral.Complete();
            }
        }
    }
}
