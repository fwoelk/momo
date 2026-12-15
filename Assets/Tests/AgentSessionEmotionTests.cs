using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;

// The agent's report_emotion signal over the gateway's WebSocket (#247, ADR 0014), against a fake gateway.
public class AgentSessionEmotionTests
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
        session.EmotionReported += (category, intensity) => raised.Add($"{category} {intensity:0.0#}");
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
    public async Task ReportEmotion_IsReadFromTheToolEvent_WithTheEarliestFrameThatCarriesTheArguments()
    {
        await Connect();

        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.8));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "joy 0.8" }));
    }

    [Test]
    public async Task ReportEmotion_ToolEventAndSessionMessageOfTheSameCall_ActOnce()
    {
        await Connect();

        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.8));
        gateway.Send(TestUtil.ReportEmotionMessageEvent("joy", 0.8));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.8));
        gateway.Send(TestUtil.ReportEmotionToolEvent("anger", 0.5, "call_e2"));
        await TestUtil.WaitUntil(() => raised.Count == 2);
        await UnityEngine.Awaitable.NextFrameAsync();

        Assert.That(raised, Is.EqualTo(new[] { "joy 0.8", "anger 0.5" }));
    }

    [Test]
    public async Task ReportEmotion_ASessionMessageAloneIsEnough()
    {
        await Connect();

        gateway.Send(TestUtil.ReportEmotionMessageEvent("sadness", 0.4));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "sadness 0.4" }));
    }

    [Test]
    public async Task ReportEmotion_WithInvalidArguments_OrOfAnotherSession_IsIgnored()
    {
        await Connect();

        gateway.Send(TestUtil.ReportEmotionToolEvent("love", 0.5, "c1"));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 1.5, "c2"));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", -0.1, "c3"));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.5, "c4").Replace("0.5", "\"high\""));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.5, "c5").Replace(Key, "agent:main:main"));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.5, "c6").Replace("report_emotion", "other_tool"));
        gateway.Send(TestUtil.ReportEmotionToolEvent("neutral", 0, "c7"));
        await TestUtil.WaitUntil(() => raised.Count == 1);

        Assert.That(raised, Is.EqualTo(new[] { "neutral 0.0" }), "only the last one counts");
    }
}
