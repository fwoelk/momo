using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

// The agent's look tool over the gateway's WebSocket (#293, ADR 0025), against a fake gateway.
public class AgentSessionLookTests
{
    const string Key = "agent:xrclaw:openai-user:xrclaw";

    FakeGateway gateway;
    OpenClawAgentSession session;
    readonly List<string> requested = new List<string>();

    [SetUp]
    public void SetUp()
    {
        gateway = new FakeGateway();
        session = new OpenClawAgentSession(() => gateway.Url, Key, () => "test-token");
        requested.Clear();
        session.LookRequested += id => requested.Add(id);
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
    }

    [Test]
    public async Task LookRequested_IsRaisedOncePerLookItemStart_OfThisSession()
    {
        await Connect();

        gateway.Send(TestUtil.LookItemEvent("start", "call_look_1"));
        gateway.Send(TestUtil.LookItemEvent("start", "call_look_1"));
        gateway.Send(TestUtil.LookItemEvent("end", "call_look_2"));
        gateway.Send(TestUtil.LookItemEvent("start", "call_other").Replace("\"name\":\"look\"", "\"name\":\"web_search\""));
        gateway.Send(TestUtil.LookItemEvent("start", "call_other_session").Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.ToolStreamStartEvent("look", "call_tool_stream"));
        await TestUtil.WaitUntil(() => requested.Count >= 1);
        await Awaitable.NextFrameAsync();

        Assert.That(requested, Is.EqualTo(new[] { "call_look_1" }), "only the item start of a look in this session, once");
    }

    [Test]
    public async Task Send_TheLookItemShowsTheLookingActivity()
    {
        await Connect();
        var reply = session.Send(Cue.Message("What's on my desk?", camera: true));
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.LookItemEvent("start", "call_look_1", run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.Looking);
        gateway.Send(TestUtil.LookItemEvent("end", "call_look_1", run));
        await TestUtil.WaitUntil(() => reply.Activity == AgentActivity.Thinking);

        gateway.Send(TestUtil.ChatFinal(run, "A mug."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(requested, Is.EqualTo(new[] { "call_look_1" }));
    }

    [Test]
    public async Task Send_ALookWithTheCameraOff_DoesNotShowLooking_ButStillAsksForTheOffAnswer()
    {
        await Connect();
        var reply = session.Send(Cue.Message("What's on my desk?", camera: false));
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        gateway.Send(TestUtil.LookItemEvent("start", "call_look_off", run));
        await TestUtil.WaitUntil(() => requested.Count == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(reply.Activity, Is.Not.EqualTo(AgentActivity.Looking), "the Camera switch is off, so no picture is taken");

        gateway.Send(TestUtil.LookItemEvent("end", "call_look_off", run));
        gateway.Send(TestUtil.ChatFinal(run, "The camera is off."));
        await TestUtil.WaitUntil(() => reply.IsOver);

        Assert.That(requested, Is.EqualTo(new[] { "call_look_off" }), "the headset still posts that the camera is off");
    }

    [Test]
    public void PostLookTimeout_FitsInsideTheLookToolsWait()
    {
        // The gateway's look tool waits 3 s (LOOK_WAIT_MS) before answering "camera off"; the post must fail before then,
        // so the chat never shows a picture that Momo calls off.
        Assert.That(OpenClawAgentSession.PostLookTimeoutSeconds, Is.LessThan(3));
    }

    [Test]
    public async Task PostLookAsync_PostsTheJpegUnderTheToolCallId_WithTheGatewayToken()
    {
        gateway.ExpectedToken = "test-token";
        await Connect();
        var jpeg = new byte[] { 0xff, 0xd8, 0xff, 0x01, 0x02 };

        await session.PostLookAsync("call_look_1", jpeg);

        Assert.That(gateway.HttpPosts, Has.Count.EqualTo(1));
        var (method, path, contentType, body) = gateway.HttpPosts[0];
        Assert.That(method, Is.EqualTo("POST"));
        Assert.That(path, Is.EqualTo("/xrclaw/look/call_look_1"));
        Assert.That(contentType, Is.EqualTo("image/jpeg"));
        Assert.That(body, Is.EqualTo(jpeg));
        Assert.That(gateway.HttpRequests[0].Authorization, Is.EqualTo("Bearer test-token"));
    }

    [Test]
    public async Task PostLookAsync_WithoutAPicture_PostsThatTheCameraIsOff()
    {
        gateway.ExpectedToken = "test-token";
        await Connect();

        await session.PostLookAsync("call_look_1", null);

        Assert.That(gateway.HttpPosts, Has.Count.EqualTo(1));
        var (method, path, contentType, body) = gateway.HttpPosts[0];
        Assert.That(method, Is.EqualTo("POST"));
        Assert.That(path, Is.EqualTo("/xrclaw/look/call_look_1"));
        Assert.That(contentType, Is.EqualTo("application/json"));
        Assert.That(Encoding.UTF8.GetString(body), Is.EqualTo("{\"state\":\"off\"}"));
        Assert.That(gateway.HttpRequests[0].Authorization, Is.EqualTo("Bearer test-token"));
    }
}
