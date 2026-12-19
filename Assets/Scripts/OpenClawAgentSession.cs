using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>What the agent does during a run, as the gateway reports it.</summary>
public enum AgentActivity { Thinking, LookingUp, Remembering, Looking }

/// <summary>
/// The agent session on the OpenClaw gateway, over its WebSocket (#49, ADR 0015). Connects as a local backend client
/// with the gateway token, which needs no device identity on loopback, and subscribes to the session.
/// <list type="bullet">
/// <item>A message goes to the agent with <c>chat.send</c>, which starts a run with the message's own id; its reply
/// streams back in that run's <c>chat</c> events (<see cref="AgentReply"/>), holding remarks as soon as they are
/// written. While the run goes on, the agent is thinking, unless a tool runs (<c>agent</c> tool items): an outside tool
/// (<see cref="OutsideTools"/>) means it is looking something up, any other tool of its own that it is remembering.
/// The tools that search and call its tool catalog don't count.</item>
/// <item>The last messages come from <c>chat.history</c>. The session's settings are read with
/// <c>sessions.describe</c> and its LLM set with <c>sessions.patch</c>; the agent's thinking level is read from and
/// written to the gateway config with <c>config.get</c> and <c>config.patch</c>, which the gateway applies without a
/// restart (<see cref="ISessionSettings"/>, used by <see cref="ModelSettings"/>; <see cref="ThinkingConfig"/>, #92).
/// The config needs <c>operator.admin</c>.</item>
/// <item>The agent reports who the user is with its tool <c>report_user(name, consent)</c>, which runs on the gateway
/// (openclaw-plugin/): the call is read from the session's messages. Completed <c>agent</c> tool items for the
/// plugin's workspace tools (<c>open_workspace_item</c>, <c>update_workspace_item</c>, <c>close_workspace_item</c>)
/// and <c>exec</c> are surfaced on <see cref="IAgentSession"/> (<see cref="WorkspaceChanged"/>,
/// <see cref="WorkspaceFilesChanged"/>) so XR Claw reconciles against the workspace manifest (#217, #219, #232, ADR 0021).</item>
/// </list>
/// Slash commands in a message, such as <c>/model</c>, are run by the gateway as with the HTTP chat before: turning that
/// off needs <c>operator.admin</c>.
/// Events are raised on the thread that called <see cref="Start"/>, the main thread in Unity. When the connection is
/// lost, the replies that stream fail, and it is made again every <see cref="ReconnectSeconds"/>; meanwhile nothing can
/// be sent.
/// </summary>
public class OpenClawAgentSession : IAgentSession, ISessionSettings
{
    public const float ReconnectSeconds = 5;
    /// <summary>How long the post of a look may take, in seconds: less than the gateway tool's 3 s wait (ADR 0025).</summary>
    public const int PostLookTimeoutSeconds = 2;
    public static readonly string[] OutsideTools = { "web_search", "web_fetch", "x_search" };
    static readonly string[] CatalogTools = { "tool_search", "tool_describe", "tool_call" };
    const string ReportUser = "report_user";
    const string ReportEmotion = "report_emotion";
    const string Gesture = "gesture";
    const string ReportLesson = "report_lesson";
    static readonly string[] LessonLanguages = { "English", "French", "German", "Chinese", "Japanese" };
    static readonly string[] LessonLevels = { "A1", "A2", "B1", "B2", "C1", "C2" };
    static readonly string[] EmotionCategories = { "joy", "trust", "fear", "surprise", "sadness", "disgust", "anger", "anticipation", "neutral" };
    const string OpenWorkspaceItem = "open_workspace_item";
    const string UpdateWorkspaceItem = "update_workspace_item";
    const string CloseWorkspaceItem = "close_workspace_item";
    const string ScrollWorkspaceItem = "scroll_workspace_item";
    const string GetWorkspaceItemScroll = "get_workspace_item_scroll";
    const float DefaultScrollPages = 0.8f;
    static readonly HashSet<string> ScrollDirections = new HashSet<string> { "up", "down", "top", "bottom" };
    const string Look = "look";
    // How many entries of the session are read to find the last messages: tool calls and their results are entries too.
    const int HistoryLimit = 20;
    const string ConnectionLost = "The connection to the agent session was lost.";

