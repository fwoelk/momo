using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

// The agent's lesson signal over the gateway's WebSocket (#351, ADR 0028), against a fake gateway.
public class AgentSessionLessonTests
{
    const string Key = "agent:xrclaw:openai-user:xrclaw";
    const string Start = "{\"state\":\"start\",\"language\":\"French\",\"level\":\"B2\"}";
    const string End = "{\"state\":\"end\"}";

    FakeGateway gateway;
    OpenClawAgentSession session;
    readonly List<string> raised = new List<string>();

    [SetUp]
    public void SetUp()
    {
        gateway = new FakeGateway();
        session = new OpenClawAgentSession(() => gateway.Url, Key, () => "test-token");
        raised.Clear();
        session.LessonReported += (state, language, level) => raised.Add($"{state}|{language}|{level}");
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
    public async Task Lesson_StartAndEnd_AreReadFromTheToolEvents()
    {
        await Connect();

        gateway.Send(TestUtil.ReportLessonToolEvent(Start, "c1"));
        gateway.Send(TestUtil.ReportLessonToolEvent(End, "c2"));
        await TestUtil.WaitUntil(() => raised.Count == 2);

        Assert.That(raised, Is.EqualTo(new[] { "start|French|B2", "end||" }));
    }

    [Test]
    public async Task Lesson_ToolEventAndSessionMessageOfTheSameCall_ActOnce()
    {
        await Connect();

        gateway.Send(TestUtil.ReportLessonToolEvent(Start));
        gateway.Send(TestUtil.ReportLessonMessageEvent(Start));
        gateway.Send(TestUtil.ReportLessonToolEvent(End, "call_l2"));
        await TestUtil.WaitUntil(() => raised.Count == 2);
        await UnityEngine.Awaitable.NextFrameAsync();

        Assert.That(raised, Is.EqualTo(new[] { "start|French|B2", "end||" }));
    }

    [Test]
    public async Task Lesson_WithAnUnknownStateLanguageOrLevel_OrOfAnotherSession_IsIgnored()
    {
        await Connect();

        gateway.Send(TestUtil.ReportLessonToolEvent("{\"state\":\"pause\"}", "c1"));
        gateway.Send(TestUtil.ReportLessonToolEvent("{\"state\":\"start\",\"language\":\"Spanish\",\"level\":\"B2\"}", "c2"));
        gateway.Send(TestUtil.ReportLessonToolEvent("{\"state\":\"start\",\"language\":\"French\",\"level\":\"D1\"}", "c3"));
        gateway.Send(TestUtil.ReportLessonToolEvent("{\"state\":\"start\",\"language\":\"French\"}", "c4"));
        gateway.Send(TestUtil.ReportLessonToolEvent(Start, "c5").Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.ReportLessonToolEvent("{\"state\":\"start\",\"language\":\"German\",\"level\":\"C1\"}", "c6"));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "start|German|C1" }), "only the last one counts");
    }
}
