using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// The agent session over the gateway's WebSocket (#49), against a fake gateway.
public class AgentSessionTests
{
    const string Key = "agent:xrclaw:openai-user:xrclaw";

    FakeGateway gateway;
    OpenClawAgentSession session;
    readonly List<string> raised = new List<string>();

    [SetUp]
    public void SetUp()
    {
        gateway = new FakeGateway();
        session = new OpenClawAgentSession(() => gateway.Url, Key, () => "test-token");
        raised.Clear();
        session.ConnectionChanged += connected => raised.Add(connected ? "connected" : "lost");
        session.UserReported += (name, consent) => raised.Add($"user {name} {consent}");
    }

    [TearDown]
    public void TearDown()
    {
        session.Stop();
        gateway.Dispose();
    }

    async Task Connect()
    {
        session.Start();
        await TestUtil.WaitUntil(() => session.IsConnected);
        raised.Clear();
    }

    List<string> Methods => gateway.Received.Select(f => (string)f["method"]).ToList();

    // Connection

    [Test]
    public async Task Start_ConnectsAsLocalBackendWithTheToken_AndSubscribesToTheSession()
    {
        session.Start();
        await TestUtil.WaitUntil(() => session.IsConnected);

        Assert.That(raised, Is.EqualTo(new[] { "connected" }));
        var connect = gateway.Received[0];
        Assert.That((string)connect["method"], Is.EqualTo("connect"));
        Assert.That((string)connect.SelectToken("params.auth.token"), Is.EqualTo("test-token"));
        Assert.That((string)connect.SelectToken("params.client.id"), Is.EqualTo("gateway-client"));
        Assert.That((string)connect.SelectToken("params.client.mode"), Is.EqualTo("backend"));
        Assert.That(connect.SelectToken("params.scopes").ToObject<string[]>(), Is.EqualTo(new[] { "operator.read", "operator.write", "operator.admin" }),
            "chat.send and sessions.patch need write, config.get and config.patch admin");
        Assert.That(connect.SelectToken("params.caps").ToObject<string[]>(), Is.EquivalentTo(new[] { "tool-events", "chat-only-assistant-text" }));
        Assert.That((string)gateway.Received[1]["method"], Is.EqualTo("sessions.messages.subscribe"));
        Assert.That((string)gateway.Received[1].SelectToken("params.key"), Is.EqualTo(Key));
    }

    [Test]
    public async Task Disconnect_IsReported_AndTheConnectionMadeAgain()
    {
        await Connect();

        gateway.Disconnect();
        await TestUtil.WaitUntil(() => !session.IsConnected);

        Assert.That(raised, Is.EqualTo(new[] { "lost" }));
        await TestUtil.WaitUntil(() => session.IsConnected, OpenClawAgentSession.ReconnectSeconds + 3);
        Assert.That(gateway.Connections, Is.EqualTo(2));
    }

    [Test]
    public async Task ConnectRefused_StaysDisconnected_WithOneWarning()
    {
        gateway.RefuseConnect = true;
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not connected to the agent session"));

        session.Start();
        await TestUtil.WaitUntil(() => gateway.Received.Count == 1);
        await Awaitable.WaitForSecondsAsync(0.2f);

        Assert.That(session.IsConnected, Is.False);
        Assert.That(raised, Is.Empty);
    }

    // Sending a message, and its reply

    [Test]
    public async Task Send_SendsTheMessageWithItsCueLine_ToTheSession_AsANewRun()
    {
        await Connect();

        session.Send(Cue.Message("Hello", "Anna"));
        session.Send(Cue.Message("Hello again", "Anna"));
        await TestUtil.WaitUntil(() => gateway.Messages.Count == 2);

        var sends = gateway.Received.Where(f => (string)f["method"] == "chat.send").ToList();
        Assert.That((string)sends[0].SelectToken("params.sessionKey"), Is.EqualTo(Key));
        Assert.That((string)sends[0].SelectToken("params.message"), Is.EqualTo("cue: {\"speaker\":\"Anna\",\"camera\":\"off\"}\nHello"));
        Assert.That((string)sends[0].SelectToken("params.idempotencyKey"), Is.Not.Empty);
        Assert.That((string)sends[1].SelectToken("params.idempotencyKey"), Is.Not.EqualTo((string)sends[0].SelectToken("params.idempotencyKey")));
        Assert.That(sends[0].SelectToken("params.suppressCommandInterpretation"), Is.Null, "it needs operator.admin");
    }