    // A run of the agent for one of our messages: its reply, and the tools running now, by item id.
    class Run
    {
        public readonly AgentReply Reply;
        public readonly Dictionary<string, string> Tools = new Dictionary<string, string>();
        public bool CameraOn;   // from this run's cue line, so a look with the camera off shows no Looking (#294)
        string committedText = "";
        string currentText = "";
        string currentMessageId;
        bool hadToolSinceMessage;

        public Run(AgentReply reply) { Reply = reply; }

        public void StartTool(string item, string name)
        {
            Tools[item] = name;
            hadToolSinceMessage = true;
        }

        public void EndTool(string item)
        {
            Tools.Remove(item);
        }

        public string OnDelta(string messageId, string messageText, string deltaText, bool replace)
        {
            if ((messageId != null && currentMessageId != null && messageId != currentMessageId) || hadToolSinceMessage)
            {
                committedText = FullText(currentText);
                currentText = "";
                currentMessageId = messageId;
                hadToolSinceMessage = false;
            }
            else if (messageId != null && currentMessageId == null)
            {
                currentMessageId = messageId;
            }

            if (!string.IsNullOrEmpty(messageText))
                currentText = messageText.StartsWith(committedText) ? messageText.Substring(committedText.Length) : messageText;
            else if (replace && !string.IsNullOrEmpty(deltaText))
                currentText = deltaText;
            else if (deltaText != null)
                currentText += deltaText;

            return FullText(currentText);
        }

        public string OnFinal(string messageText)
        {
            if (!string.IsNullOrEmpty(messageText))
                currentText = messageText.StartsWith(committedText) ? messageText.Substring(committedText.Length) : messageText;
            return FullText(currentText);
        }

        string FullText(string current) =>
            current.StartsWith(committedText) ? current
            : committedText.Length > 0 && current.Length > 0 && !committedText.EndsWith("\n") && !current.StartsWith("\n")
                ? committedText + "\n\n" + current
                : committedText + current;
    }

    readonly Func<string> url;
    readonly Func<string> token;
    readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();   // by run id
    readonly Dictionary<string, (string method, TaskCompletionSource<JObject> result)> requests = new Dictionary<string, (string, TaskCompletionSource<JObject>)>();
    readonly HashSet<string> reports = new HashSet<string>();   // ids of the report_user calls acted on
    readonly HashSet<string> scrollRequests = new HashSet<string>();   // ids of scroll_workspace_item calls acted on
    readonly HashSet<string> scrollQueries = new HashSet<string>();   // ids of get_workspace_item_scroll calls acted on
    readonly HashSet<string> emotionReports = new HashSet<string>();   // ids of the report_emotion calls acted on
    readonly HashSet<string> lessonCalls = new HashSet<string>();   // ids of the report_lesson calls acted on
    readonly HashSet<string> gestureCalls = new HashSet<string>();   // ids of the gesture calls acted on
    readonly HashSet<string> looks = new HashSet<string>();   // toolCallIds of the look calls acted on
    readonly HashSet<string> workspaceSignals = new HashSet<string>();   // toolCallIds of workspace tool completions acted on
    readonly SemaphoreSlim sending = new SemaphoreSlim(1, 1);   // a WebSocket sends one frame at a time
    CancellationTokenSource cancel;
    WebSocket socket;   // while connected
    TaskCompletionSource<bool> connecting;   // the attempt to connect going on: true once connected; null between attempts
    bool warned;   // whether the failure to connect was logged since the last connection
    int lastRequest;

    /// <param name="url">The gateway's WebSocket URL, e.g. ws://127.0.0.1:18789; read at every connect.</param>
    /// <param name="sessionKey">The key of the agent session.</param>
    /// <param name="token">The gateway token; read at every connect, and may throw if there is none.</param>
    public OpenClawAgentSession(Func<string> url, string sessionKey, Func<string> token)
    {
        this.url = url;
        SessionKey = sessionKey;
        this.token = token;
    }

    public string SessionKey { get; }

    // The agent's id, from the key "agent:<id>:...".
    string Agent => SessionKey.Split(':')[1];

