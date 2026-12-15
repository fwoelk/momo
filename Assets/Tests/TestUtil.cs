using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

static class TestUtil
{
    public const string TokenEnvVar = "OPENCLAW_GATEWAY_TOKEN";

    /// <summary>The models a fake gateway offers: each name with the inputs it declares, else text only.</summary>
    public static IReadOnlyList<OfferedModel> OfferedModels(IEnumerable<string> names, IReadOnlyDictionary<string, ModelInputs> inputs) =>
        names.Select(name => new OfferedModel(name, inputs.TryGetValue(name, out var declared) ? declared : ModelInputs.None)).ToList();

    /// <summary>The input names that <c>models.list</c> carries for <paramref name="inputs"/>.</summary>
    public static string[] InputNames(ModelInputs inputs)
    {
        var names = new List<string> { "text" };
        if ((inputs & ModelInputs.Image) != 0)
            names.Add("image");
        if ((inputs & ModelInputs.Video) != 0)
            names.Add("video");
        return names.ToArray();
    }

    /// <summary>Sets a private [SerializeField] the way the Inspector would.</summary>
    public static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    public static async Task WaitUntil(Func<bool> condition, float timeoutSeconds = 5)
    {
        var end = Time.realtimeSinceStartup + timeoutSeconds;
        while (!condition())
        {
            if (Time.realtimeSinceStartup > end)
                Assert.Fail("Timed out waiting for condition.");
            await Awaitable.NextFrameAsync();
        }
    }

    /// <summary>Sends an event to an element, as the panel does.</summary>
    public static void Send<T>(VisualElement element) where T : EventBase<T>, new()
    {
        using var e = EventBase<T>.GetPooled();
        e.target = element;
        element.SendEvent(e);
    }

    /// <summary>Points at an element until its hint shows: the pointer enters, and the hint delay passes (#270).</summary>
    public static void PointAt(VisualElement element)
    {
        Send<PointerEnterEvent>(element);
        var clock = PanelHint.Clock;
        PanelHint.Clock = () => clock() + PanelHint.Delay;
        PanelHint.Tick();
        PanelHint.Clock = clock;
    }