    [Test]
    public async Task Send_TheReplyStreamsIn_AndIsDoneWithTheFinalMessage()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;
        var seen = new List<string>();
        reply.Changed += () => seen.Add(reply.State + " " + reply.Text);

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ChatDelta(run, "Let me ", snapshot: true));
        gateway.Send(TestUtil.ChatDelta(run, "think."));
        gateway.Send(TestUtil.ChatDelta(run, "\n\nSunny."));
        gateway.Send(TestUtil.RunEvent("end", run));
        gateway.Send(TestUtil.ChatFinal(run, "Let me think.\n\nSunny."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(seen, Is.EqualTo(new[]
        {
            "Working ", "Working Let me ", "Working Let me think.", "Working Let me think.\n\nSunny.", "Done Let me think.\n\nSunny.",
        }));
    }

    // The text written before a tool is the holding remark: it arrives while the tool runs, not only with the final message.
    [Test]
    public async Task Send_AHoldingRemark_HasArrivedWhileTheToolRuns()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ChatDelta(run, "I'll check that online.", snapshot: true));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.LookingUp);

        Assert.That(reply.Text, Is.EqualTo("I'll check that online."));
        Assert.That(reply.IsOver, Is.False);
    }

    // #171: A reply across tool continuation preserves the holding remark and appends the answer.
    [Test]
    public async Task AcrossToolContinuation_PreservesHoldingRemarkAndAppendsAnswer()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ChatDelta(run, "I'll check that online.\n\n", snapshot: true));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.LookingUp);
        gateway.Send(TestUtil.ToolEvent("end", "web_search", runId: run));

        gateway.Send(TestUtil.ChatDelta(run, "Tomorrow is wet.", snapshot: true));
        await TestUtil.WaitUntil(() => reply.Text.Contains("Tomorrow is wet"));

        Assert.That(reply.Text, Is.EqualTo("I'll check that online.\n\nTomorrow is wet."));

        gateway.Send(TestUtil.ChatFinal(run, "Tomorrow is wet."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(reply.Text, Is.EqualTo("I'll check that online.\n\nTomorrow is wet."));
    }

    [Test]
    public async Task AcrossToolContinuationWithRawDeltas_PreservesHoldingRemarkAndAppendsAnswer()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ChatDelta(run, "I'll check online.\n\n", snapshot: true));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.LookingUp);
        gateway.Send(TestUtil.ToolEvent("end", "web_search", runId: run));

        // Post-tool continuation begins with raw streaming delta without a snapshot
        gateway.Send(TestUtil.ChatDelta(run, "Tomorrow is"));
        gateway.Send(TestUtil.ChatDelta(run, " raining."));
        await TestUtil.WaitUntil(() => reply.Text.Contains("raining"));

        Assert.That(reply.Text, Is.EqualTo("I'll check online.\n\nTomorrow is raining."));

        gateway.Send(TestUtil.ChatFinal(run, "Tomorrow is raining."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(reply.Text, Is.EqualTo("I'll check online.\n\nTomorrow is raining."));
    }

    [Test]
    public async Task AcrossToolContinuation_WithEmptyDeltaBeforeFinal_PreservesReply()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ChatDelta(run, "I'll check online.\n\n", snapshot: true));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.LookingUp);
        gateway.Send(TestUtil.ToolEvent("end", "web_search", runId: run));

        gateway.Send(TestUtil.ChatDelta(run, "Tomorrow is rainy."));
        await TestUtil.WaitUntil(() => reply.Text.Contains("Tomorrow is rainy."));
        Assert.That(reply.Text, Is.EqualTo("I'll check online.\n\nTomorrow is rainy."));

        // OpenClaw emits an empty replace delta before final
        gateway.Send(TestUtil.ChatDelta(run, "", replace: true));
        // Verify text did not collapse to holding remark
        Assert.That(reply.Text, Is.EqualTo("I'll check online.\n\nTomorrow is rainy."));

        gateway.Send(TestUtil.ChatFinal(run, "Tomorrow is rainy."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(reply.Text, Is.EqualTo("I'll check online.\n\nTomorrow is rainy."));
    }

    [Test]
    public async Task Send_TheActivityFollowsTheToolsOfItsRun()
    {
        await Connect();
        var reply = session.Send("Weather?");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;
        var seen = new List<AgentActivity>();
        reply.Changed += () => { if (seen.Count == 0 || seen[seen.Count - 1] != reply.Activity) seen.Add(reply.Activity); };

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.ToolEvent("start", "tool_search", runId: run));
        gateway.Send(TestUtil.ToolEvent("end", "tool_search", runId: run));
        gateway.Send(TestUtil.ToolEvent("start", "tool_call", runId: run));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", "nested", run));
        gateway.Send(TestUtil.ToolEvent("end", "web_search", "nested", run));
        gateway.Send(TestUtil.ToolEvent("end", "tool_call", runId: run));
        gateway.Send(TestUtil.ToolEvent("start", "write", runId: run));
        gateway.Send(TestUtil.ToolEvent("end", "write", runId: run));
        gateway.Send(TestUtil.ChatFinal(run, "Done."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(seen, Is.EqualTo(new[] { AgentActivity.Thinking, AgentActivity.LookingUp, AgentActivity.Thinking, AgentActivity.Remembering, AgentActivity.Thinking }),
            "searching and calling the tool catalog is thinking");
    }

    [Test]
    public async Task Send_TheEventsOfAnotherRun_LeaveTheReplyAlone()
    {
        await Connect();
        var reply = session.Send("Hello");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);

        gateway.Send(TestUtil.RunEvent("start", "other"));
        gateway.Send(TestUtil.ChatDelta("other", "Not for you", snapshot: true));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: "other"));
        gateway.Send(TestUtil.ChatFinal("other", "Not for you"));
        gateway.Send(TestUtil.ChatDelta(gateway.LastRun, "Hi!", snapshot: true));
        await TestUtil.WaitUntil(() => reply.Text.Length > 0);

        Assert.That(reply.Text, Is.EqualTo("Hi!"));
        Assert.That(reply.State, Is.EqualTo(ReplyState.Sending));
        Assert.That(reply.Activity, Is.EqualTo(AgentActivity.Thinking));
    }

    [Test]
    public async Task Send_AReplacingDelta_ReplacesTheText()
    {
        await Connect();
        var reply = session.Send("Hello");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.ChatDelta(run, "Hello there", snapshot: true));
        gateway.Send(TestUtil.ChatDelta(run, "Hi", replace: true));
        gateway.Send(TestUtil.ChatDelta(run, "!"));
        await TestUtil.WaitUntil(() => reply.Text == "Hi!");
    }

    [Test]
    public async Task Send_ARunThatFailsOrIsAborted_EndsTheReplySo()
    {
        await Connect();
        var failed = session.Send("Hello");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;
        gateway.Send(TestUtil.ChatDelta(run, "It is", snapshot: true));
        gateway.Send(TestUtil.ChatError(run, "The model is not reachable."));
        await TestUtil.WaitUntil(() => failed.IsOver);
        var aborted = session.Send("Again");
        await TestUtil.WaitUntil(() => gateway.LastRun != run);
        gateway.Send(TestUtil.ChatAborted(gateway.LastRun, "Partly"));
        await TestUtil.WaitUntil(() => aborted.IsOver);

        Assert.That((failed.State, failed.Text, failed.Error), Is.EqualTo((ReplyState.Failed, "It is", "The model is not reachable.")));
        Assert.That((aborted.State, aborted.Text), Is.EqualTo((ReplyState.Aborted, "Partly")));
    }

    [Test]
    public async Task Send_Refused_FailsTheReply()
    {
        gateway.RefuseChat = "missing scope: operator.write";
        await Connect();

        var reply = session.Send("Hello");
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(reply.State, Is.EqualTo(ReplyState.Failed));
        StringAssert.Contains("missing scope: operator.write", reply.Error);
    }

    [Test]
    public async Task Send_TheConnectionIsLost_FailsTheReply()
    {
        await Connect();
        var reply = session.Send("Hello");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        gateway.Send(TestUtil.ChatDelta(gateway.LastRun, "It is", snapshot: true));
        await TestUtil.WaitUntil(() => reply.Text.Length > 0);

        gateway.Disconnect();
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That((reply.State, reply.Text), Is.EqualTo((ReplyState.Failed, "It is")));
    }

    [Test]
    public async Task Send_WhileTheGatewayCannotBeReached_FailsAtOnce()
    {
        gateway.RefuseConnect = true;
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not connected to the agent session"));
        session.Start();
        await TestUtil.WaitUntil(() => gateway.Received.Count == 1);
        await Awaitable.WaitForSecondsAsync(0.2f);

        var reply = session.Send("Hello");
        await TestUtil.WaitUntil(() => reply.IsOver, 1);

        Assert.That(reply.State, Is.EqualTo(ReplyState.Failed));
    }

    // At the start of the application the opening is sent before the connection is made.
    [Test]
    public async Task Send_WhileConnecting_WaitsForTheConnection()
    {
        gateway.AutoReply = "Hello, who's there?";
        session.Start();

        var reply = session.Send(Cue.Message("", conversationStart: ConversationStart.AppStarted));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That((reply.State, reply.Text), Is.EqualTo((ReplyState.Done, "Hello, who's there?")));
    }

    // The last messages of the agent session

    [Test]
    public async Task LastMessages_AsksChatHistoryForTheSession()
    {
        session.Start();

        await session.LastMessagesAsync(2);

        var history = gateway.Received.Single(f => (string)f["method"] == "chat.history");
        Assert.That((string)history.SelectToken("params.sessionKey"), Is.EqualTo(Key));
    }

    [Test]
    public async Task LastMessages_AreTheLastMessagesWithTextOldestFirst()
    {
        gateway.History = TestUtil.SessionHistory;
        session.Start();

        var messages = await session.LastMessagesAsync(2);

        Assert.That(messages, Is.EqualTo(new[] { ("user", (string)null, "What time is it?"), ("assistant", null, "It is noon.") }));
        Assert.That(await session.LastMessagesAsync(10), Has.Count.EqualTo(4), "tool calls are no messages");
    }

    [Test]
    public async Task LastMessages_LeaveTheCueLinesOut_AndTheOpeningWithoutTranscript()
    {
        gateway.History = TestUtil.SessionHistoryWithConversationStarts;
        session.Start();

        var messages = await session.LastMessagesAsync(10);

        Assert.That(messages, Is.EqualTo(new[] { ("assistant", (string)null, "Hello, who's there?"), ("user", null, "Hi Momo"), ("assistant", null, "Welcome back!") }));
    }

    [Test]
    public async Task LastMessages_HaveTheSpeakersOfTheCues()
    {
        gateway.History = TestUtil.SessionHistoryWithCues;
        session.Start();

        var messages = await session.LastMessagesAsync(10);

        Assert.That(messages, Is.EqualTo(new[]
        {
            ("user", "unknown voice", "Hi, I'm Anna."),
            ("assistant", (string)null, "Nice to meet you, Anna!"),
            ("user", "Anna", "Hello again"),
            ("assistant", null, "Hi Anna!"),
            ("user", "Anna", "Still me"),
            ("user", "guest", "Hi"),
            ("user", null, "Typed"),
        }));
    }

    // Sessions from before cues existed have prefixes and markers: they are shown as they are.
    [Test]
    public async Task LastMessages_WithoutCueLine_AreAsTheyAre()
    {
        gateway.History = TestUtil.SessionHistoryWithPrefixes;
        session.Start();

        var messages = await session.LastMessagesAsync(2);

        Assert.That(messages, Is.EqualTo(new[] { ("user", (string)null, "[Anna?] Still me"), ("user", null, "[guest] Hi") }));
    }

    [Test]
    public async Task LastMessages_HaveTheHoldingRemarkBeforeAToolCall()
    {
        gateway.History = TestUtil.SessionHistoryWithHoldingRemark;
        session.Start();

        var messages = await session.LastMessagesAsync(10);

        Assert.That(messages, Is.EqualTo(new[]
        {
            ("user", "Anna", "Weather in Kiel?"),
            ("assistant", (string)null, "Let me look that up."),
            ("assistant", (string)null, "It is sunny."),
        }));
    }

    [Test]
    public async Task LastMessages_WhileTheGatewayCannotBeReached_Throw()
    {
        gateway.RefuseConnect = true;
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not connected to the agent session"));
        session.Start();

        Exception error = null;
        try
        {
            await session.LastMessagesAsync(2);
        }
        catch (Exception e)
        {
            error = e;
        }

        Assert.That(error, Is.Not.Null);
    }

    // The settings of the agent session (ISessionSettings)

    [Test]
    public async Task DescribeAsync_ReadsTheModelOfTheSession_AndItsThinkingLevel_ElseTheAgentsForTheModelFromTheConfig()
    {
        gateway.Session = Newtonsoft.Json.Linq.JObject.Parse("{\"modelProvider\":\"ollama\",\"model\":\"qwen3.8:27b\",\"thinkingLevel\":\"medium\"," +
            "\"thinkingDefault\":\"low\",\"thinkingLevels\":[{\"id\":\"off\",\"label\":\"off\"},{\"id\":\"max\",\"label\":\"Maximum\"}]}");
        gateway.Config = Newtonsoft.Json.Linq.JObject.Parse("{agents: {entries: {xrclaw: {models: {'ollama/qwen3.8:27b': {params: {thinking: 'max'}}}}}}}");
        await Connect();

        var settings = await session.DescribeAsync();

        Assert.That((string)gateway.Received.Single(f => (string)f["method"] == "sessions.describe").SelectToken("params.key"), Is.EqualTo(Key));
        Assert.That(settings.Model, Is.EqualTo("ollama/qwen3.8:27b"));
        Assert.That(settings.ThinkingLevel, Is.EqualTo("medium"), "the level stored on the session comes first");
        Assert.That(settings.ThinkingLevels.Select(l => (l.Id, l.Label)), Is.EqualTo(new[] { ("off", "off"), ("max", "Maximum") }));

        gateway.Session["thinkingLevel"] = null;
        Assert.That((await session.DescribeAsync()).ThinkingLevel, Is.EqualTo("max"), "else the configured level of the agent xrclaw");
    }

    [Test]
    public async Task SettingsChanged_IsRaised_WhenTheGatewayReportsAChangeOfTheSession_AndOnlyOfThatSession()
    {
        var changes = 0;
        session.SettingsChanged += () => changes++;
        await Connect();
        await TestUtil.WaitUntil(() => Methods.Contains("sessions.subscribe"));

        gateway.Send(SessionChanged("agent:xrclaw:openai-user:someone-else"));
        gateway.Send(SessionChanged(Key));
        await TestUtil.WaitUntil(() => changes > 0);
        await Awaitable.NextFrameAsync();

        Assert.That(changes, Is.EqualTo(1));
    }

    static string SessionChanged(string key) =>
        new Newtonsoft.Json.Linq.JObject
        {
            ["type"] = "event",
            ["event"] = "sessions.changed",
            ["payload"] = new Newtonsoft.Json.Linq.JObject { ["reason"] = "patch", ["session"] = new Newtonsoft.Json.Linq.JObject { ["key"] = key } },
        }.ToString(Newtonsoft.Json.Formatting.None);

    [Test]
    public async Task ListModelsAsync_ReturnsProviderAndIdAndDeclaredInputs_InTheGatewaysOrder()
    {
        gateway.ModelInputs["litellm/gwdg-qwen3.8-27b"] = ModelInputs.Image;
        gateway.ModelInputs["ollama/gpt-oss:120b"] = ModelInputs.Image | ModelInputs.Video;
        await Connect();

        var models = await session.ListModelsAsync();

        Assert.That(models.Select(m => m.Name),
            Is.EqualTo(new[] { "litellm/gwdg-deepseek-v4-flash", "litellm/gwdg-qwen3.8-27b", "ollama/gpt-oss:120b" }));
        Assert.That(models.Select(m => m.Inputs),
            Is.EqualTo(new[] { ModelInputs.None, ModelInputs.Image, ModelInputs.Image | ModelInputs.Video }));
        var request = gateway.Received.Last(f => (string)f["method"] == "models.list");
        Assert.That((string)request["params"]["view"], Is.EqualTo("provider-config"), "the view that carries the declared inputs");
    }

    [Test]
    public async Task SetModelAsync_PatchesOnlyTheModelOfTheSession()
    {
        await Connect();

        await session.SetModelAsync("litellm/gwdg-qwen3.8-27b");
        await session.SetModelAsync(null);

        var patches = gateway.Received.Where(f => (string)f["method"] == "sessions.patch").Select(f => (Newtonsoft.Json.Linq.JObject)f["params"]).ToList();
        Assert.That(patches.Select(p => (string)p["key"]), Is.All.EqualTo(Key));
        Assert.That(patches.Select(p => string.Join(",", p.Properties().Select(q => q.Name))), Is.All.EqualTo("key,model"));
        Assert.That(patches.Select(p => (string)p["model"]), Is.EqualTo(new[] { "litellm/gwdg-qwen3.8-27b", null }), "null: the agent's configured model");
    }

    [Test]
    public async Task SetThinkingAsync_WritesTheLevelIntoTheConfig_AndClearsTheSessionsOwnLevel_SoItApplies()
    {
        gateway.Session["thinkingLevel"] = "off";
        gateway.Config = Newtonsoft.Json.Linq.JObject.Parse("{agents: {entries: {xrclaw: {name: 'xrclaw'}}}}");
        await Connect();

        await session.SetThinkingAsync("ollama/qwen3.8:27b", "high");

        Assert.That(Methods.Where(m => m != "sessions.messages.subscribe" && m != "sessions.subscribe" && m != "connect"),
            Is.EqualTo(new[] { "config.get", "config.patch", "sessions.patch" }), "the patch is based on the config just read");
        Assert.That(ThinkingConfig.Resolve(gateway.Config, "xrclaw", "ollama/qwen3.8:27b"), Is.EqualTo("high"));
        Assert.That((string)gateway.Config.SelectToken("agents.entries.xrclaw.name"), Is.EqualTo("xrclaw"), "the rest is kept");
        Assert.That(gateway.Session["thinkingLevel"].Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.Null));
    }

    [Test]
    public async Task SettingsRequests_AreLogged_WithKeyModelAndLevelOnly_NeverTheTokenOrTheConfig()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        Application.logMessageReceived += Capture;
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
            gateway.Config = Newtonsoft.Json.Linq.JObject.Parse("{agents: {entries: {xrclaw: {name: 'secret-config'}}}}");
            await Connect();

            await session.SetModelAsync("litellm/gwdg-qwen3.8-27b");
            await session.SetThinkingAsync("ollama/qwen3.8:27b", "high");
            await session.DescribeAsync();
            session.Stop();

            Assert.That(lines, Has.Some.Contain("OpenClaw: agent session connected"));
            Assert.That(lines, Has.Some.Contain($"OpenClaw: request r1 sessions.patch key {Key}, model litellm/gwdg-qwen3.8-27b"));
            Assert.That(lines, Has.Some.Match(@"OpenClaw: reply r\d+ sessions\.patch ok"));
            Assert.That(lines, Has.Some.Contain("OpenClaw: config.patch of the thinking level 'high' for ollama/qwen3.8:27b of agent xrclaw"));
            Assert.That(lines, Has.Some.Contain($"sessions.describe key {Key}"));
            Assert.That(lines, Has.Some.Contain("OpenClaw: agent session disconnected"));
            Assert.That(lines, Has.Some.Match(@"OpenClaw: The connection to the agent session was lost\. \d+ requests and \d+ runs fail"));
            Assert.That(lines, Has.None.Contain("test-token"));
            Assert.That(lines, Has.None.Contain("secret-config"));
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }
    }

    [Test]
    public async Task Connect_LeavesTheSettingsOfTheSessionAlone()
    {
        await Connect();
        session.Send("Hello");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);

        Assert.That(Methods, Does.Not.Contain("sessions.patch"));
        Assert.That(Methods, Does.Not.Contain("config.patch"));
    }

    // The agent's signals

    [Test]
    public async Task ReportUser_IsReportedOnce()
    {
        await Connect();

        gateway.Send(TestUtil.ReportUserEvent("Anna", true));
        gateway.Send(TestUtil.ReportUserEvent("Anna", true));
        gateway.Send(TestUtil.ReportUserEvent("Max", false, "call_2"));
        await TestUtil.WaitUntil(() => raised.Count == 2);
        await Awaitable.NextFrameAsync();

        Assert.That(raised, Is.EqualTo(new[] { "user Anna True", "user Max False" }));
    }

    [Test]
    public async Task ReportUser_Malformed_OrOfAnotherSession_IsIgnored()
    {
        await Connect();

        gateway.Send(TestUtil.ReportUserEvent("", true));
        gateway.Send(TestUtil.ReportUserEvent("Anna", true).Replace("\"consent\":true", "\"consent\":\"yes\""));
        gateway.Send(TestUtil.ReportUserEvent("Anna", true).Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.ReportUserEvent("Anna", true).Replace("report_user", "other_tool"));
        gateway.Send(TestUtil.ReportUserEvent("Max", true, "call_2"));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "user Max True" }), "only the last one counts");
    }

    // Shared workspace tool-completion signals

    [Test]
    public async Task WorkspaceToolItem_CompletedOpenUpdateClose_RaisesWorkspaceChangedOncePerToolCallId_EvenWithoutLocalRun()
    {
        var changedCount = 0;
        var filesChangedCount = 0;
        session.WorkspaceChanged += () => changedCount++;
        session.WorkspaceFilesChanged += () => filesChangedCount++;
        await Connect();

        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_open_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_open_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("update_workspace_item", "call_upd_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("update_workspace_item", "call_upd_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("close_workspace_item", "call_cls_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("close_workspace_item", "call_cls_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("exec", "call_exec_1"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("exec", "call_exec_1"));

        await TestUtil.WaitUntil(() => changedCount == 3 && filesChangedCount == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(changedCount, Is.EqualTo(3));
        Assert.That(filesChangedCount, Is.EqualTo(1));
    }

    [Test]
    public async Task WorkspaceToolItem_FailedStartOrOtherSession_IsIgnored()
    {
        var changedCount = 0;
        var filesChangedCount = 0;
        session.WorkspaceChanged += () => changedCount++;
        session.WorkspaceFilesChanged += () => filesChangedCount++;
        await Connect();

        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_err", status: "error"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_start", status: "running", phase: "start"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_other_session").Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("list_workspace_items", "call_list"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("exec", "call_exec_err", status: "failed"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_good"));

        await TestUtil.WaitUntil(() => changedCount == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(changedCount, Is.EqualTo(1));
        Assert.That(filesChangedCount, Is.EqualTo(0));
    }

    // The component in the scene

    // The gateway keys the agent session on the user value; it never changes, so every start reuses the session.
    [Test]
    public async Task Client_FollowsTheSessionOfItsAgentAndUser()
    {
        var originalToken = Environment.GetEnvironmentVariable(TestUtil.TokenEnvVar);
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, "test-token");
        var originalConfig = XrClawConfig.Current;
        XrClawConfig.Current = new XrClawConfig();   // no environment in the settings file: the inspector's applies
        var go = new GameObject("OpenClawClient");
        go.SetActive(false);
        try
        {
            var client = go.AddComponent<OpenClawClient>();
            TestUtil.SetField(client, "baseUrl", gateway.Url.Replace("ws://", "http://"));
            go.SetActive(true);
            await TestUtil.WaitUntil(() => client.Session.IsConnected);

            // The Editor has no build file, and the inspector says Dev by default (#202).
            Assert.That((string)gateway.Received[1].SelectToken("params.key"), Is.EqualTo("agent:xrclaw-dev:openai-user:xrclaw"));
            Assert.That(client.SessionUser, Is.EqualTo("xrclaw"));
        }
        finally
        {
            XrClawConfig.Current = originalConfig;
            UnityEngine.Object.Destroy(go);
            Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, originalToken);
        }
    }

    [Test]
    public async Task WithoutToken_DoesNotConnect()
    {
        if (File.Exists("UserSettings/OpenClawToken.txt"))
            Assert.Ignore("A local token file exists, so the missing-token path cannot be tested.");
        session.Stop();
        session = new OpenClawAgentSession(() => gateway.Url, Key, () => OpenClawClient.LoadToken());
        var originalToken = Environment.GetEnvironmentVariable(TestUtil.TokenEnvVar);
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, null);
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("No OpenClaw token"));
        try
        {
            session.Start();
            await TestUtil.WaitUntil(() => gateway.Received.Count == 0 && gateway.Connections == 1);
            await Awaitable.WaitForSecondsAsync(0.2f);

            Assert.That(session.IsConnected, Is.False);
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, originalToken);
        }
    }
}
