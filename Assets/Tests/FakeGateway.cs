using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// Minimal local stand-in for the gateway's WebSocket for tests: sends the connect challenge, answers the connect and
/// subscribe requests as the gateway does, records every frame it receives, and sends events with <see cref="Send"/>.
/// It answers <c>chat.send</c> with the run's id, and replies with <see cref="AutoReply"/> if set; <c>chat.history</c>
/// with <see cref="History"/>, <c>sessions.describe</c> with <see cref="Session"/>, and <c>sessions.patch</c> as done,
/// with the model and thinking level patched written into <see cref="Session"/>; <c>config.get</c> with
/// <see cref="Config"/>, and <c>config.patch</c> by merging its patch into <see cref="Config"/>. One connection at a time.
/// </summary>
sealed class FakeGateway : IDisposable
{
    public string Url { get; }
    public string HttpUrl => Url.Replace("ws://", "http://");
    /// <summary>If set, the connect request is refused.</summary>
    public bool RefuseConnect;
    /// <summary>If set, HTTP workspace routes require <c>Authorization: Bearer &lt;ExpectedToken&gt;</c>.</summary>
    public string ExpectedToken;
    /// <summary>The frames received, oldest first.</summary>
    public readonly List<JObject> Received = new List<JObject>();
    /// <summary>How many connections were accepted.</summary>
    public int Connections { get; private set; }
    /// <summary>If set, every message sent with chat.send is answered with this reply at once (<see cref="Reply"/>).</summary>
    public string AutoReply;
    /// <summary>If set, chat.send is refused with this error message.</summary>
    public string RefuseChat;
    /// <summary>The messages chat.history returns, as the gateway's JSON array.</summary>
    public string History = "[]";
    /// <summary>If set, sessions.patch is answered only once this completes.</summary>
    public TaskCompletionSource<bool> HoldPatch;
    /// <summary>The session row that sessions.describe returns.</summary>
    public JObject Session = JObject.Parse("{\"modelProvider\":\"litellm\",\"model\":\"gwdg-deepseek-v4-flash\",\"thinkingDefault\":\"off\"," +
        "\"thinkingLevels\":[{\"id\":\"off\",\"label\":\"off\"},{\"id\":\"low\",\"label\":\"low\"},{\"id\":\"high\",\"label\":\"high\"}]}");
    /// <summary>The models that models.list returns, as "provider/id", in this order.</summary>
    public string[] ModelList = { "litellm/gwdg-deepseek-v4-flash", "litellm/gwdg-qwen3.8-27b", "ollama/gpt-oss:120b" };
    /// <summary>The inputs models.list declares for a model; models not listed declare text only.</summary>
    public readonly Dictionary<string, ModelInputs> ModelInputs = new Dictionary<string, ModelInputs>();
    /// <summary>The gateway config that config.get returns and config.patch changes.</summary>
    public JObject Config = new JObject();
    /// <summary>The id of the run of the last message sent with chat.send; null before the first.</summary>
    public string LastRun { get; private set; }
    /// <summary>The messages sent with chat.send, oldest first.</summary>
    public readonly List<string> Messages = new List<string>();
    /// <summary>Current entries of the workspace manifest served by <c>GET /xrclaw/workspace</c>.</summary>
    public readonly List<JObject> WorkspaceManifest = new List<JObject>();
    /// <summary>Workspace files served by <c>GET /xrclaw/workspace/files/&lt;path&gt;</c>, keyed by workspace-relative path.</summary>
    public readonly Dictionary<string, string> WorkspaceFiles = new Dictionary<string, string>();
    /// <summary>Recorded HTTP requests (method, path, Authorization header).</summary>
    public readonly List<(string Method, string Path, string Authorization)> HttpRequests = new List<(string, string, string)>();
    /// <summary>Recorded HTTP requests with their body: method, path, Content-Type and bytes.</summary>
    public readonly List<(string Method, string Path, string ContentType, byte[] Body)> HttpPosts = new List<(string, string, string, byte[])>();
    /// <summary>Item IDs deleted via <c>DELETE /xrclaw/workspace/items/:id</c>.</summary>
    public readonly List<string> DeletedWorkspaceIds = new List<string>();
    /// <summary>Scroll states posted via <c>POST /xrclaw/workspace/scroll/&lt;toolCallId&gt;</c> (#310).</summary>
    public readonly List<(string ToolCallId, JObject State)> PostedScrollStates = new List<(string, JObject)>();

    readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    readonly object httpLock = new object();
    Stream stream;   // of the current WebSocket connection; null while there is none

    public FakeGateway()
    {
        listener.Start();
        Url = $"ws://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        Serve();
    }

    public void Dispose()
    {
        listener.Stop();
        stream?.Dispose();
    }

    /// <summary>Sends a frame to the client.</summary>
    public void Send(string frame)
    {
        var payload = Encoding.UTF8.GetBytes(frame);
        var header = payload.Length < 126 ? new byte[] { 0x81, (byte)payload.Length }
            : new byte[] { 0x81, 126, (byte)(payload.Length >> 8), (byte)payload.Length };
        stream.Write(header, 0, header.Length);
        stream.Write(payload, 0, payload.Length);
    }

    /// <summary>
    /// The agent's whole run for the last message: it starts, the reply arrives in one delta, and it ends with the
    /// final message.
    /// </summary>
    public void Reply(string text)
    {
        Send(TestUtil.RunEvent("start", LastRun));
        Send(TestUtil.ChatDelta(LastRun, text, snapshot: true));
        Send(TestUtil.RunEvent("end", LastRun));
        Send(TestUtil.ChatFinal(LastRun, text));
    }

    /// <summary>Breaks the current connection.</summary>
    public void Disconnect()
    {
        stream?.Dispose();
        stream = null;
    }

    /// <summary>Adds or updates an entry in <see cref="WorkspaceManifest"/> and optionally its file content.</summary>
    public void SetWorkspaceItem(string id, string title, string kind, string source, int revision, string content = null, string webKey = null)
    {
        lock (httpLock)
        {
            WorkspaceManifest.RemoveAll(e => (string)e["id"] == id);
            var entry = new JObject
            {
                ["id"] = id,
                ["title"] = title,
                ["kind"] = kind,
                ["source"] = source,
                ["revision"] = revision
            };
            if (webKey != null)
                entry["webKey"] = webKey;
            WorkspaceManifest.Add(entry);
            if (content != null)
                WorkspaceFiles[source] = content;
        }
    }

    /// <summary>Removes an entry from <see cref="WorkspaceManifest"/> by id.</summary>
    public void RemoveWorkspaceItem(string id)
    {
        lock (httpLock)
            WorkspaceManifest.RemoveAll(e => (string)e["id"] == id);
    }