    /// <summary>
    /// The messages of the agent session as chat.history returns them, recorded from the gateway: a user message with a
    /// text as content, an assistant entry that only calls a tool, the entry of that tool call, and the reply as a list
    /// of parts.
    /// </summary>
    public const string SessionHistory = @"[
        {""role"":""user"",""content"":""Earlier question""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Earlier answer""}]},
        {""role"":""user"",""content"":""What time is it?"",""timestamp"":1791932728527},
        {""role"":""assistant"",""content"":[{""type"":""toolCall"",""id"":""c1"",""name"":""clock"",""arguments"":{}}],""stopReason"":""toolUse""},
        {""role"":""custom"",""customType"":""openclaw.nested-tool.v1"",""content"":[{""type"":""toolCall"",""name"":""clock""},{""toolName"":""clock"",""content"":[{""type"":""text"",""text"":""12:00""}]}]},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""It is ""},{""type"":""text"",""text"":""noon.
""}]}
        ]";

    /// <summary>The messages of chat.history after an opening at the start and one after a long silence.</summary>
    public const string SessionHistoryWithConversationStarts = @"[
        {""role"":""user"",""content"":""cue: {\""conversation_start\"":\""app started\""}\n""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Hello, who's there?""}]},
        {""role"":""user"",""content"":""cue: {\""conversation_start\"":\""after 3 h\""}\nHi Momo""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Welcome back!""}]}
        ]";

    /// <summary>The messages of chat.history after an introduction, with the cues of the speakers.</summary>
    public const string SessionHistoryWithCues = @"[
        {""role"":""user"",""content"":""cue: {\""speaker\"":\""unknown voice\""}\nHi, I'm Anna.""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Nice to meet you, Anna!""},{""type"":""toolCall"",""id"":""c1"",""name"":""report_user"",""arguments"":{""name"":""Anna"",""consent"":true}}]},
        {""role"":""user"",""content"":""cue: {\""speaker\"":\""Anna\"",\""conversation_start\"":\""after 3 h\""}\nHello again""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Hi Anna!""}]},
        {""role"":""user"",""content"":""cue: {\""speaker\"":\""Anna?\""}\nStill me""},
        {""role"":""user"",""content"":""cue: {\""speaker\"":\""guest\""}\nHi""},
        {""role"":""user"",""content"":""cue: {}\nTyped""}
        ]";

    /// <summary>The messages of chat.history from before cues existed, with the prefixes of the speakers.</summary>
    public const string SessionHistoryWithPrefixes = @"[
        {""role"":""user"",""content"":""[unknown voice] Hi, I'm Anna.""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Nice to meet you, Anna!\n[user: Anna, consent: yes]""}]},
        {""role"":""user"",""content"":""[Anna] [conversation start: after 3 h] Hello again""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Hi Anna!""}]},
        {""role"":""user"",""content"":""[Anna?] Still me""},
        {""role"":""user"",""content"":""[guest] Hi""}
        ]";

    /// <summary>
    /// The messages of chat.history after a web search: the holding remark is the text of the entry that
    /// calls the tool.
    /// </summary>
    public const string SessionHistoryWithHoldingRemark = @"[
        {""role"":""user"",""content"":""cue: {\""speaker\"":\""Anna\""}\nWeather in Kiel?""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""Let me look that up.""},{""type"":""toolCall"",""id"":""c1"",""name"":""web_search"",""arguments"":{}}],""stopReason"":""toolUse""},
        {""role"":""assistant"",""content"":[{""type"":""text"",""text"":""It is sunny.""}]}
        ]";

    // The gateway's WebSocket events of the agent session, shaped as recorded from it (ADR 0014).
    const string Session = "\"sessionKey\":\"agent:xrclaw:openai-user:xrclaw\",\"agentId\":\"xrclaw\"";

    /// <summary>A lifecycle event of a run: phase "start", "end" or "error".</summary>
    public static string RunEvent(string phase, string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":\"" + runId + "\"," + Session +
        ",\"stream\":\"lifecycle\",\"data\":{\"phase\":\"" + phase + "\"}}}";

    /// <summary>The start or end of a tool of the agent: phase "start" or "end".</summary>
    public static string ToolEvent(string phase, string tool, string itemId = null, string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":\"" + runId + "\",\"stream\":\"item\",\"data\":{\"itemId\":\"tool:"
        + (itemId ?? tool) + "\",\"name\":\"" + tool + "\",\"kind\":\"tool\",\"phase\":\"" + phase + "\"}," + Session + "}}";

    /// <summary>
    /// The start or end of the agent's tool item for a look (#293, ADR 0025): the tool call's id arrives with it, under
    /// which the headset posts the picture back. <c>phase</c> is "start" or "end".
    /// </summary>
    public static string LookItemEvent(string phase, string toolCallId = "call_look_1", string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":" + Json(runId) +
        ",\"stream\":\"item\",\"data\":{\"itemId\":" + Json("tool:" + toolCallId) +
        ",\"toolCallId\":" + Json(toolCallId) + ",\"name\":\"look\",\"kind\":\"tool\",\"phase\":" + Json(phase) +
        "}," + Session + "}}";

    /// <summary>
    /// The start of a tool call on the <c>stream: "tool"</c> channel, which carries the arguments but goes only to the
    /// client that started the run; a look must not be taken from it (#293, ADR 0025).
    /// </summary>
    public static string ToolStreamStartEvent(string tool, string toolCallId = "call_tool_1", string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":" + Json(runId) +
        ",\"stream\":\"tool\",\"data\":{\"phase\":\"start\",\"name\":" + Json(tool) +
        ",\"toolCallId\":" + Json(toolCallId) + ",\"args\":{}}," + Session + "}}";

    /// <summary>The message of the agent session in which the agent calls report_user.</summary>
    public static string ReportUserEvent(string name, bool consent, string id = "call_1") =>
        "{\"type\":\"event\",\"event\":\"session.message\",\"payload\":{" + Session +
        ",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"toolCall\",\"id\":\"" + id +
        "\",\"name\":\"report_user\",\"arguments\":{\"name\":\"" + name + "\",\"consent\":" + (consent ? "true" : "false") + "}}]}}}";

    /// <summary>The start of the agent's call of report_emotion: the earliest <c>agent</c> frame that carries its arguments (#247).</summary>
    public static string ReportEmotionToolEvent(string category, double intensity, string id = "call_e1", string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":\"" + runId + "\",\"stream\":\"tool\",\"data\":{\"phase\":\"start\"," +
        "\"name\":\"report_emotion\",\"toolCallId\":\"" + id + "\",\"args\":{\"category\":" + Json(category) + ",\"intensity\":" +
        intensity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}," + Session + "}}";

    /// <summary>The start of the agent's call of gesture (#7): the earliest <c>agent</c> frame that carries its arguments.</summary>
    public static string GestureToolEvent(string name, string id = "call_g1", string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":\"" + runId + "\",\"stream\":\"tool\",\"data\":{\"phase\":\"start\"," +
        "\"name\":\"gesture\",\"toolCallId\":\"" + id + "\",\"args\":{\"name\":" + Json(name) + "}}," + Session + "}}";

    /// <summary>The start of the agent's call of report_lesson (#351): <paramref name="args"/> is the JSON of its arguments.</summary>
    public static string ReportLessonToolEvent(string args, string id = "call_l1", string runId = "run_1") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":\"" + runId + "\",\"stream\":\"tool\",\"data\":{\"phase\":\"start\"," +
        "\"name\":\"report_lesson\",\"toolCallId\":\"" + id + "\",\"args\":" + args + "}," + Session + "}}";

    /// <summary>The message of the agent session in which the agent calls report_lesson (it comes after the tool event).</summary>
    public static string ReportLessonMessageEvent(string args, string id = "call_l1") =>
        "{\"type\":\"event\",\"event\":\"session.message\",\"payload\":{" + Session +
        ",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"toolCall\",\"id\":\"" + id +
        "\",\"name\":\"report_lesson\",\"arguments\":" + args + "}]}}}";

    /// <summary>The message of the agent session in which the agent calls gesture (it comes after the tool event).</summary>
    public static string GestureMessageEvent(string name, string id = "call_g1") =>
        "{\"type\":\"event\",\"event\":\"session.message\",\"payload\":{" + Session +
        ",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"toolCall\",\"id\":\"" + id +
        "\",\"name\":\"gesture\",\"arguments\":{\"name\":" + Json(name) + "}}]}}}";

    /// <summary>The message of the agent session in which the agent calls report_emotion (it comes after the tool event).</summary>
    public static string ReportEmotionMessageEvent(string category, double intensity, string id = "call_e1") =>
        "{\"type\":\"event\",\"event\":\"session.message\",\"payload\":{" + Session +
        ",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"toolCall\",\"id\":\"" + id +
        "\",\"name\":\"report_emotion\",\"arguments\":{\"category\":" + Json(category) + ",\"intensity\":" +
        intensity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}]}}}";

    /// <summary>
    /// An <c>agent</c> <c>stream: "item"</c> tool event as emitted by OpenClaw when a workspace tool or <c>exec</c>
    /// finishes (<c>phase: "end"</c>, <c>status: "completed"</c>, ADR 0021).
    /// </summary>
    public static string WorkspaceToolItemEvent(
        string toolName,
        string toolCallId = "call_ws_1",
        string status = "completed",
        string phase = "end",
        string runId = "run_external") =>
        "{\"type\":\"event\",\"event\":\"agent\",\"payload\":{\"runId\":" + Json(runId) +
        ",\"stream\":\"item\",\"data\":{\"itemId\":" + Json("tool:" + toolCallId) +
        ",\"toolCallId\":" + Json(toolCallId) +
        ",\"name\":" + Json(toolName) +
        ",\"kind\":\"tool\",\"phase\":" + Json(phase) +
        ",\"status\":" + Json(status) + "}," + Session + "}}";

    /// <summary>
    /// A delta of the reply in a run: <paramref name="text"/> is appended, or is the whole text so far with
    /// <paramref name="snapshot"/> (as in the first delta of a run) or <paramref name="replace"/>.
    /// </summary>
    public static string ChatDelta(string runId, string text, bool snapshot = false, bool replace = false) =>
        ChatEvent(runId, "\"state\":\"delta\",\"deltaText\":" + Json(text)
            + (snapshot ? ",\"message\":" + Message(text) : "") + (replace ? ",\"replace\":true" : ""));

    /// <summary>The end of a run with the whole reply.</summary>
    public static string ChatFinal(string runId, string text) =>
        ChatEvent(runId, "\"state\":\"final\",\"stopReason\":\"stop\",\"message\":" + Message(text));

    /// <summary>A run that failed.</summary>
    public static string ChatError(string runId, string message) =>
        ChatEvent(runId, "\"state\":\"error\",\"errorKind\":\"provider\",\"errorMessage\":" + Json(message));

    /// <summary>A run that was aborted, with the reply so far.</summary>
    public static string ChatAborted(string runId, string text) =>
        ChatEvent(runId, "\"state\":\"aborted\",\"message\":" + Message(text));

    static string ChatEvent(string runId, string fields) =>
        "{\"type\":\"event\",\"event\":\"chat\",\"payload\":{\"runId\":\"" + runId + "\"," + Session + ",\"seq\":1," + fields + "}}";

    static string Message(string text) => "{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" + Json(text) + "}]}";

    static string Json(string text) => Newtonsoft.Json.JsonConvert.ToString(text);
}
