using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

// The agent's report_emotion signal through the conversation coordinator (#247, docs/adr/0022): Loop 3, the high road.
public partial class ConversationCoordinatorTests
{
    static Vector3 PlutchikPad(string category)
    {
        Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad(category, out var pad), Is.True, category);
        return pad;
    }

    // A message of the user goes out in text mode; returns the id of the agent's run for it, which has started.
    async Task<string> StartRun(bool spoken = false, string text = "I won the lottery!")
    {
        gateway.AutoReply = null;
        runsOpenAtEnd = true;
        if (spoken)
        {
            speechToText.Transcript = text;
            utterances.Detect(new float[16000], 16000);
        }
        else
        {
            await TextMode();
            Input.value = text;
            await ClickChat("Send");
        }
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;
        gateway.Send(TestUtil.RunEvent("start", run));
        await TestUtil.WaitUntil(() => Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Busy);
        return run;
    }

    [Test]
    public async Task ReportEmotion_MovesTheDestination_AndTheFirstSpokenSentenceUsesThatCategoryAndIntensity()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out var smiley, out var tts, out var voice);
        sphere.AddComponent<EmotionInput>();
        try
        {
            CreateChat(withSpeechToText: true, agentVoice: voice, emotionInput: sphere.GetComponent<EmotionInput>());
            var run = await StartRun(spoken: true);

            // The report and the first sentence arrive together: the face is already heading for joy when the sentence is taken.
            gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 1, runId: run));
            gateway.Send(TestUtil.ChatDelta(run, "Wow, that is wonderful! ", snapshot: true));
            gateway.Send(TestUtil.ChatDelta(run, "I am so happy for you."));
            await TestUtil.WaitUntil(() => tts.Requests.Count > 0);

            var joy = PlutchikPad("joy");
            Assert.That(Vector3.Distance(smiley.Destination, joy), Is.LessThan(0.05f));
            Assert.That(tts.Requests[0].category, Is.EqualTo("joy"));
            Assert.That(tts.Requests[0].intensity, Is.EqualTo(Mathf.Min(joy.magnitude, 1)).Within(0.05f));
            gateway.Send(TestUtil.ChatFinal(run, "Wow, that is wonderful! "));
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task ReportEmotion_OverridesALowRoadValue()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out var smiley, out _, out var voice);
        sphere.AddComponent<EmotionInput>();
        try
        {
            CreateChat(withSpeechToText: true, agentVoice: voice, emotionInput: sphere.GetComponent<EmotionInput>());
            var run = await StartRun();
            Chat.Pipeline.Impulse(PlutchikPad("sadness"), 0.3f, "low road");
            await Awaitable.NextFrameAsync();

            gateway.Send(TestUtil.ReportEmotionToolEvent("anger", 1, runId: run));
            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, PlutchikPad("anger")) < 0.05f);
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task ReportEmotion_ADuplicateActsOnce_AndEveryReportIsLogged()
    {
        using var logged = new LoggedLines();
        CreateChat(withSpeechToText: true);
        var run = await StartRun();

        gateway.Send(TestUtil.ReportEmotionToolEvent("anger", 0.7, runId: run));
        gateway.Send(TestUtil.ReportEmotionMessageEvent("anger", 0.7));
        gateway.Send(TestUtil.ReportEmotionToolEvent("anger", 0.7, runId: run));
        gateway.Send(TestUtil.ReportEmotionToolEvent("fear", 0.4, "call_e2", run));
        await TestUtil.WaitUntil(() => logged.Lines.Count(l => l.Contains("Affect: report_emotion")) == 2);
        await Awaitable.NextFrameAsync();

        var reports = logged.Lines.Where(l => l.Contains("Affect: report_emotion")).ToArray();
        Assert.That(reports, Has.Length.EqualTo(2));
        Assert.That(reports[0], Does.Contain("anger").And.Contain("0.70"));
        Assert.That(reports[1], Does.Contain("fear").And.Contain("0.40"));
    }

    [Test]
    public async Task ReportEmotion_WithInvalidArguments_IsIgnored()
    {
        using var logged = new LoggedLines();
        CreateChat(withSpeechToText: true);
        var run = await StartRun();

        gateway.Send(TestUtil.ReportEmotionToolEvent("love", 0.5, "c1", run));
        gateway.Send(TestUtil.ReportEmotionToolEvent("anger", 2, "c2", run));
        gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 0.5, "c3", run));
        await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Affect: report_emotion")));
        await Awaitable.NextFrameAsync();

        var reports = logged.Lines.Where(l => l.Contains("Affect: report_emotion")).ToArray();
        Assert.That(reports, Has.Length.EqualTo(1), "only the valid one");
        Assert.That(reports[0], Does.Contain("joy"));
    }

    [Test]
    public async Task ReportEmotion_WhileEmotionalReactionIsOff_IsLoggedAndIgnored()
    {
        using var logged = new LoggedLines();
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out var smiley, out _, out var voice);
        sphere.AddComponent<EmotionInput>();
        try
        {
            CreateChat(withSpeechToText: true, agentVoice: voice, emotionInput: sphere.GetComponent<EmotionInput>());
            Chat.Pipeline.EmotionalReaction = false;
            await Awaitable.NextFrameAsync();
            var run = await StartRun();

            gateway.Send(TestUtil.ReportEmotionToolEvent("joy", 1, runId: run));
            await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Affect: report_emotion")));
            await Awaitable.NextFrameAsync();

            Assert.That(logged.Lines.Single(l => l.Contains("Affect: report_emotion")), Does.Contain("ignored"));
            Assert.That(Chat.Pipeline.Affect.Current, Is.EqualTo(Chat.Pipeline.Affect.Temperament));
            Assert.That(Vector3.Distance(smiley.Destination, PlutchikPad("trust")), Is.LessThan(1e-3f), "Momo stays at trust");
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }
}
