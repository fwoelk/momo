using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

// The agent's gesture signal over the gateway's WebSocket (#7, ADR 0014), against a fake gateway.
public class AgentSessionGestureTests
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
        session.GestureRequested += name => raised.Add(name);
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
    public async Task Gesture_IsReadFromTheToolEvent()
    {
        await Connect();

        gateway.Send(TestUtil.GestureToolEvent("nod"));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "nod" }));
    }

    [Test]
    public async Task Gesture_ToolEventAndSessionMessageOfTheSameCall_ActOnce()
    {
        await Connect();

        gateway.Send(TestUtil.GestureToolEvent("nod"));
        gateway.Send(TestUtil.GestureMessageEvent("nod"));
        gateway.Send(TestUtil.GestureToolEvent("nod"));
        gateway.Send(TestUtil.GestureToolEvent("shake", "call_g2"));
        await TestUtil.WaitUntil(() => raised.Count == 2);
        await UnityEngine.Awaitable.NextFrameAsync();

        Assert.That(raised, Is.EqualTo(new[] { "nod", "shake" }));
    }

    [Test]
    public async Task Gesture_WithoutAName_OfAnotherSession_OrOfAnotherTool_IsIgnored()
    {
        await Connect();

        gateway.Send(TestUtil.GestureToolEvent("", "c1"));
        gateway.Send(TestUtil.GestureToolEvent("nod", "c2").Replace("\"name\":\"nod\"", "\"nome\":\"nod\""));
        gateway.Send(TestUtil.GestureToolEvent("nod", "c3").Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.GestureToolEvent("nod", "c4").Replace("\"name\":\"gesture\"", "\"name\":\"other_tool\""));
        gateway.Send(TestUtil.GestureToolEvent("Doubt", "c5"));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "doubt" }), "only the last one counts, its name in lower case");
    }
}