    /// <summary>Whether the connection is made and the session subscribed to.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>Called when the connection is made (true) or lost (false).</summary>
    public event Action<bool> ConnectionChanged;

    /// <summary>Called when the gateway reports a change of this session's settings, such as its model.</summary>
    public event Action SettingsChanged;

    /// <summary>Called when the agent reports who the user is: their name, and whether they consent to their voice being remembered.</summary>
    public event Action<string, bool> UserReported;

    /// <summary>
    /// Called when the agent reports its emotion with <c>report_emotion</c> (#247): one of the nine categories (lower case) and
    /// its intensity from 0 to 1. Read from the earliest frame that carries the arguments, the start of the tool call, so
    /// it comes before the reply's first sentence; a call that is not valid, or acted on already, is ignored.
    /// </summary>
    public event Action<string, float> EmotionReported;

    /// <summary>
    /// Called when the agent plays a head gesture with its tool <c>gesture</c> (#7): the name of the head gesture. Read from the start of
    /// the tool call, like the emotion report; a call without a name, or acted on already, is ignored. Whether the name is a
    /// head gesture is for the one that plays it to say.
    /// </summary>
    public event Action<string> GestureRequested;

    /// <summary>
    /// Called when the agent reports a lesson with <c>report_lesson</c> (#351, ADR 0028): "start" with the language (English,
    /// French, German, Chinese or Japanese) and the CEFR level (A1 to C2), or "end" with both null. Read from the start of the
    /// tool call, like the emotion report; a call with another state, language or level, or acted on already, is ignored.
    /// </summary>
    public event Action<string, string, string> LessonReported;

    /// <summary>
    /// Called once per <c>look</c> call of this session when its tool item starts (#293, ADR 0025): the tool call's id,
    /// under which the picture is posted back. The item start reaches every client subscribed to the session, unlike the
    /// <c>stream: "tool"</c> start, which carries the arguments but goes only to the run's starter.
    /// </summary>
    public event Action<string> LookRequested;

    /// <summary>Called when a workspace tool (<c>open_workspace_item</c>, <c>update_workspace_item</c>, or <c>close_workspace_item</c>) completes successfully (#217, ADR 0021).</summary>
    public event Action WorkspaceChanged;

    /// <summary>Called when <c>exec</c> completes successfully so open workspace items can be reconciled against read-pruning (#217, ADR 0021).</summary>
    public event Action WorkspaceFilesChanged;

    /// <summary>Called when <c>scroll_workspace_item</c> is invoked by the agent (#310, ADR 0021).</summary>
    public event Action<string, string, float> WorkspaceItemScrollRequested;

    /// <summary>Called when <c>get_workspace_item_scroll</c> is invoked by the agent (#310, ADR 0021).</summary>
    public event Action<string, string> WorkspaceItemScrollQueried;

    /// <summary>Starts to connect, from the next frame on, and keeps the connection until <see cref="Stop"/>.</summary>
    public void Start()
    {
        if (cancel != null)
            return;
        cancel = new CancellationTokenSource();
        connecting = new TaskCompletionSource<bool>();
        Connect(cancel.Token);
    }

    /// <summary>Closes the connection and stops making it again.</summary>
    public void Stop()
    {
        cancel?.Cancel();
        cancel = null;
        socket?.Abort();
        Lost();
        connecting?.TrySetResult(false);
        connecting = null;
    }

    public AgentReply Send(string message)
    {
        var reply = new AgentReply();
        Send(reply, message);
        return reply;
    }

    async void Send(AgentReply reply, string message)
    {
        // The run gets the id of the message, so its events can be told from those of other runs; they come only
        // after it has been sent.
        var run = Guid.NewGuid().ToString("N");
        try
        {
            await Connected();
            runs[run] = new Run(reply) { CameraOn = (string)Cue.Split(message).cue?["camera"] == "on" };
            await Request("chat.send", new JObject { ["sessionKey"] = SessionKey, ["message"] = message, ["idempotencyKey"] = run });
        }
        catch (Exception e)
        {
            runs.Remove(run);
            reply.Fail(e.Message);
        }
    }