    async void Serve()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return;   // stopped
            }
            _ = HandleClient(client);
        }
    }

    async Task HandleClient(TcpClient client)
    {
        Stream s = null;
        try
        {
            s = client.GetStream();
            var request = new StringBuilder();
            var one = new byte[1];
            while (!request.ToString().EndsWith("\r\n\r\n") && await s.ReadAsync(one, 0, 1) == 1)
                request.Append((char)one[0]);
            var lines = request.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
                return;

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 1; i < lines.Length; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon > 0)
                    headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }

            if (headers.TryGetValue("Upgrade", out var upgrade) && upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase))
            {
                Connections++;
                await Talk(s, headers["Sec-WebSocket-Key"]);
            }
            else
            {
                var parts = lines[0].Split(' ');
                if (parts.Length >= 2)
                    await HandleHttp(s, parts[0], parts[1], headers);
            }
        }
        catch (Exception)
        {
            // the connection broke
        }
        finally
        {
            client.Dispose();
            if (s != null && ReferenceEquals(stream, s))
                stream = null;
        }
    }

    async Task HandleHttp(Stream s, string method, string target, Dictionary<string, string> headers)
    {
        headers.TryGetValue("Authorization", out var auth);
        headers.TryGetValue("Content-Type", out var requestContentType);
        var contentLength = headers.TryGetValue("Content-Length", out var declared) && int.TryParse(declared, out var n) ? n : 0;
        var requestBody = contentLength > 0 ? await ReadExactly(s, contentLength) ?? new byte[0] : new byte[0];
        var path = target.Split('?')[0];

        int status;
        string contentType;
        string body;

        lock (httpLock)
        {
            HttpRequests.Add((method, path, auth));
            HttpPosts.Add((method, path, requestContentType, requestBody));
            if (ExpectedToken != null && auth != "Bearer " + ExpectedToken)
            {
                status = 401;
                contentType = "application/json";
                body = "{\"error\":\"unauthorized\"}";
            }
            else if (method == "GET" && path == "/xrclaw/workspace")
            {
                status = 200;
                contentType = "application/json";
                var items = new JArray(WorkspaceManifest.Select(e => e.DeepClone()));
                body = new JObject { ["items"] = items }.ToString(Newtonsoft.Json.Formatting.None);
            }
            else if (method == "DELETE" && path.StartsWith("/xrclaw/workspace/items/"))
            {
                var id = Uri.UnescapeDataString(path.Substring("/xrclaw/workspace/items/".Length));
                DeletedWorkspaceIds.Add(id);
                WorkspaceManifest.RemoveAll(e => (string)e["id"] == id);
                status = 200;
                contentType = "application/json";
                body = "{\"ok\":true}";
            }
            else if (method == "POST" && path == "/xrclaw/workspace/items")
            {
                var posted = JObject.Parse(Encoding.UTF8.GetString(requestBody));
                var title = (string)posted["title"];
                var source = (string)posted["source"];
                var entry = new JObject { ["id"] = title, ["title"] = title, ["kind"] = "web", ["source"] = source, ["revision"] = 1 };
                WorkspaceManifest.Add(entry);
                status = 201;
                contentType = "application/json";
                body = entry.ToString(Newtonsoft.Json.Formatting.None);
            }
            else if (method == "POST" && path.StartsWith("/xrclaw/workspace/scroll/"))
            {
                var toolCallId = Uri.UnescapeDataString(path.Substring("/xrclaw/workspace/scroll/".Length));
                PostedScrollStates.Add((toolCallId, JObject.Parse(Encoding.UTF8.GetString(requestBody))));
                status = 204;
                contentType = "application/json";
                body = "";
            }
            else if (method == "GET" && path.StartsWith("/xrclaw/workspace/files/"))
            {
                var relPath = Uri.UnescapeDataString(path.Substring("/xrclaw/workspace/files/".Length));
                if (WorkspaceFiles.TryGetValue(relPath, out var fileContent))
                {
                    status = 200;
                    contentType = "text/plain; charset=utf-8";
                    body = fileContent;
                }
                else
                {
                    status = 404;
                    contentType = "application/json";
                    body = "{\"error\":\"not found\"}";
                }
            }
            else if (method == "POST" && path.StartsWith("/xrclaw/look/"))
            {
                status = 200;
                contentType = "application/json";
                body = "{\"ok\":true}";
            }
            else
            {
                status = 404;
                contentType = "application/json";
                body = "{\"error\":\"not found\"}";
            }
        }

        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var reason = status == 200 ? "OK" : status == 204 ? "No Content" : status == 401 ? "Unauthorized" : "Not Found";
        var headerBytes = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(headerBytes, 0, headerBytes.Length);
        await s.WriteAsync(bodyBytes, 0, bodyBytes.Length);
        await s.FlushAsync();
    }

    async Task Talk(Stream s, string key)
    {
        using var sha1 = SHA1.Create();
        var accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var response = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
        await s.WriteAsync(response, 0, response.Length);
        stream = s;
        Send("{\"type\":\"event\",\"event\":\"connect.challenge\",\"payload\":{\"nonce\":\"n\",\"ts\":1}}");

        while (true)
        {
            var frame = await ReadFrame(s);
            if (frame == null)
                return;
            Received.Add(frame);
            var id = (string)frame["id"];
            switch ((string)frame["method"])
            {
                case "connect" when RefuseConnect:
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":false,\"error\":{\"code\":\"UNAUTHORIZED\"}}");
                    break;
                case "connect":
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"type\":\"hello-ok\",\"protocol\":4}}");
                    break;
                case "sessions.messages.subscribe":
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"subscribed\":true,\"key\":\"" + frame.SelectToken("params.key") + "\"}}");
                    break;
                case "chat.send" when RefuseChat != null:
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":false,\"error\":{\"code\":\"INVALID_REQUEST\",\"message\":\"" + RefuseChat + "\"}}");
                    break;
                case "chat.send":
                    LastRun = (string)frame.SelectToken("params.idempotencyKey");
                    Messages.Add((string)frame.SelectToken("params.message"));
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"runId\":\"" + LastRun + "\",\"status\":\"started\"}}");
                    if (AutoReply != null)
                        Reply(AutoReply);
                    break;
                case "chat.history":
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"sessionKey\":\"" + frame.SelectToken("params.sessionKey") + "\",\"messages\":" + History + "}}");
                    break;
                case "sessions.describe":
                    var session = (JObject)Session.DeepClone();
                    session["key"] = frame.SelectToken("params.key");
                    Send(new JObject { ["type"] = "res", ["id"] = id, ["ok"] = true, ["payload"] = new JObject { ["session"] = session } }
                        .ToString(Newtonsoft.Json.Formatting.None));
                    break;
                case "sessions.subscribe":
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"subscribed\":true}}");
                    break;
                case "models.list":
                    var models = new JArray(TestUtil.OfferedModels(ModelList, ModelInputs).Select(m => new JObject
                    {
                        ["provider"] = m.Name.Split('/', 2)[0],
                        ["id"] = m.Name.Split('/', 2)[1],
                        ["input"] = new JArray(TestUtil.InputNames(m.Inputs)),
                    }));
                    Send(new JObject { ["type"] = "res", ["id"] = id, ["ok"] = true, ["payload"] = new JObject { ["models"] = models } }
                        .ToString(Newtonsoft.Json.Formatting.None));
                    break;
                case "sessions.patch":
                    if (HoldPatch != null)
                        await HoldPatch.Task;
                    if (frame.SelectToken("params") is JObject patch && patch.TryGetValue("thinkingLevel", out var level))
                        Session["thinkingLevel"] = level.DeepClone();
                    if (frame.SelectToken("params.model") is JValue { Type: JTokenType.String } model)
                    {
                        var parts = ((string)model).Split('/', 2);
                        Session["modelProvider"] = parts[0];
                        Session["model"] = parts[1];
                    }
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"ok\":true,\"key\":\"" + frame.SelectToken("params.key") + "\"}}");
                    break;
                case "config.get":
                    Send(new JObject { ["type"] = "res", ["id"] = id, ["ok"] = true, ["payload"] = new JObject { ["config"] = Config.DeepClone(), ["hash"] = Hash } }
                        .ToString(Newtonsoft.Json.Formatting.None));
                    break;
                case "config.patch" when (string)frame.SelectToken("params.baseHash") != Hash:
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":false,\"error\":{\"code\":\"INVALID_REQUEST\",\"message\":\"config changed since last load\"}}");
                    break;
                case "config.patch":
                    MergePatch(Config, JObject.Parse((string)frame.SelectToken("params.raw")));
                    Send("{\"type\":\"res\",\"id\":\"" + id + "\",\"ok\":true,\"payload\":{\"ok\":true}}");
                    break;
            }
        }
    }

    string Hash => "h" + Config.ToString().GetHashCode();

    /// <summary>Applies a JSON merge patch, as config.patch does: objects merge, null deletes, anything else replaces.</summary>
    public static void MergePatch(JObject target, JObject patch)
    {
        foreach (var property in patch.Properties())
        {
            if (property.Value.Type == JTokenType.Null)
                target.Remove(property.Name);
            else if (property.Value is JObject value)
            {
                if (target[property.Name] is not JObject inner)
                    target[property.Name] = inner = new JObject();
                MergePatch(inner, value);
            }
            else
                target[property.Name] = property.Value.DeepClone();
        }
    }

    // Reads one text frame of the client, which is masked; null when the client closes the connection.
    static async Task<JObject> ReadFrame(Stream s)
    {
        var head = await ReadExactly(s, 2);
        if (head == null || (head[0] & 0x0f) == 8)
            return null;
        long length = head[1] & 0x7f;
        if (length == 126)
        {
            var ext = await ReadExactly(s, 2);
            length = (ext[0] << 8) | ext[1];
        }
        else if (length == 127)
        {
            var ext = await ReadExactly(s, 8);
            length = ext.Aggregate(0L, (l, b) => (l << 8) | b);
        }
        var mask = await ReadExactly(s, 4);
        var payload = await ReadExactly(s, (int)length);
        for (var i = 0; i < payload.Length; i++)
            payload[i] ^= mask[i % 4];
        return JObject.Parse(Encoding.UTF8.GetString(payload));
    }

    static async Task<byte[]> ReadExactly(Stream s, int count)
    {
        var buffer = new byte[count];
        for (var read = 0; read < count;)
        {
            var n = await s.ReadAsync(buffer, read, count - read);
            if (n == 0)
                return null;
            read += n;
        }
        return buffer;
    }
}