    /// <summary>
    /// Posts the JPEG of a look back to the gateway plugin under the tool call's id, with the gateway token; null posts
    /// that there is no picture instead (#293, ADR 0025). The plugin route answers 200, 400, 413 or 415; anything but
    /// success throws.
    /// </summary>
    public async Awaitable PostLookAsync(string toolCallId, byte[] jpeg)
    {
        if (string.IsNullOrEmpty(toolCallId))
            throw new ArgumentException("A look needs the tool call's id.", nameof(toolCallId));
        var endpoint = WorkspaceHttpClient.NormalizeBaseUrl(url()) + "/xrclaw/look/" + Uri.EscapeDataString(toolCallId);
        var body = jpeg != null ? jpeg : Encoding.UTF8.GetBytes("{\"state\":\"off\"}");
        using var request = new UnityWebRequest(endpoint, "POST")
        {
            uploadHandler = new UploadHandlerRaw(body) { contentType = jpeg != null ? "image/jpeg" : "application/json" },
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = PostLookTimeoutSeconds,
        };
        XrClawTlsTrust.AttachCertificateHandler(request);
        var value = token();
        if (!string.IsNullOrEmpty(value))
            request.SetRequestHeader("Authorization", "Bearer " + value);
        await request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"POST /xrclaw/look/{toolCallId} failed ({request.responseCode}): {request.error}");
    }

    /// <summary>
    /// The last <paramref name="count"/> messages of the agent session that have text, oldest first, with the role
    /// "user" or "assistant". The gateway may shorten long messages. A user message comes with the speaker named by its
    /// cue ("Anna" for <c>Anna</c> and <c>Anna?</c>; null without one), and without its cue line, which was never
    /// shown; a message without a transcript, as at the start of the application, is skipped. The speaker of a reply
    /// is null.
    /// </summary>
    public async Awaitable<List<(string role, string speaker, string text)>> LastMessagesAsync(int count)
    {
        await Connected();
        var history = await Request("chat.history", new JObject { ["sessionKey"] = SessionKey, ["limit"] = HistoryLimit });
        var messages = new List<(string role, string speaker, string text)>();
        foreach (var entry in history["messages"] as JArray ?? new JArray())
        {
            var role = (string)entry["role"];
            if (role != "user" && role != "assistant")
                continue;
            var text = TextOf(entry);
            if (text == null)
                continue;
            string speaker = null;
            if (role == "user")
            {
                var (cue, transcript) = Cue.Split(text);
                speaker = Cue.SpeakerOf(cue);
                text = transcript;
            }
            if (!string.IsNullOrWhiteSpace(text))
                messages.Add((role, speaker, text.Trim()));
        }
        messages.RemoveRange(0, Math.Max(0, messages.Count - count));
        return messages;
    }

    // The text of a message, whose content is a text, or a list of parts of which some are text and others tool calls.
    static string TextOf(JToken message)
    {
        var content = message?["content"];
        return content is JArray parts
            ? string.Concat(parts.Where(p => (string)p["type"] == "text").Select(p => (string)p["text"]))
            : (string)content;
    }

    // Returns once connected; throws if the connection is not made.
    async Task Connected()
    {
        if (IsConnected)
            return;
        if (connecting == null || !await connecting.Task)
            throw new Exception("Not connected to the agent session on the OpenClaw Server.");
    }

    // Sends a request and returns the payload of its response; throws if it fails.
    async Task<JObject> Request(string method, JObject parameters)
    {
        var ws = socket ?? throw new Exception(ConnectionLost);
        var id = "r" + ++lastRequest;
        var result = new TaskCompletionSource<JObject>();
        requests[id] = (method, result);
        LogRequest(id, method, parameters);
        await SendFrame(ws, id, method, parameters);
        return await result.Task;
    }

    static bool IsSettingsMethod(string method) => method.StartsWith("sessions.") || method.StartsWith("config.") || method == "models.list";

    // The settings requests go to the log with the session key, model and level only: never the token or the config.
    static void LogRequest(string id, string method, JObject parameters)
    {
        if (!AppLog.LogEnabled || !IsSettingsMethod(method))
            return;
        var details = new[] { "key", "model", "thinkingLevel" }
            .Where(name => parameters.ContainsKey(name))
            .Select(name => $"{name} {parameters[name]?.ToString() ?? "null"}");
        AppLog.Log($"OpenClaw: request {id} {method} {string.Join(", ", details)}");
    }

    static string ModelName(string provider, string model) => string.IsNullOrEmpty(provider) ? model : provider + "/" + model;

    // models.list names the models the gateway can use, in its own order; the provider-config view adds the declared inputs.
    public async Task<IReadOnlyList<OfferedModel>> ListModelsAsync() =>
        ((await Request("models.list", new JObject { ["view"] = "provider-config" }))["models"] as JArray ?? new JArray())
            .Select(m => new OfferedModel(ModelName((string)m["provider"], (string)m["id"]), InputsOf(m["input"]))).ToList();

    static ModelInputs InputsOf(JToken input)
    {
        var inputs = ModelInputs.None;
        foreach (var entry in input as JArray ?? new JArray())
        {
            if ((string)entry == "image")
                inputs |= ModelInputs.Image;
            else if ((string)entry == "video")
                inputs |= ModelInputs.Video;
        }
        return inputs;
    }

    public async Task<SessionSettings> DescribeAsync()
    {
        var session = (await Request("sessions.describe", new JObject { ["key"] = SessionKey }))["session"] as JObject
            ?? throw new Exception("sessions.describe returned no session.");
        var model = ModelName((string)session["modelProvider"], (string)session["model"]);
        var (config, _) = await ReadConfig();
        return new SessionSettings
        {
            Model = model,
            ThinkingLevel = ThinkingConfig.Resolve(config, Agent, model, (string)session["thinkingLevel"]),
            ThinkingLevels = (session["thinkingLevels"] as JArray ?? new JArray())
                .Select(l => new ThinkingOption((string)l["id"], (string)l["label"] ?? (string)l["id"])).ToList(),
        };
    }

    // The choice stays on the agent session, for every client; a model that cannot be reached makes its runs fail.
    public async Task SetModelAsync(string model) =>
        await Request("sessions.patch", new JObject { ["key"] = SessionKey, ["model"] = model });

    // config.patch returns once the gateway has applied the change.
    public async Task SetThinkingAsync(string model, string level)
    {
        var (_, hash) = await ReadConfig();
        AppLog.Log($"OpenClaw: config.patch of the thinking level '{level}' for {model} of agent {Agent}");
        await Request("config.patch", new JObject
        {
            ["raw"] = ThinkingConfig.Patch(Agent, model, level).ToString(Newtonsoft.Json.Formatting.None),
            ["baseHash"] = hash,
        });
        await Request("sessions.patch", new JObject { ["key"] = SessionKey, ["thinkingLevel"] = null });
    }

    async Task<(JObject config, string hash)> ReadConfig()
    {
        var result = await Request("config.get", new JObject());
        return (result["config"] as JObject ?? new JObject(), (string)result["hash"]);
    }

    async void Connect(CancellationToken stop)
    {
        // The first connect waits a frame, so the gateway's address can still be set, as by a test.
        await Awaitable.NextFrameAsync();
        while (!stop.IsCancellationRequested)
        {
            connecting ??= new TaskCompletionSource<bool>();
            try
            {
                await Listen(stop);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                if (!warned)
                    AppLog.Warn("OpenClaw: not connected to the agent session: " + e.Message);
                warned = true;
            }
            catch (Exception)
            {
                // stopped
            }
            Lost();
            connecting?.TrySetResult(false);
            connecting = null;
            if (stop.IsCancellationRequested)
                return;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(ReconnectSeconds), stop);
            }
            catch (TaskCanceledException)
            {
                return;
            }
        }
    }

    // Connects, subscribes and handles the frames until the connection closes.
    async Task Listen(CancellationToken stop)
    {
        using var ws = await XrClawTlsTrust.ConnectWebSocketAsync(new Uri(url()), stop);
        var buffer = new byte[16384];
        var message = new List<byte>();
        while (ws.State == WebSocketState.Open)
        {
            var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), stop);
            if (result.MessageType == WebSocketMessageType.Close)
                throw new Exception("the OpenClaw Server closed the connection: " + result.CloseStatusDescription);
            message.AddRange(new ArraySegment<byte>(buffer, 0, result.Count));
            if (!result.EndOfMessage)
                continue;
            var frame = JObject.Parse(Encoding.UTF8.GetString(message.ToArray()));
            message.Clear();
            switch ((string)frame["type"])
            {
                case "event" when (string)frame["event"] == "connect.challenge":
                    await SendFrame(ws, "connect", "connect", new JObject
                    {
                        ["minProtocol"] = 4,
                        ["maxProtocol"] = 4,
                        ["client"] = new JObject { ["id"] = "gateway-client", ["version"] = Application.version, ["platform"] = "unity", ["mode"] = "backend" },
                        ["role"] = "operator",
                        ["scopes"] = new JArray("operator.read", "operator.write", "operator.admin"),
                        // Assistant text comes in the chat events only.
                        ["caps"] = new JArray("tool-events", "chat-only-assistant-text"),
                        ["auth"] = new JObject { ["token"] = token() },
                    });
                    break;
                case "res" when (string)frame["id"] == "connect":
                    if (!(bool)frame["ok"])
                        throw new Exception("connect failed: " + frame["error"]);
                    await SendFrame(ws, "subscribe", "sessions.messages.subscribe", new JObject { ["key"] = SessionKey });
                    break;
                case "res" when (string)frame["id"] == "subscribe":
                    if (!(bool)frame["ok"])
                        throw new Exception("subscribe failed: " + frame["error"]);
                    socket = ws;
                    IsConnected = true;
                    AppLog.Log("OpenClaw: agent session connected");
                    warned = false;
                    connecting?.TrySetResult(true);
                    connecting = null;
                    ConnectionChanged?.Invoke(true);
                    // sessions.changed tells when another client changes the session's model or thinking level.
                    await SendFrame(ws, "subscribe-sessions", "sessions.subscribe", new JObject());
                    break;
                case "res" when (string)frame["id"] == "subscribe-sessions":
                    if (!(bool)frame["ok"])
                        AppLog.Warn("OpenClaw: changes of the session by other clients are not reported: " + frame["error"]);
                    break;
                case "res":
                    Respond(frame);
                    break;
                case "event":
                    Handle(frame);
                    break;
            }
        }
    }

    async Task SendFrame(WebSocket ws, string id, string method, JObject parameters)
    {
        var frame = new JObject { ["type"] = "req", ["id"] = id, ["method"] = method, ["params"] = parameters };
        var bytes = Encoding.UTF8.GetBytes(frame.ToString(Newtonsoft.Json.Formatting.None));
        await sending.WaitAsync();
        try
        {
            await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        finally
        {
            sending.Release();
        }
    }

    void Respond(JObject frame)
    {
        var id = (string)frame["id"];
        if (id == null || !requests.Remove(id, out var request))
            return;
        if (IsSettingsMethod(request.method))
            AppLog.Log($"OpenClaw: reply {id} {request.method} " + ((bool)frame["ok"] ? "ok" : "failed: " + (frame.SelectToken("error.message") ?? frame["error"])));
        if ((bool)frame["ok"])
            request.result.TrySetResult(frame["payload"] as JObject ?? new JObject());
        else
            request.result.TrySetException(new Exception($"{request.method} failed: {(string)frame.SelectToken("error.message") ?? frame["error"]?.ToString()}"));
    }

    // The requests and replies that wait for the connection fail with it.
    void Lost()
    {
        socket = null;
        AppLog.Log($"OpenClaw: {ConnectionLost} {requests.Count} requests and {runs.Count} runs fail");
        foreach (var (_, result) in requests.Values.ToArray())
            result.TrySetException(new Exception(ConnectionLost));
        requests.Clear();
        foreach (var run in runs.Values.ToArray())
            run.Reply.Fail(ConnectionLost);
        runs.Clear();
        if (!IsConnected)
            return;
        IsConnected = false;
        AppLog.Log("OpenClaw: agent session disconnected");
        ConnectionChanged?.Invoke(false);
    }

    // Acts on an event frame of the session.
    void Handle(JObject frame)
    {
        if ((string)frame["event"] == "sessions.changed")
        {
            if ((string)frame.SelectToken("payload.session.key") == SessionKey)
                SettingsChanged?.Invoke();
            return;
        }
        if (!(frame["payload"] is JObject payload) || (string)payload["sessionKey"] != SessionKey)
            return;
        var runId = (string)payload["runId"] ?? "";
        runs.TryGetValue(runId, out var run);
        switch ((string)frame["event"])
        {
            case "chat" when run != null:
                OnChat(run, payload);
                if (run.Reply.IsOver)
                    runs.Remove(runId);
                break;
            case "agent" when run != null && (string)payload["stream"] == "lifecycle" && (string)payload.SelectToken("data.phase") == "start":
                run.Tools.Clear();
                run.Reply.Start();
                break;
            case "agent" when (string)payload["stream"] == "item" && (string)payload.SelectToken("data.kind") == "tool":
                OnToolItem(run, payload["data"] as JObject);
                break;
            case "agent" when (string)payload["stream"] == "tool" && (string)payload.SelectToken("data.phase") == "start":
                OnToolStart((string)payload.SelectToken("data.name"), (string)payload.SelectToken("data.toolCallId"), payload.SelectToken("data.args") as JObject);
                break;
            case "session.message":
                if (payload["message"] is JObject sessionMessage)
                    OnSessionMessage(sessionMessage);
                break;
        }
    }

    void OnToolItem(Run run, JObject data)
    {
        if (data == null)
            return;

        var phase = (string)data["phase"];
        var name = (string)data["name"];

        if (run != null)
        {
            var item = (string)data["itemId"];
            if (phase == "start")
                run.StartTool(item, name);
            else if (phase == "end")
                run.EndTool(item);
            run.Reply.DoActivity(run.CameraOn && run.Tools.Values.Contains(Look) ? AgentActivity.Looking
                : run.Tools.Values.Any(t => OutsideTools.Contains(t)) ? AgentActivity.LookingUp
                : run.Tools.Values.Any(t => !CatalogTools.Contains(t)) ? AgentActivity.Remembering
                : AgentActivity.Thinking);
        }

        if (phase == "start" && name == Look)
        {
            var toolCallId = ((string)data["toolCallId"] ?? (string)data["itemId"])?.Trim();
            if (!string.IsNullOrEmpty(toolCallId) && looks.Add(toolCallId))
                LookRequested?.Invoke(toolCallId);
        }

        if (phase != "end" || (string)data["status"] != "completed")
            return;

        var dedupId = ((string)data["toolCallId"] ?? (string)data["itemId"])?.Trim();
        if (string.IsNullOrEmpty(dedupId))
            return;

        if (name == OpenWorkspaceItem || name == UpdateWorkspaceItem || name == CloseWorkspaceItem)
        {
            if (workspaceSignals.Add(dedupId))
                WorkspaceChanged?.Invoke();
        }
        else if (name == "exec")
        {
            if (workspaceSignals.Add(dedupId))
                WorkspaceFilesChanged?.Invoke();
        }
    }

    // Reads report_user signals from session.message events.
    void OnSessionMessage(JObject message)
    {
        // A call through the tool catalog comes once more as a message of its own, with the tool's name.
        if (!(message["content"] is JArray content))
            return;
        foreach (var call in content.OfType<JObject>().Where(c => (string)c["type"] == "toolCall"))
        {
            var name = (string)call["name"];
            if (name == ReportUser)
            {
                var userName = ((string)call.SelectToken("arguments.name"))?.Trim();
                var consent = call.SelectToken("arguments.consent");
                if (string.IsNullOrEmpty(userName) || consent?.Type != JTokenType.Boolean || !reports.Add((string)call["id"] ?? userName))
                    continue;
                UserReported?.Invoke(userName, (bool)consent);
            }
            else
            {
                OnToolStart(name, (string)call["id"], call["arguments"] as JObject);
            }
        }
    }

    void OnToolStart(string name, string callId, JObject args)
    {
        if (name == ReportEmotion)
            OnEmotionCall(callId, args);
        else if (name == Gesture)
            OnGestureCall(callId, args);
        else if (name == ReportLesson)
            OnLessonCall(callId, args);
        else if (name == ScrollWorkspaceItem)
            OnScrollCall(callId, args);
        else if (name == GetWorkspaceItemScroll)
            OnScrollQueryCall(callId, args);
    }

    void OnScrollCall(string callId, JObject args)
    {
        var itemId = ((string)args?["id"])?.Trim();
        var direction = ((string)args?["direction"])?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(itemId) || !ScrollDirections.Contains(direction))
            return;

        var pages = DefaultScrollPages;
        var pagesToken = args?["pages"];
        if (pagesToken != null && pagesToken.Type != JTokenType.Null)
        {
            if (pagesToken.Type != JTokenType.Float && pagesToken.Type != JTokenType.Integer)
                return;
            pages = (float)pagesToken;
            if ((direction == "up" || direction == "down") && (float.IsNaN(pages) || float.IsInfinity(pages) || pages <= 0f))
                return;
        }

        var dedupId = callId?.Trim();
        if (!string.IsNullOrEmpty(dedupId) && !scrollRequests.Add(dedupId))
            return;

        WorkspaceItemScrollRequested?.Invoke(itemId, direction, pages);
    }

    void OnScrollQueryCall(string callId, JObject args)
    {
        var dedupId = callId?.Trim();
        var itemId = ((string)args?["id"])?.Trim();
        if (string.IsNullOrEmpty(dedupId) || string.IsNullOrEmpty(itemId) || !scrollQueries.Add(dedupId))
            return;

        WorkspaceItemScrollQueried?.Invoke(dedupId, itemId);
    }

    // The agent's report_lesson call: both the tool event and the session message carry it, and the first one counts.
    void OnLessonCall(string id, JObject args)
    {
        var state = ((string)args?["state"])?.Trim();
        var language = ((string)args?["language"])?.Trim();
        var level = ((string)args?["level"])?.Trim();
        if (state == "end")
            language = level = null;
        else if (state != "start" || !LessonLanguages.Contains(language) || !LessonLevels.Contains(level))
            return;
        if (!lessonCalls.Add(id ?? $"{state}:{language}:{level}"))
            return;
        LessonReported?.Invoke(state, language, level);
    }

    // The agent's head gesture call: both the tool event and the session message carry it, and the first one counts.
    void OnGestureCall(string id, JObject args)
    {
        var gestureName = ((string)args?["name"])?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(gestureName) || !gestureCalls.Add(id ?? gestureName))
            return;
        GestureRequested?.Invoke(gestureName);
    }

    // The agent's report_emotion call: both the tool event and the session message carry it, and the first one counts.
    void OnEmotionCall(string id, JObject args)
    {
        var category = ((string)args?["category"])?.Trim().ToLowerInvariant();
        var intensity = args?["intensity"];
        if (!EmotionCategories.Contains(category) || intensity == null || (intensity.Type != JTokenType.Float && intensity.Type != JTokenType.Integer))
            return;
        var value = (float)intensity;
        if (!(value >= 0 && value <= 1) || !emotionReports.Add(id ?? $"{category}:{value}"))
            return;
        EmotionReported?.Invoke(category, value);
    }

    // A delta appends deltaText, unless it comes with the whole message so far (the first one of a run does) or
    // replaces the text; the run ends with the final message, an error or an abort. Across tool continuation,
    // earlier messages of the run stay in the reply (#171).
    void OnChat(Run run, JObject payload)
    {
        var reply = run.Reply;
        var message = payload["message"] as JObject;
        var messageId = (string)message?["id"];
        var messageText = message != null ? TextOf(message) : null;
        var deltaText = (string)payload["deltaText"];
        var replace = (bool?)payload["replace"] == true;

        switch ((string)payload["state"])
        {
            case "delta":
                reply.Write(run.OnDelta(messageId, messageText, deltaText, replace));
                break;
            case "final":
                reply.Finish(run.OnFinal(messageText));
                break;
            case "error":
                reply.Fail((string)payload["errorMessage"] ?? "The agent's run failed.");
                break;
            case "aborted":
                if (message != null)
                    reply.Write(run.OnFinal(messageText));
                reply.Abort("The agent's run was aborted.");
                break;
        }
    }
}
