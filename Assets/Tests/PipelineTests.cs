using System;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class PipelineTests
{
    FakeAgentSession agent;
    FakeTranscriber speechToText;
    FakeUtteranceSource microphone;
    FakeVoiceAnalysisServer voiceAnalysisServer;
    FakeAgentVoice voice;
    DateTime time;
    Pipeline pipeline;
    bool opens;   // whether the agent opens the conversation at the start

    PipelineStatus Status => pipeline.Status;

    [SetUp]
    public void SetUp()
    {
        agent = new FakeAgentSession();
        speechToText = new FakeTranscriber();
        microphone = new GameObject("Microphone").AddComponent<FakeUtteranceSource>();
        time = new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc);
        workspace = null;
    }

    [TearDown]
    public void TearDown()
    {
        pipeline?.Dispose();
        UnityEngine.Object.Destroy(microphone.gameObject);
    }

    FakeUtteranceKeeper keeper;   // set before Create to have the empty transcripts kept
    FakeWorkspaceCueSource workspace;   // set before Create to supply workspace and attention cues

    void Create(bool listens = true, bool withVoiceAnalysisServer = false, bool withVoice = false, int restoredMessages = 0,
        bool openAtStart = false, float conversationStartMinutes = 5, bool sequentialTurns = false, bool emotionalReaction = false,
        Func<Awaitable<byte[]>> takeLook = null, SttSettings stt = null, LessonLanguage lessonLanguage = null)
    {
        voiceAnalysisServer = withVoiceAnalysisServer ? new FakeVoiceAnalysisServer() : null;
        voice = withVoice ? new FakeAgentVoice() : null;
        pipeline = new Pipeline(agent, listens ? speechToText : null, listens ? microphone : null, voiceAnalysisServer, voice, () => time,
            TimeSpan.FromMinutes(conversationStartMinutes), restoredMessages, sequentialTurns, keeper, workspace, takeLook: takeLook, stt: stt, lessonLanguage: lessonLanguage);
        // Off by default so the cue assertions of other tests stay free of agent_mood (#248).
        pipeline.EmotionalReaction = emotionalReaction;
        opens = openAtStart;
    }

    // The log as the chat window shows it, one "who: text" per entry.
    string[] Log => pipeline.Log.Entries.Select(e => e.Who + ": " + e.Text).ToArray();

    static readonly float[] OneSecond = new float[16000];
    static readonly float[] TwoSeconds = new float[32000];

    // Lets a frame's worth of work happen: every free component with an entry waiting starts.
    void Step() => pipeline.Update(0.02f);

    async Task Until(Func<bool> condition, float timeoutSeconds = 5)
    {
        var end = Time.realtimeSinceStartup + timeoutSeconds;
        Step();
        while (!condition())
        {
            if (Time.realtimeSinceStartup > end)
                Assert.Fail("Timed out waiting for condition.");
            await Awaitable.NextFrameAsync();
            Step();
        }
    }

    // Nothing is busy or waits in front of the component.
    bool Quiet(PipelineComponent component) => Status.StateOf(component) != ComponentState.Busy && Status.WaitingBefore(component) == 0;

    // The agent is not working on a message, and none waits for it.
    bool AgentFree => Quiet(PipelineComponent.Agent);

    async Task Reply(string text)
    {
        agent.Reply(text);
        await Until(() => AgentFree);
    }

    // An utterance is heard, transcribed and analysed; the agent has taken it, if it is a message.
    async Task Say(float[] samples)
    {
        microphone.Detect(samples, 16000);
        await Until(() => Quiet(PipelineComponent.SpeechToText) && Quiet(PipelineComponent.VoiceAnalysis));
        Step();
    }

    // The log (#130, #124)

    // Every event of an utterance's way through the pipeline is logged at level LOG, in the order it happens.
    [Test]
    public async Task Log_AnUtteranceAndItsReply_AreLoggedInTheOrderTheyHappen_AtLevelLog()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            Create(withVoiceAnalysisServer: true, withVoice: true);
            await Say(OneSecond);
            agent.Reply("Hi!");
            await Until(() => AgentFree);
            voice.Replies[0].Outcome = SpeechOutcome.Done;
            Step();
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        var order = new[]
        {
            "utterance 1 of 1.0 s heard", "SpeechToText Busy", "transcript of utterance 1", "SpeechToText Idle", "VoiceAnalysis Busy",
            "analysis of utterance 1 is in", "VoiceAnalysis Idle", "message of utterance 1 is complete", "sending the message",
            "Agent Busy", "reply is complete", "Agent Idle", "Tts Busy", "spoken in full", "Tts Idle",
        };
        var at = -1;
        foreach (var expected in order)
        {
            var found = lines.FindIndex(at + 1, l => l.Contains(expected));
            Assert.That(found, Is.GreaterThan(at), $"\"{expected}\" comes after the line before it:\n{string.Join("\n", lines)}");
            at = found;
        }
    }

    // A mode switch is logged: triggered, switching with what it waits for, finished.
    [Test]
    public async Task Log_AModeSwitch_IsLoggedFromTheTriggerToTheEnd()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            Create(withVoice: true);
            pipeline.SendText("Hello");
            await Until(() => voice.Replies.Count == 1);
            pipeline.Mode = InteractionMode.Text;
            await Reply("Hi!");
            voice.Replies.Single().Outcome = SpeechOutcome.Done;
            await Until(() => !pipeline.Switching);
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        var order = new[] { "switch to Text mode triggered", "switching to Text mode, waiting for", "the reply has been spoken in full", "switch to Text mode finished after" };
        var at = -1;
        foreach (var expected in order)
        {
            var found = lines.FindIndex(at + 1, l => l.Contains(expected));
            Assert.That(found, Is.GreaterThan(at), $"\"{expected}\" comes after the line before it:\n{string.Join("\n", lines)}");
            at = found;
        }
    }

    // Failures are logged at level ERROR, so they show whatever the level is.
    [Test]
    public async Task Log_AFailure_IsLoggedAtLevelError_WhileLevelErrorHidesTheRest()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add($"{type}: {text}");
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"ERROR\" }", out _);
        Application.logMessageReceived += Capture;
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        try
        {
            Create();
            speechToText.Transcript = null;
            await Say(OneSecond);
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        Assert.That(lines, Has.Count.EqualTo(1));
        Assert.That(lines[0], Does.StartWith("Error: Speech recognition: "));
    }

    // Start of the application

    [Test]
    public async Task Start_ShowsTheLastMessagesOfTheSession()
    {
        Create(restoredMessages: 2);

        var start = pipeline.StartAsync(opens);
        agent.GiveLastMessages(("user", null, "What time is it?"), ("assistant", null, "It is **noon**."));
        await start;

        Assert.That(Log, Is.EqualTo(new[] { "You: What time is it?", "Momo: It is noon." }));
    }

    [Test]
    public async Task Start_ListsTheStoredUsers()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 3));

        await pipeline.StartAsync(opens);
        await TestUtil.WaitUntil(() => pipeline.UserRecognition.StoredUsers != null);

        Assert.That(pipeline.UserRecognition.KnownUsers, Is.EqualTo(new[] { "Anna" }));
    }

    [Test]
    public async Task Start_LabelsUserMessagesWithTheSpeakersOfTheirCues()
    {
        Create(restoredMessages: 3);

        var start = pipeline.StartAsync(opens);
        agent.GiveLastMessages(("user", "Anna", "Hello again"), ("assistant", null, "Hi Anna!"), ("user", null, "Typed"));
        await start;

        Assert.That(Log, Is.EqualTo(new[] { "Anna: Hello again", "Momo: Hi Anna!", "You: Typed" }));
    }

    [Test]
    public async Task Start_LastMessagesStayAboveWhatIsSaidBeforeTheyArrive()
    {
        Create(restoredMessages: 2);

        var start = pipeline.StartAsync(opens);
        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        agent.GiveLastMessages(("user", null, "What time is it?"), ("assistant", null, "It is noon."));
        await start;

        Assert.That(Log, Is.EqualTo(new[] { "You: What time is it?", "Momo: It is noon.", "unknown voice: Hello" }));
    }

    [Test]
    public async Task Start_WithoutSessionOrGateway_LeavesTheLogEmptyAndTheConversationUsable()
    {
        Create(restoredMessages: 2);

        var start = pipeline.StartAsync(opens);
        agent.FailLastMessages();
        await start;

        Assert.That(Log, Is.Empty);
        Assert.That(pipeline.SendText("Hello"), Is.True);
    }

    [Test]
    public async Task Start_TheAgentOpensTheConversation_WithACueOnly_AndNothingIsWaitedFor()
    {
        Create(withVoice: true, openAtStart: true);

        await pipeline.StartAsync(opens);
        await Until(() => agent.Sent.Count == 1);
        Assert.That(agent.Sent, Is.EqualTo(new[] { "cue: {\"conversation_start\":\"app started\",\"camera\":\"off\"}\n" }));
        await Reply("Hello, who's there?");

        Assert.That(Log, Is.EqualTo(new[] { "Momo: Hello, who's there?" }));
        Assert.That(voice.Replies.Single().WithWaitingSnippet, Is.False, "nobody is waiting for it");
        Assert.That(voice.Replies.Single().Arrivals, Is.EqualTo(new[] { "Hello, who's there?" }));
        Assert.That(voice.Replies.Single().IsComplete, Is.True);
    }

    [Test]
    public async Task Start_OpensAfterTheLastMessagesOfTheSessionAreShown()
    {
        Create(restoredMessages: 2, openAtStart: true);

        var start = pipeline.StartAsync(opens);
        Step();
        Assert.That(agent.Sent, Is.Empty);
        agent.GiveLastMessages(("user", null, "What time is it?"), ("assistant", null, "It is noon."));
        await start;
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hello again!");

        Assert.That(Log, Is.EqualTo(new[] { "You: What time is it?", "Momo: It is noon.", "Momo: Hello again!" }));
    }

    [Test]
    public async Task Start_AfterTheUserHasSpoken_TheAgentDoesNotOpen()
    {
        Create(restoredMessages: 2, openAtStart: true);

        var start = pipeline.StartAsync(opens);
        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");
        agent.GiveLastMessages();
        await start;
        Step();

        Assert.That(agent.Sent, Has.Count.EqualTo(1));
    }

    // Typed messages

    [Test]
    public async Task SendText_ShowsTheMessageAndTheReply_AndSendsItWithItsCueLine()
    {
        Create();

        Assert.That(pipeline.SendText("  Hello  "), Is.True);
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello", "Momo: Hi!" }));
        Assert.That(agent.Sent, Is.EqualTo(new[] { "cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello" }));
    }

    // The camera field of the cue (#294, ADR 0025): on only on the headset with the switch On in voice mode.

    static Func<Awaitable<byte[]>> NoLook() => () => throw new InvalidOperationException("no look is taken");

    [Test]
    public async Task CameraCue_OnTheHeadsetWithTheSwitchOnInVoiceMode_IsOn()
    {
        Create(takeLook: NoLook(), openAtStart: true);
        await pipeline.StartAsync(true);
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 2);

        Assert.That((string)Cue.Split(agent.Sent[0]).cue["camera"], Is.EqualTo("on"), "the opening says the camera is on");
        Assert.That((string)Cue.Split(agent.Sent[1]).cue["camera"], Is.EqualTo("on"), "the user's message says the camera is on");
    }

    // The lesson field of the cue (#351, ADR 0028): from the agent's report_lesson, until it ends.

    async Task<JObject> CueOfNextMessage(string text)
    {
        var count = agent.Sent.Count;
        pipeline.SendText(text);
        await Until(() => agent.Sent.Count == count + 1);
        await Reply("ok");
        return Cue.Split(agent.Sent[count]).cue;
    }

    [Test]
    public async Task LessonCue_FollowsTheLastStart_AndDisappearsWithTheEnd()
    {
        Create();

        Assert.That((await CueOfNextMessage("one"))["lesson"], Is.Null, "no lesson before a start");

        agent.ReportLesson("start", "French", "B2");
        var running = (await CueOfNextMessage("two"))["lesson"];
        Assert.That((string)running["language"], Is.EqualTo("French"));
        Assert.That((string)running["level"], Is.EqualTo("B2"));

        agent.ReportLesson("start", "German", "C1");
        var replaced = (await CueOfNextMessage("three"))["lesson"];
        Assert.That(((string)replaced["language"], (string)replaced["level"]), Is.EqualTo(("German", "C1")), "a start replaces the lesson");
        Assert.That(((string)(await CueOfNextMessage("four"))["lesson"]["language"]), Is.EqualTo("German"), "every message carries it");

        agent.ReportLesson("end");
        Assert.That((await CueOfNextMessage("five"))["lesson"], Is.Null, "the end clears the lesson");
    }

    (SttSettings stt, TtsSettings tts) CreateWithLanguages(string sttLanguage = null, string ttsLanguage = null)
    {
        var stt = new SttSettings();
        var tts = new TtsSettings(stt);
        if (sttLanguage != null) stt.SelectLanguage(sttLanguage);
        if (ttsLanguage != null) tts.SelectLanguage(ttsLanguage);
        Create(stt: stt, lessonLanguage: new LessonLanguage(stt, tts));
        return (stt, tts);
    }

    [Test]
    public void LessonLanguage_Start_SetsSttAndVoiceToTheLessonLanguage_AndShowsALine()
    {
        var (stt, tts) = CreateWithLanguages("English", "English");

        agent.ReportLesson("start", "French", "B2");

        Assert.That(stt.Language, Is.EqualTo("French"));
        Assert.That(tts.VoiceLanguage, Is.EqualTo("French"));
        Assert.That(Log, Is.EqualTo(new[] { Pipeline.LessonWho + ": " + Pipeline.LanguageForTheLesson("French") }));
    }

    [Test]
    public void LessonLanguage_End_RestoresTheRememberedLanguage_AndShowsALine()
    {
        var (stt, tts) = CreateWithLanguages("German", "German");
        agent.ReportLesson("start", "French", "B2");

        agent.ReportLesson("end");

        Assert.That(stt.Language, Is.EqualTo("German"));
        Assert.That(tts.Language, Is.EqualTo("German"));
        Assert.That(Log.Last(), Is.EqualTo(Pipeline.LessonWho + ": " + Pipeline.LanguageAgain("German")));
    }

    [Test]
    public void LessonLanguage_SecondStart_KeepsTheLanguageRememberedAtTheFirst()
    {
        var (stt, tts) = CreateWithLanguages("German", "German");

        agent.ReportLesson("start", "French", "B2");
        agent.ReportLesson("start", "Japanese", "C1");
        agent.ReportLesson("end");

        Assert.That(stt.Language, Is.EqualTo("German"));
        Assert.That(tts.Language, Is.EqualTo("German"));
    }

    [Test]
    public void LessonLanguage_ShowsNoLine_WhenTheLanguageDoesNotChange()
    {
        var (stt, _) = CreateWithLanguages("French", "French");

        agent.ReportLesson("start", "French", "B2");
        agent.ReportLesson("end");
        agent.ReportLesson("end");

        Assert.That(stt.Language, Is.EqualTo("French"));
        Assert.That(Log, Is.Empty);
    }

    [Test]
    public async Task LessonCue_ANewConversationHub_StartsWithoutALesson()
    {
        Create();
        agent.ReportLesson("start", "French", "B2");
        Assert.That((await CueOfNextMessage("one"))["lesson"], Is.Not.Null);

        pipeline.Dispose();
        Create();

        Assert.That((await CueOfNextMessage("two"))["lesson"], Is.Null, "no persisted lesson state");
    }

    [Test]
    public async Task CameraCue_InTextMode_IsOff()
    {
        Create(takeLook: NoLook());
        pipeline.Mode = InteractionMode.Text;
        await Until(() => !pipeline.Switching);

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);

        Assert.That((string)Cue.Split(agent.Sent[0]).cue["camera"], Is.EqualTo("off"));
    }

    [Test]
    public async Task CameraCue_WithoutALookTaker_IsOff()
    {
        Create();

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);

        Assert.That((string)Cue.Split(agent.Sent[0]).cue["camera"], Is.EqualTo("off"), "the desktop has no camera");
    }

    [Test]
    public async Task CameraCue_WithTheSwitchOff_IsOff()
    {
        Create(takeLook: NoLook());
        pipeline.Camera = false;

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);

        Assert.That((string)Cue.Split(agent.Sent[0]).cue["camera"], Is.EqualTo("off"));
    }

    [Test]
    public void SendText_WhitespaceOnly_SendsNothing()
    {
        Create();

        Assert.That(pipeline.SendText("   "), Is.False);
        Step();

        Assert.That(Log, Is.Empty);
        Assert.That(agent.Sent, Is.Empty);
    }

    [Test]
    public async Task SendText_WhileAReplyIsAwaited_QueuesTheMessageUntilTheReplyEnds()
    {
        Create();
        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);

        Assert.That(pipeline.SendText("Are you there?"), Is.True);
        Step();
        Assert.That(agent.Sent, Has.Count.EqualTo(1));
        Assert.That(Status.WaitingBefore(PipelineComponent.Agent), Is.EqualTo(1));
        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello" }), "shown when the agent takes it");
        agent.Reply("Hi!");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello", "Momo: Hi!", "unknown voice: Are you there?" }));
    }

    [Test]
    public async Task MessageSent_IsCalledForEveryMessageOfTheUser()
    {
        Create(openAtStart: true);
        var sent = 0;
        pipeline.MessageSent += () => sent++;
        await pipeline.StartAsync(opens);
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hello!");

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 2);
        await Reply("Hi!");
        await Say(OneSecond);

        Assert.That(sent, Is.EqualTo(2));
    }

    [Test]
    public async Task SendText_AfterALongSilence_SaysSoInTheCueButShowsOnlyTheMessage()
    {
        Create();
        pipeline.SendText("First");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");
        time += TimeSpan.FromMinutes(6);

        pipeline.SendText("Second");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(agent.Sent[0], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nFirst"), "nothing was said before the first message");
        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"conversation_start\":\"after 6 min\",\"camera\":\"off\"}\nSecond"));
        Assert.That(Log.Last(), Is.EqualTo("unknown voice: Second"));
    }

    [Test]
    public async Task SendText_BelowTheSilenceThreshold_SendsTheMessageAsItIs()
    {
        Create();
        pipeline.SendText("First");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");
        time += TimeSpan.FromMinutes(4);

        pipeline.SendText("Second");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nSecond"));
    }

    [Test]
    public async Task SendText_TheAgentCannotBeReached_ShowsTheError_AndTheAgentRunFails()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create();

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));
        agent.Fail("OpenClaw request failed (500)");
        await Until(() => AgentFree);

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello", "Error: OpenClaw request failed (500)" }));
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Failed));
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.SendingFailed, true)));
        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle), "typed");
    }

    [Test]
    public async Task Clear_EmptiesTheLog()
    {
        Create();
        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");
        var version = pipeline.Log.Version;

        pipeline.Clear();

        Assert.That(Log, Is.Empty);
        Assert.That(pipeline.Log.Version, Is.Not.EqualTo(version));
    }

    // Interaction mode

    [Test]
    public void Mode_IsVoiceAtStart()
    {
        Create();

        Assert.That(pipeline.Mode, Is.EqualTo(InteractionMode.Voice));
    }

    [Test]
    public async Task TextMode_EveryMessageIsAGuests()
    {
        Create();
        pipeline.UserRecognition.Choose("Anna");
        pipeline.Mode = InteractionMode.Text;
        Step();

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");

        Assert.That(Log[0], Is.EqualTo("guest: Hello"));
        Assert.That(agent.Sent[0], Is.EqualTo("cue: {\"speaker\":\"guest\",\"camera\":\"off\"}\nHello"));
    }

    [Test]
    public async Task TextMode_UtterancesAreNotHeard()
    {
        Create();
        pipeline.Mode = InteractionMode.Text;
        microphone.State = ListeningState.HearingSpeech;

        microphone.Detect(OneSecond, 16000);
        await Until(() => Quiet(PipelineComponent.SpeechToText));

        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle));
        Assert.That(speechToText.Requests, Is.Zero);
        Assert.That(agent.Sent, Is.Empty);
    }

    [Test]
    public void SwitchingTheMode_WithNothingInThePipeline_FinishesAtOnce_AndStopsNothing()
    {
        Create(withVoice: true);

        pipeline.Mode = InteractionMode.Text;
        Assert.That(pipeline.Switching, Is.True);
        Step();

        Assert.That(pipeline.Switching, Is.False);
        Assert.That(voice.Stopped, Is.Zero);
    }

    [Test]
    public async Task SwitchToText_WhileAnUtteranceIsTranscribed_StillAnswersAndSpeaksIt_ThenEnablesTyping()
    {
        Create(withVoice: true);
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        Step();

        pipeline.Mode = InteractionMode.Text;
        Step();
        Assert.That(pipeline.Switching, Is.True, "it waits for the transcription");
        Assert.That(pipeline.SendText("typed"), Is.False, "typing waits");
        speechToText.Holds = false;
        speechToText.Release();
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hi!");
        await Until(() => voice.Replies.Count == 1);
        Assert.That(pipeline.Switching, Is.True, "it waits for the reply to be spoken");
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        Step();
        Step();

        Assert.That(pipeline.Switching, Is.False);
        Assert.That(pipeline.SendText("typed"), Is.True);
        Assert.That(Log.Last(), Is.EqualTo("Momo: Hi!"));
    }

    [Test]
    public async Task SwitchToText_UtterancesDuringTheSwitch_AreIgnored()
    {
        Create();
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        Step();
        pipeline.Mode = InteractionMode.Text;

        microphone.Detect(OneSecond, 16000);
        speechToText.Holds = false;
        speechToText.Release();
        await Until(() => Quiet(PipelineComponent.SpeechToText));

        Assert.That(speechToText.Requests, Is.EqualTo(1));
    }

    [Test]
    public void SwitchingTheMode_AfterThirtySeconds_DropsWhatIsLeft_AndFinishes()
    {
        Create(withVoice: true);
        pipeline.SendText("Hello");
        Step();
        pipeline.Mode = InteractionMode.Text;

        pipeline.Update(Pipeline.SwitchTimeoutSeconds - 1);
        Assert.That(pipeline.Switching, Is.True);
        LogAssert.Expect(LogType.Warning, new Regex("switch to Text mode timed out"));
        pipeline.Update(1.1f);

        Assert.That(pipeline.Switching, Is.False);
        Assert.That(voice.Stopped, Is.EqualTo(1));
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Idle));
    }

    [Test]
    public async Task SwitchBackToVoice_TheVoiceIsUnknownAgain()
    {
        Create();
        pipeline.UserRecognition.Choose("Anna");
        pipeline.Mode = InteractionMode.Text;
        pipeline.Mode = InteractionMode.Voice;
        Step();

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);

        Assert.That(agent.Sent[0], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello"));
    }

    // The VAD and utterances

    [Test]
    public void Listening_IsBusyWhileTheUserSpeaks_AndFallsBackWithoutAnUtterance()
    {
        Create();

        microphone.State = ListeningState.HearingSpeech;
        Step();
        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Busy));
        microphone.State = ListeningState.Listening;
        Step();

        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle));
    }

    [Test]
    public async Task Utterance_IsTranscribedAndSent()
    {
        Create();

        microphone.State = ListeningState.HearingSpeech;
        Step();
        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Busy));
        microphone.State = ListeningState.Listening;   // the utterance is complete
        await Say(OneSecond);
        await Reply("Hi!");

        Assert.That(Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle), "the utterance is over");
        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello Momo", "Momo: Hi!" }));
        Assert.That(agent.Sent, Is.EqualTo(new[] { "cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello Momo" }));
    }

    [TestCase("")]
    [TestCase("[BLANK_AUDIO]")]
    public async Task Utterance_WithoutTranscript_IsNotSent_AndIsNoFailure(string transcript)
    {
        Create();
        speechToText.Transcript = transcript;

        await Say(OneSecond);

        Assert.That(agent.Sent, Is.Empty);
        Assert.That(Log, Is.Empty, "not an error");
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Idle));
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.NotUnderstood, false)), "grey: a note, not a failure");
        Assert.That(AgentFree, Is.True);
    }

    [Test]
    public async Task Utterance_WithATranscript_IsAddedToTheVadHistory()
    {
        Create();
        microphone.History.AddUtterance(0, 100, UtteranceEnd.Pause, OneSecond, 16000);

        await Say(OneSecond);

        Assert.That(microphone.History.Utterances[0].Transcript, Is.EqualTo(speechToText.Transcript));
        Assert.That(microphone.History.Utterances[0].IsEmpty, Is.False);
        Assert.That(Status.Line.Text, Is.EqualTo(""));
    }

    [Test]
    public async Task Utterance_UnderAuto_PassesTheDetectedLanguageOnToTheSttSettings()
    {
        var stt = new SttSettings();
        Create(stt: stt);
        speechToText.Language = "German";

        await Say(OneSecond);

        Assert.That(stt.DetectedText, Is.EqualTo("German"));
    }

    // The agent replies in the spoken language (#363): the cue names the detected language under STT Auto only.
    [Test]
    public async Task Utterance_UnderAuto_SendsTheDetectedLanguageInTheCue()
    {
        Create(stt: new SttSettings());
        speechToText.Language = "German";

        await Say(OneSecond);

        Assert.That(agent.Sent, Is.EqualTo(new[] { "cue: {\"speaker\":\"unknown voice\",\"spoken_language\":\"German\",\"camera\":\"off\"}\nHello Momo" }));
    }

    [Test]
    public async Task Utterance_UnderAFixedLanguage_SendsNoLanguageInTheCue()
    {
        var stt = new SttSettings();
        stt.SelectLanguage("German");
        Create(stt: stt);
        speechToText.Language = "German";

        await Say(OneSecond);

        Assert.That(Cue.Split(agent.Sent[0]).cue.ContainsKey("spoken_language"), Is.False);
    }

    [Test]
    public async Task Utterance_InFrench_UnderSttAutoAndTtsAuto_MakesTheVoiceSpeakFrench()
    {
        var stt = new SttSettings();
        var tts = new TtsSettings(stt);
        Create(stt: stt);
        speechToText.Language = "French";

        await Say(OneSecond);

        Assert.That(tts.VoiceLanguage, Is.EqualTo("French"));
    }

    [Test]
    public async Task Utterance_InALanguageWithoutVoice_KeepsTheVoice_ShowsTheHint_AndFailsNoComponent()
    {
        var stt = new SttSettings();
        var tts = new TtsSettings(stt);
        Create(stt: stt);
        speechToText.Language = "German";
        await Say(OneSecond);
        speechToText.Language = "Spanish";

        await Say(OneSecond);

        Assert.That(tts.VoiceLanguage, Is.EqualTo("German"));
        Assert.That(stt.Hint, Is.EqualTo(string.Format(SttSettings.NoVoiceFormat, "Spanish", "German")));
        foreach (PipelineComponent component in System.Enum.GetValues(typeof(PipelineComponent)))
            Assert.That(Status.StateOf(component), Is.Not.EqualTo(ComponentState.Failed), component.ToString());
    }

    [Test]
    public async Task Utterance_UnderAFixedLanguage_ShowsNoDetectedLanguage()
    {
        var stt = new SttSettings();
        stt.SelectLanguage("English");
        Create(stt: stt);
        speechToText.Language = "English";

        await Say(OneSecond);

        Assert.That(stt.DetectedText, Is.EqualTo("–"));
    }

    [Test]
    public async Task Utterance_WithoutTranscript_IsMarkedEmptyInTheVadHistory()
    {
        Create();
        speechToText.Transcript = "[BLANK_AUDIO]";
        microphone.History.AddUtterance(0, 100, UtteranceEnd.Pause, OneSecond, 16000);

        await Say(OneSecond);

        Assert.That(microphone.History.Utterances[0].IsEmpty, Is.True);
    }

    [TestCase("")]
    [TestCase("[BLANK_AUDIO]")]
    [TestCase(" \n")]
    public async Task Utterance_WithoutTranscript_IsKept_WithItsAudioAndTheTranscript(string transcript)
    {
        keeper = new FakeUtteranceKeeper();
        Create();
        speechToText.Transcript = transcript;

        await Say(OneSecond);

        Assert.That(keeper.Kept, Is.EqualTo(new[] { (1, OneSecond.Length, transcript) }));
    }

    [Test]
    public async Task Utterance_WithATranscript_IsNotKept()
    {
        keeper = new FakeUtteranceKeeper();
        Create();

        await Say(OneSecond);

        Assert.That(keeper.Kept, Is.Empty);
    }

    [Test]
    public async Task Utterance_SpeechRecognitionFails_IsMarkedFailedInTheVadHistory()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        Create();
        speechToText.Transcript = null;
        microphone.History.AddUtterance(0, 100, UtteranceEnd.Pause, OneSecond, 16000);

        await Say(OneSecond);

        Assert.That(microphone.History.Utterances[0].TranscriptionFailed, Is.True);
    }

    [Test]
    public async Task Utterance_SpeechRecognitionFails_IsNotKept()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        keeper = new FakeUtteranceKeeper();
        Create();
        speechToText.Transcript = null;

        await Say(OneSecond);

        Assert.That(keeper.Kept, Is.Empty, "a failure is not an empty transcript");
    }

    [Test]
    public async Task Utterance_SpeechRecognitionFails_TheComponentIsRed_TheLineAndTheLogSaySo()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        Create();
        speechToText.Transcript = null;

        await Say(OneSecond);

        Assert.That(agent.Sent, Is.Empty);
        Assert.That(Log, Is.EqualTo(new[] { "Error: Whisper is down" }));
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Failed));
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.TranscriptionFailed, true)));
    }

    [Test]
    public void Utterance_WithoutSpeechRecognition_IsIgnored()
    {
        Create(listens: false);

        microphone.Detect(OneSecond, 16000);
        Step();

        Assert.That(agent.Sent, Is.Empty);
        Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.Zero);
    }

    // Parallel components and the queues between them (#136)

    [Test]
    public async Task Utterances_WhileTheAgentWorks_WaitInTheMessageQueue_AndTheOldestGoesFirst()
    {
        Create();
        await Say(OneSecond);
        Assert.That(agent.Sent, Has.Count.EqualTo(1));
        speechToText.Transcript = "Second";
        await Say(OneSecond);
        speechToText.Transcript = "Third";
        await Say(OneSecond);

        Assert.That(agent.Sent, Has.Count.EqualTo(1), "the agent is busy with the first");
        Assert.That(Status.WaitingBefore(PipelineComponent.Agent), Is.EqualTo(2));
        Assert.That(Status.Line, Is.EqualTo((string.Format(PipelineStatus.WaitingForMomo, 2), false)));
        agent.Reply("One");
        await Until(() => agent.Sent.Count == 2);
        agent.Reply("Two");
        await Until(() => agent.Sent.Count == 3);

        Assert.That(agent.Sent.Select(s => s.Substring(s.IndexOf('\n') + 1)), Is.EqualTo(new[] { "Hello Momo", "Second", "Third" }));
    }

    [Test]
    public async Task Transcribing_RunsWhileTheAgentWorks_AndWhileTheVoiceSpeaks()
    {
        Create(withVoice: true);
        await Say(OneSecond);
        speechToText.Holds = true;

        microphone.Detect(OneSecond, 16000);
        Step();

        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));
        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Idle), "the agent still thinks, nothing plays");
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Busy));
        speechToText.Release();
    }

    [Test]
    public async Task MessageQueue_AMessageWaitsUntilItsAnalysisIsIn_EvenIfALaterOneIsComplete()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.HoldsRecognitions = true;
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        microphone.Detect(OneSecond, 16000);
        Step();
        speechToText.ReleaseOldest("First");
        await Until(() => speechToText.Requests == 2);
        speechToText.ReleaseOldest("Second");

        await Until(() => Quiet(PipelineComponent.SpeechToText));
        Assert.That(agent.Sent, Is.Empty, "the first has its text, but not its analysis; the second must not overtake it");
        Assert.That(Status.WaitingBefore(PipelineComponent.Agent), Is.Zero, "incomplete entries are not counted");
        voiceAnalysisServer.ReleaseOldest(FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f));
        await Until(() => agent.Sent.Count == 1);
        voiceAnalysisServer.ReleaseOldest(FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f));
        agent.Reply("Hi!");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(agent.Sent.Select(s => s.Substring(s.IndexOf('\n') + 1)), Is.EqualTo(new[] { "First", "Second" }));
    }

    [Test]
    public async Task Transcribing_AFailedUtterance_IsDropped_AndTheNextOneGoesOn()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        Create();
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        microphone.Detect(OneSecond, 16000);
        Step();

        speechToText.ReleaseOldest(null);
        await Until(() => Status.Line.IsError && speechToText.Requests == 2);
        Assert.That(Status.Line.Text, Is.EqualTo(PipelineStatus.TranscriptionFailed));
        speechToText.ReleaseOldest("Second");
        await Until(() => agent.Sent.Count == 1);

        Assert.That(agent.Sent[0], Does.EndWith("\nSecond"));
        Assert.That(Status.Line, Is.EqualTo(("", false)), "the next transcription succeeded");
    }

    [Test]
    public async Task Analysing_Fails_TheEntryCompletesWithoutIt_AndTheConversationGoesOn()
    {
        LogAssert.Expect(LogType.Error, new Regex("Voice analysis server: "));
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = null;

        await Say(OneSecond);

        Assert.That(agent.Sent, Is.EqualTo(new[] { "cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello Momo" }));
        Assert.That(pipeline.VoiceEmotion, Is.Null);
        Assert.That(pipeline.LastRecognition, Is.Null);
        Assert.That(Status.StateOf(PipelineComponent.VoiceAnalysis), Is.EqualTo(ComponentState.Failed));
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.AnalysisFailed, true)));
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));
    }

    [Test]
    public async Task Failure_TheRedClearsAfterAFewSeconds()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        Create();
        speechToText.Transcript = null;
        await Say(OneSecond);
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Failed));

        pipeline.Update(PipelineStatus.FailureSeconds);

        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Idle));
        Assert.That(Status.Line, Is.EqualTo(("", false)));
    }

    // Load: several utterances in quick succession (#136)

    // One second of a synthetic voice: a sine tone of its own pitch.
    static float[] Voice(int index)
    {
        var samples = new float[16000];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = 0.3f * Mathf.Sin(2 * Mathf.PI * (200 + 100 * index) * i / 16000f);
        return samples;
    }

    [Test]
    public async Task Load_FiveVoicesInRapidOrder_AreAllTranscribed_AnsweredInOrder_AndPassedToSpeaking()
    {
        Create(withVoiceAnalysisServer: true, withVoice: true);
        speechToText.Holds = true;

        for (var i = 1; i <= 5; i++)
            microphone.Detect(Voice(i), 16000);
        Step();
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Busy));
        Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.EqualTo(4), "the other four wait in the stt queue while the first is transcribed");
        Assert.That(Status.WaitingBefore(PipelineComponent.VoiceAnalysis), Is.EqualTo(0).Or.EqualTo(4), "the analysis works through its own queue");

        for (var i = 1; i <= 5; i++)
        {
            speechToText.ReleaseOldest("Voice " + i);
            await Until(() => speechToText.Requests == Mathf.Min(i + 1, 5) && Status.StateOf(PipelineComponent.SpeechToText) == (i < 5 ? ComponentState.Busy : ComponentState.Idle));
        }
        Assert.That(speechToText.Requests, Is.EqualTo(5));
        await Until(() => Quiet(PipelineComponent.VoiceAnalysis));

        for (var i = 1; i <= 5; i++)
        {
            await Until(() => agent.Sent.Count == i);
            agent.Reply("Answer " + i);
            await Until(() => voice.Replies.Count == i || i > 1);
        }
        for (var i = 1; i <= 5; i++)
        {
            await Until(() => voice.Replies.Count >= i);
            voice.Replies[i - 1].Outcome = SpeechOutcome.Done;
            Step();
        }
        await Until(() => Quiet(PipelineComponent.Tts) && AgentFree);

        Assert.That(agent.Sent.Select(m => m.Substring(m.IndexOf('\n') + 1)), Is.EqualTo(new[] { "Voice 1", "Voice 2", "Voice 3", "Voice 4", "Voice 5" }));
        Assert.That(voice.Replies.Select(r => r.Arrivals.Last()), Is.EqualTo(new[] { "Answer 1", "Answer 2", "Answer 3", "Answer 4", "Answer 5" }));
        Assert.That(Log.Count(l => l.StartsWith("Momo: ")), Is.EqualTo(5));
    }

    [Test]
    public async Task Load_FiveVoices_WhileTheFirstIsBeingTranscribed_ReachTheSttQueue()
    {
        Create();
        speechToText.Holds = true;

        microphone.Detect(Voice(1), 16000);
        Step();
        for (var i = 2; i <= 5; i++)
        {
            microphone.Detect(Voice(i), 16000);
            Step();
            Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.EqualTo(i - 1), $"utterance {i} joined the queue");
        }
        speechToText.Holds = false;
        speechToText.Release();
        await Until(() => speechToText.Requests == 5 && Quiet(PipelineComponent.SpeechToText));
    }

    [Test]
    public async Task Speaking_ThreeAnswersInTheSpeechQueue_AreAllSpoken_InOrder()
    {
        Create(withVoice: true);
        for (var i = 1; i <= 3; i++)
            pipeline.SendText("Question " + i);
        for (var i = 1; i <= 3; i++)
        {
            await Until(() => agent.Sent.Count == i);
            agent.Reply("Answer " + i);
        }
        await Until(() => AgentFree);
        Assert.That(voice.Replies, Has.Count.EqualTo(1), "the first is being spoken");
        Assert.That(Status.WaitingBefore(PipelineComponent.Tts), Is.EqualTo(2));

        for (var i = 1; i <= 3; i++)
        {
            await Until(() => voice.Replies.Count == i);
            voice.Replies[i - 1].Outcome = SpeechOutcome.Done;
        }
        await Until(() => Quiet(PipelineComponent.Tts));

        Assert.That(voice.Replies.Select(r => r.Arrivals.Last()), Is.EqualTo(new[] { "Answer 1", "Answer 2", "Answer 3" }));
        Assert.That(voice.Replies.All(r => r.IsComplete), Is.True);
    }

    // Sequential turns: the old workflow, one component at a time

    [Test]
    public async Task Sequential_TranscribingAndAnalysingRunTogether_ThenTheAgent_ThenTheSpeech_ThenListeningAgain()
    {
        Create(withVoiceAnalysisServer: true, withVoice: true, sequentialTurns: true);
        speechToText.Holds = true;
        voiceAnalysisServer.HoldsRecognitions = true;

        microphone.Detect(OneSecond, 16000);
        await Until(() => speechToText.Requests == 1 && voiceAnalysisServer.Requests == 1);
        Assert.That(Status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Busy));
        Assert.That(Status.StateOf(PipelineComponent.VoiceAnalysis), Is.EqualTo(ComponentState.Busy));
        Assert.That(pipeline.TurnRunning, Is.True);
        speechToText.ReleaseOldest("Hello");
        voiceAnalysisServer.ReleaseOldest(FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f));
        await Until(() => agent.Sent.Count == 1);
        agent.Reply("Hi!");
        await Until(() => voice.Replies.Count == 1);
        Assert.That(pipeline.TurnRunning, Is.True, "until the reply has been spoken");
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        await Until(() => !pipeline.TurnRunning);

        Assert.That(pipeline.InputClosed, Is.False);
    }

    [Test]
    public async Task Sequential_WhatIsSaidDuringTheTurn_IsNotHeard_SoNoQueueHoldsMoreThanOneEntry()
    {
        Create(withVoice: true, sequentialTurns: true);
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        Step();

        microphone.Detect(OneSecond, 16000);
        microphone.Detect(OneSecond, 16000);
        Step();

        Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.Zero);
        speechToText.Holds = false;
        speechToText.Release();
        await Until(() => agent.Sent.Count == 1);
        Assert.That(speechToText.Requests, Is.EqualTo(1));
        agent.Reply("Hi!");
        await Until(() => voice.Replies.Count == 1);
        microphone.Detect(OneSecond, 16000);
        Step();
        Assert.That(speechToText.Requests, Is.EqualTo(1), "not during the speech either");
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        await Until(() => !pipeline.TurnRunning);

        await Say(OneSecond);
        Assert.That(speechToText.Requests, Is.EqualTo(2), "listening again");
    }

    [Test]
    public async Task Sequential_ATypedMessage_IsRefusedDuringTheTurn_AndAcceptedAfterIt()
    {
        Create(withVoice: true, sequentialTurns: true);
        pipeline.Mode = InteractionMode.Text;
        Step();

        Assert.That(pipeline.SendText("One"), Is.True);
        Assert.That(pipeline.SendText("Two"), Is.False);
        await Until(() => agent.Sent.Count == 1);
        agent.Reply("Hi!");
        await Until(() => !pipeline.TurnRunning);

        Assert.That(pipeline.SendText("Two"), Is.True);
    }

    [Test]
    public async Task Sequential_SwitchedOnWhileBusy_ClosesTheInputUntilTheTurnIsOver()
    {
        Create(withVoice: true);
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        Step();
        Assert.That(pipeline.InputClosed, Is.False, "parallel: the input stays open");

        pipeline.SequentialTurns = true;

        Assert.That(pipeline.InputClosed, Is.True);
        microphone.Detect(OneSecond, 16000);
        Step();
        Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.Zero, "not heard any more");
        speechToText.Holds = false;
        speechToText.Release();
        await Until(() => agent.Sent.Count == 1);
        agent.Reply("Hi!");
        await Until(() => voice.Replies.Count == 1);
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        await Until(() => !pipeline.InputClosed);
    }

    [Test]
    public void Sequential_SwitchedOffDuringATurn_OpensTheInputAtOnce()
    {
        Create(withVoice: true, sequentialTurns: true);
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        Step();
        Assert.That(pipeline.InputClosed, Is.True);

        pipeline.SequentialTurns = false;

        Assert.That(pipeline.InputClosed, Is.False);
        Assert.That(pipeline.SequentialTurns, Is.False);
    }

    [Test]
    public void Sequential_ChangingIt_IsLoggedAtLevelLog()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            Create();
            pipeline.SequentialTurns = true;
            pipeline.SequentialTurns = true;
            pipeline.SequentialTurns = false;
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        Assert.That(lines.Where(l => l.Contains("sequential turns")), Is.EqualTo(new[] { "Pipeline: sequential turns on", "Pipeline: sequential turns off" }));
    }

    [Test]
    public void EmotionalReaction_IsOnAtStart_AndEverySwitchIsLogged()
    {
        var lines = new List<string>();
        var before = XrClawConfig.Current;
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            Create(emotionalReaction: true);
            Assert.That(pipeline.EmotionalReaction, Is.True);
            pipeline.EmotionalReaction = false;
            pipeline.EmotionalReaction = true;
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        Assert.That(lines.Where(l => l.Contains("emotional reaction")), Is.EqualTo(new[] { "Affect: emotional reaction off", "Affect: emotional reaction on" }));
    }

    [Test]
    public async Task EmotionalReactionOn_TheCueCarriesAgentMood_TrustAtRest()
    {
        Create(emotionalReaction: true);
        speechToText.Transcript = "Hello Momo";

        await Say(OneSecond);

        StringAssert.Contains("\"agent_mood\":{\"category\":\"trust\",", agent.Sent[0]);
    }

    [Test]
    public async Task Parallel_IsTheDefault_AnUtteranceDuringTheTurnIsQueued()
    {
        Create(withVoice: true);
        speechToText.Holds = true;
        microphone.Detect(OneSecond, 16000);
        microphone.Detect(OneSecond, 16000);
        Step();

        Assert.That(Status.WaitingBefore(PipelineComponent.SpeechToText), Is.EqualTo(1));
        Assert.That(pipeline.TurnRunning, Is.False);
        speechToText.Holds = false;
        speechToText.Release();
        speechToText.Release();
        await Until(() => Quiet(PipelineComponent.SpeechToText));
    }

    // Steering (ADR 0016)

    [Test]
    public async Task Steering_AMessageThatWaitsWhileTheAgentUsesATool_IsSteeredIntoTheRun()
    {
        Create();
        agent.Connect();
        await Say(OneSecond);
        agent.StartRun();
        agent.Activity = AgentActivity.LookingUp;
        speechToText.Transcript = "Not Kiel, Hamburg";

        await Say(OneSecond);

        Assert.That(agent.Sent, Has.Count.EqualTo(2));
        Assert.That(agent.Sent[1], Does.EndWith("\nNot Kiel, Hamburg"));
        Assert.That(Log.Last(), Is.EqualTo("unknown voice: Not Kiel, Hamburg"));
    }

    [Test]
    public async Task Steering_AMessageThatWaitsWhileTheAgentThinks_WaitsForTheRunToEnd()
    {
        Create();
        agent.Connect();
        await Say(OneSecond);
        agent.StartRun();
        speechToText.Transcript = "Not Kiel, Hamburg";

        await Say(OneSecond);
        Assert.That(agent.Sent, Has.Count.EqualTo(1));
        agent.Reply("Kiel is sunny.");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello Momo", "Momo: Kiel is sunny.", "unknown voice: Not Kiel, Hamburg" }));
    }

    // The agent run

    [Test]
    public async Task AgentRun_ShowsWhatTheAgentDoes_AndFailsWithTheActivityThatFailed()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create();
        agent.Connect();
        pipeline.SendText("Weather?");
        await Until(() => agent.Sent.Count == 1);
        agent.StartRun();
        agent.Activity = AgentActivity.LookingUp;
        Step();
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));
        Assert.That(Status.Activity, Is.EqualTo(AgentActivity.LookingUp));

        agent.Fail("tool broke");
        Step();

        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Failed));
        Assert.That(Status.Activity, Is.EqualTo(AgentActivity.LookingUp), "the failed icon still shows the activity");
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.WorkingFailed, true)));
    }

    [TestCase(AgentActivity.Thinking, "Thinking failed (LLM error)")]
    [TestCase(AgentActivity.LookingUp, "Working failed (tool error)")]
    [TestCase(AgentActivity.Remembering, "Remembering failed (memory error)")]
    public async Task AgentRun_Failure_NamesTheActivityThatFailed(AgentActivity activity, string text)
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create();
        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 1);
        agent.StartRun();
        agent.Activity = activity;

        agent.Fail("broke");
        Step();

        Assert.That(Status.Line, Is.EqualTo((text, true)));
    }

    [Test]
    public async Task AgentRun_AfterAFailure_TheNextMessageGoesOn_AndSuccessClearsTheRed()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create();
        pipeline.SendText("First");
        pipeline.SendText("Second");
        await Until(() => agent.Sent.Count == 1);
        agent.Fail("broke");
        await Until(() => agent.Sent.Count == 2);
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));

        await Reply("Hi!");

        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Idle));
        Assert.That(Status.Line, Is.EqualTo(("", false)));
    }

    // The reply and the voice (#30, ADR 0012, ADR 0014)

    [Test]
    public async Task Reply_IsSpokenWithAWaitingSnippet_InVoiceModeOnly()
    {
        Create(withVoice: true);

        pipeline.SendText("Hello");
        await Until(() => voice.Replies.Count == 1);
        Assert.That(voice.Replies.Single().WithWaitingSnippet, Is.True);
        await Reply("Hi!");
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        pipeline.Mode = InteractionMode.Text;
        await Until(() => !pipeline.Switching);
        pipeline.SendText("Hello again");
        await Until(() => agent.Sent.Count == 2);
        await Reply("Hi again!");

        Assert.That(voice.Replies, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Reply_TheHoldingRemarkIsShownAndSpokenAtOnce_AndTheRestOfTheReplyAfterIt()
    {
        Create(withVoice: true);
        pipeline.SendText("Weather?");
        await Until(() => voice.Replies.Count == 1);

        agent.Stream("Let me look that up.");
        Step();
        Assert.That(voice.Replies[0].Arrivals, Is.EqualTo(new[] { "Let me look that up." }));
        Assert.That(voice.Replies[0].IsComplete, Is.False);
        Assert.That(Log.Last(), Is.EqualTo("Momo: Let me look that up."), "shown before the reply is complete");
        await Reply("Let me look that up.\n\nIt is sunny.");
        Step();

        Assert.That(voice.Replies[0].Arrivals, Is.EqualTo(new[] { "Let me look that up.", "Let me look that up.\n\nIt is sunny." }));
        Assert.That(voice.Replies[0].IsComplete, Is.True);
        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Weather?", "Momo: Let me look that up.\n\nIt is sunny." }));
    }

    [Test]
    public async Task Reply_EveryDeltaGoesOnToTheVoice_AndIsShownAsOneEntry()
    {
        Create(withVoice: true);
        pipeline.SendText("Weather?");
        await Until(() => voice.Replies.Count == 1);

        agent.Stream("It is sunny in Kiel. ");
        Step();
        agent.Stream("It is sunny in Kiel. No rain all day long. ");
        Step();
        await Reply("It is sunny in Kiel. No rain all day long. Enjoy!");
        Step();

        Assert.That(voice.Replies[0].Arrivals, Is.EqualTo(new[]
        {
            "It is sunny in Kiel. ", "It is sunny in Kiel. No rain all day long. ", "It is sunny in Kiel. No rain all day long. Enjoy!",
        }));
        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Weather?", "Momo: It is sunny in Kiel. No rain all day long. Enjoy!" }));
    }

    [Test]
    public async Task Reply_StreamBreaks_KeepsWhatWasShownAndSpoken_WithAnError()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create(withVoice: true);
        pipeline.SendText("Weather?");
        await Until(() => voice.Replies.Count == 1);

        agent.Stream("It is sunny in Kiel. No rain");
        agent.Fail("OpenClaw's reply broke off.");
        await Until(() => AgentFree);
        Step();

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Weather?", "Momo: It is sunny in Kiel. No rain", "Error: OpenClaw's reply broke off." }));
        Assert.That(voice.Replies[0].Arrivals, Is.EqualTo(new[] { "It is sunny in Kiel. No rain" }));
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Failed));
    }

    [Test]
    public async Task Reply_IsShownWithoutMarkdownAndEmoji()
    {
        Create(withVoice: true);
        pipeline.SendText("Rain?");
        await Until(() => agent.Sent.Count == 1);

        await Reply("**No rain** this afternoon, only 10°C. 🙂");

        Assert.That(Log.Last(), Is.EqualTo("Momo: No rain this afternoon, only 10°C."));
    }

    [Test]
    public async Task Reply_InTextMode_IsNotSpoken()
    {
        Create(withVoice: true);
        pipeline.Mode = InteractionMode.Text;
        Step();
        pipeline.SendText("Weather?");
        await Until(() => agent.Sent.Count == 1);

        await Reply("Let me look. Sunny.");

        Assert.That(Log.Last(), Is.EqualTo("Momo: Let me look. Sunny."));
        Assert.That(voice.Replies, Is.Empty);
    }

    [Test]
    public async Task Reply_AfterASwitchOfTheMode_IsSpokenInFull_BeforeTheSwitchIsOver()
    {
        Create(withVoice: true);
        pipeline.SendText("Weather?");
        await Until(() => voice.Replies.Count == 1);

        pipeline.Mode = InteractionMode.Text;
        await Reply("Sunny.");
        Step();

        Assert.That(voice.Replies.Single().Outcome, Is.EqualTo(SpeechOutcome.Waiting));
        Assert.That(pipeline.Switching, Is.True);
        voice.Replies.Single().Outcome = SpeechOutcome.Done;
        Step();
        Step();
        Assert.That(pipeline.Switching, Is.False);
        Assert.That(Status.Line, Is.EqualTo(("", false)));
    }

    // The TTS

    [Test]
    public async Task Speaking_IsBusyWhileTheReplyIsSpoken_AndIdleOnceItHasBeenPlayed()
    {
        Create(withVoice: true);
        pipeline.SendText("Hello");
        await Until(() => voice.Replies.Count == 1);
        await Reply("Hi!");
        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Idle), "nothing plays yet");

        voice.Replies[0].Outcome = SpeechOutcome.Speaking;
        Step();
        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Busy), "the first piece plays");

        voice.Replies[0].Outcome = SpeechOutcome.Done;
        Step();

        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Idle));
        Assert.That(Status.Line, Is.EqualTo(("", false)));
    }

    [Test]
    public async Task Speaking_TheVoiceFails_TheComponentIsRed_AndTheNextReplyIsTried()
    {
        LogAssert.Expect(LogType.Error, new Regex("Voice output: "));
        Create(withVoice: true);
        pipeline.SendText("One");
        pipeline.SendText("Two");
        await Until(() => voice.Replies.Count == 1);
        agent.Reply("First");
        await Until(() => agent.Sent.Count == 2);
        Assert.That(Status.WaitingBefore(PipelineComponent.Tts), Is.EqualTo(1), "waits for the first to be spoken");

        voice.Replies[0].Outcome = SpeechOutcome.Failed;
        Step();
        Step();

        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.SpeakingFailed, true)));
        Assert.That(voice.Replies, Has.Count.EqualTo(2));
        voice.Replies[1].Outcome = SpeechOutcome.Speaking;
        Step();
        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Busy), "the next reply is spoken");
        Assert.That(Status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy), "the agent is not held up");
    }

    [Test]
    public async Task Speaking_AStoppedReply_SaysItWasInterrupted()
    {
        Create(withVoice: true);
        pipeline.SendText("Hello");
        await Until(() => voice.Replies.Count == 1);
        await Reply("Hi!");

        voice.Replies[0].Outcome = SpeechOutcome.Speaking;
        voice.Replies[0].Stop();
        Step();

        Assert.That(Status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Failed));
        Assert.That(Status.Line, Is.EqualTo((PipelineStatus.Interrupted, true)));
    }

    [Test]
    public async Task Speaking_RepliesWaitInTheSpeechQueue_AndAreSpokenInOrder()
    {
        Create(withVoice: true);
        pipeline.SendText("One");
        pipeline.SendText("Two");
        pipeline.SendText("Three");
        await Until(() => voice.Replies.Count == 1);
        agent.Reply("First");
        await Until(() => agent.Sent.Count == 2);
        agent.Reply("Second");
        await Until(() => agent.Sent.Count == 3);
        Assert.That(Status.WaitingBefore(PipelineComponent.Tts), Is.EqualTo(2));
        Assert.That(Status.Line, Is.EqualTo((string.Format(PipelineStatus.WaitingToBeSpoken, 2), false)));

        voice.Replies[0].Outcome = SpeechOutcome.Done;
        await Until(() => voice.Replies.Count == 2);

        Assert.That(voice.Replies[1].Arrivals, Is.EqualTo(new[] { "Second" }));
    }

    // Emotion and user of an utterance (ADR 0010)

    [Test]
    public async Task Utterance_ShowsItsEmotionAndTheBeginningOfItsSentence_ButKeepsThemOutOfTheLog()
    {
        Create(withVoiceAnalysisServer: true);
        speechToText.Transcript = "Hello there, this sentence is longer than the context";

        await Say(OneSecond);

        Assert.That(Log, Is.EqualTo(new[] { "unknown voice: Hello there, this sentence is longer than the context" }));
        Assert.That((pipeline.VoiceEmotion.pleasure, pipeline.VoiceEmotion.arousal, pipeline.VoiceEmotion.dominance), Is.EqualTo((0.9f, 0.8f, 0.7f)));
        Assert.That(pipeline.VoiceEmotionContext, Is.EqualTo("Hello there, this sentence is ..."));
        Assert.That(pipeline.LastUtteranceSeconds, Is.EqualTo(1f));
    }

    [Test]
    public async Task Utterance_WithoutTranscript_KeepsTheLastEmotion_ButShowsWhatWasRecognized()
    {
        Create(withVoiceAnalysisServer: true);
        speechToText.Transcript = "Hello there";
        await Say(OneSecond);
        await Reply("Hi!");
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(-0.4f, 0.8f, 0.7f, ("Jane", 0.71f));
        speechToText.Transcript = "";

        await Say(new float[8000]);

        Assert.That(pipeline.VoiceEmotion.pleasure, Is.EqualTo(0.9f));
        Assert.That(pipeline.VoiceEmotionContext, Is.EqualTo("Hello there"));
        Assert.That(pipeline.LastRecognition.matches[0].user, Is.EqualTo("Jane"));
        Assert.That(pipeline.LastUtteranceSeconds, Is.EqualTo(0.5f));
        Assert.That(pipeline.UserRecognition.User, Is.Null, "only speech decides who the user is");
    }

    [Test]
    public async Task Utterance_WithoutTranscript_LogsTheVoiceAnalysisResult_ToCompareWithTheEmptyTranscript()
    {
        using var logged = new LoggedLines();
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(-0.4f, 0.8f, 0.7f, ("Jane", 0.71f));
        speechToText.Transcript = "";

        await Say(OneSecond);

        var line = logged.Lines.Single(l => l.StartsWith("Pipeline: analysis of utterance 1 is in"));
        StringAssert.Contains("pleasure -0.40, arousal 0.80, dominance 0.70, best match Jane 0.71", line);
    }

    [Test]
    public async Task Utterance_UnknownVoice_CollectsItsVoiceprint()
    {
        // 1 s is too short to recognize Jane, so the voice stays unknown.
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f));

        await Say(OneSecond);

        Assert.That(pipeline.UserRecognition.CollectedVoiceprints, Is.EqualTo(1));
        Assert.That(Log[0], Is.EqualTo("unknown voice: Hello Momo"));
    }

    [Test]
    public async Task Utterance_SureMatch_NamesTheUser_SaysTheyHaveTakenOver_AndStoresTheVoiceprint()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f), ("Anna", 0.12f));
        speechToText.Transcript = "Hello there";

        await Say(TwoSeconds);

        Assert.That(Log, Is.EqualTo(new[] { "Jane: Hello there" }));
        Assert.That(agent.Sent[0], Is.EqualTo("cue: {\"speaker\":\"Jane\",\"conversation_start\":\"Jane\",\"voice_emotion\":{\"pleasure\":0.9,\"arousal\":0.8,\"dominance\":0.7},\"camera\":\"off\"}\nHello there"));
        Assert.That(voiceAnalysisServer.Stored, Is.EqualTo(new[] { ("Jane", 1) }));
    }

    [Test]
    public async Task Utterance_AnotherUser_NamesTheNewUser()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f));
        speechToText.Transcript = "Hello there";
        await Say(TwoSeconds);
        await Reply("Hi Jane!");
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Bob", 0.71f));
        speechToText.Transcript = "My turn";

        await Say(TwoSeconds);

        Assert.That(Log, Is.EqualTo(new[] { "Jane: Hello there", "Momo: Hi Jane!", "Bob: My turn" }));
        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"Bob\",\"conversation_start\":\"Bob\",\"voice_emotion\":{\"pleasure\":0.9,\"arousal\":0.8,\"dominance\":0.7},\"camera\":\"off\"}\nMy turn"));
        Assert.That(pipeline.UserRecognition.User, Is.EqualTo("Bob"));
    }

    // The utterance log (#236)

    [Test]
    public async Task UtteranceLog_AnUtterance_IsLoggedWithItsVoiceprint_Matches_Speaker_AndWords()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f), ("Anna", 0.12f));
        speechToText.Transcript = "Hello there";

        await Say(TwoSeconds);

        var record = voiceAnalysisServer.Logged.Single();
        Assert.That((record.time, record.seconds), Is.EqualTo((time.ToString("o"), 2f)));
        Assert.That((record.speaker, record.zone, record.text), Is.EqualTo(("Jane", "Sure", "Hello there")));
        Assert.That(record.voiceprint, Is.EqualTo(new[] { 0.6f, 0.8f }));
        Assert.That(record.matches.Select(m => (m.user, m.score)), Is.EqualTo(new[] { ("Jane", 0.71f), ("Anna", 0.12f) }));
    }

    [Test]
    public async Task UtteranceLog_AStoring_IsLoggedWithTheStoredAndRejectedVoiceprints()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f), ("Anna", 0.12f));
        speechToText.Transcript = "Hello there";

        await Say(TwoSeconds);

        await Until(() => voiceAnalysisServer.LoggedStores.Count == 1);
        var store = voiceAnalysisServer.LoggedStores.Single();
        Assert.That((store.time, store.kind, store.speaker), Is.EqualTo((time.ToString("o"), "store", "Jane")));
        Assert.That(store.stored, Is.EqualTo(new[] { new[] { 0.6f, 0.8f } }));
        Assert.That(store.rejected, Is.Empty);
    }

    [Test]
    public async Task UtteranceLog_AnUnknownVoice_IsHeldBackUntilItsSpeakerConsents()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.2f));
        speechToText.Transcript = "I'm Jane";
        await Say(OneSecond);
        await Reply("Nice to meet you.");
        await Say(new float[8000]);
        Assert.That(voiceAnalysisServer.Logged, Is.Empty);

        agent.ReportUser("Jane", true);

        await Until(() => voiceAnalysisServer.Logged.Count == 2);
        Assert.That(voiceAnalysisServer.Logged.Select(r => (r.speaker, r.zone, r.seconds)), Is.EqualTo(new[] { ("Jane", "Below", 1f), ("Jane", "Below", 0.5f) }));
    }

    [Test]
    public async Task UtteranceLog_AnUnknownVoice_IsNeverLogged_IfItsSpeakerRefuses()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.2f));
        speechToText.Transcript = "I'm Max, please don't";
        await Say(OneSecond);
        await Reply("Hello, who are you?");
        await Say(new float[8000]);

        agent.ReportUser("Max", false);
        await Reply("All right, Max.");
        await Say(TwoSeconds);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
    }

    [Test]
    public async Task UtteranceLog_DiscardingTheCollectedVoiceprintsByHand_DropsTheHeldBackUtterances()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.2f));
        await Say(OneSecond);

        pipeline.UserRecognition.Discard();
        agent.ReportUser("Jane", true);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
    }

    [Test]
    public async Task UtteranceLog_AKnownSpeaker_EndsTheHeldBackUtterances()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.2f));
        speechToText.Transcript = "Hello";
        await Say(OneSecond);
        await Reply("Hello, who are you?");
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Anna", 0.71f));
        await Say(TwoSeconds);

        agent.ReportUser("Max", true);

        Assert.That(voiceAnalysisServer.Logged.Select(r => r.speaker), Is.EqualTo(new[] { "Anna" }));
    }

    [Test]
    public async Task UtteranceLog_WithoutTranscript_IsNotLogged()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f));
        speechToText.Transcript = "";

        await Say(OneSecond);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
    }

    [Test]
    public async Task UtteranceLog_Off_SendsNothing()
    {
        var before = XrClawConfig.Current;
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logUtterances\": false }", out _);
        try
        {
            Create(withVoiceAnalysisServer: true);
            speechToText.Transcript = "Hello there";

            await Say(TwoSeconds);

            Assert.That(voiceAnalysisServer.Logged, Is.Empty);
        }
        finally
        {
            XrClawConfig.Current = before;
        }
    }

    [Test]
    public async Task UtteranceLog_AFailingServer_OnlyWarns_AndTheMessageGoesOn()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.71f));
        voiceAnalysisServer.LogFails = true;
        LogAssert.Expect(LogType.Warning, new Regex("Voice analysis server: Logging the utterance failed"));

        await Say(TwoSeconds);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
        Assert.That(agent.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UtteranceLog_AFailedAnalysis_LogsNothing()
    {
        LogAssert.Expect(LogType.Error, new Regex("Voice analysis server: "));
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = null;

        await Say(OneSecond);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
    }

    [Test]
    public async Task UtteranceLog_AGuest_IsNotLogged()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Jane", 0.2f));
        speechToText.Transcript = "I'm Max, please don't";
        await Say(OneSecond);
        await Reply("All right, Max.");
        agent.ReportUser("Max", false);

        await Say(TwoSeconds);

        Assert.That(voiceAnalysisServer.Logged, Is.Empty);
    }

    [Test]
    public async Task Report_WithoutConsent_MakesTheUserAGuest()
    {
        Create();
        pipeline.SendText("I'm Max, please don't");
        await Until(() => agent.Sent.Count == 1);
        agent.ReportUser("Max", false);
        await Reply("All right, Max.");

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(Log.Last(), Is.EqualTo("guest: Hello"));
        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"guest\",\"camera\":\"off\"}\nHello"));
    }

    [Test]
    public async Task Report_WithConsent_StoresTheCollectedVoiceprintsForTheUser()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Bob", 0.2f));
        speechToText.Transcript = "I'm Jane";
        await Say(OneSecond);
        Assert.That(voiceAnalysisServer.Stored, Is.Empty);

        agent.ReportUser("Jane", true);

        Assert.That(voiceAnalysisServer.Stored, Is.EqualTo(new[] { ("Jane", 1) }));
        Assert.That(pipeline.UserRecognition.SpeakerCue, Is.EqualTo("Jane"));
    }

    [Test]
    public async Task SendText_AfterALongSilence_AGuestIsAnUnknownVoiceAgain()
    {
        Create();
        pipeline.SendText("I'm Max, please don't");
        await Until(() => agent.Sent.Count == 1);
        agent.ReportUser("Max", false);
        await Reply("All right, Max.");
        time += TimeSpan.FromMinutes(6);

        pipeline.SendText("Hello");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"conversation_start\":\"after 6 min\",\"camera\":\"off\"}\nHello"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Utterance_AfterALongSilence_AGuestIsAnUnknownVoiceAgain_AlsoWithoutVoiceRecognition(bool voiceAnalysisServerFails)
    {
        Create(withVoiceAnalysisServer: voiceAnalysisServerFails);
        if (voiceAnalysisServerFails)
        {
            voiceAnalysisServer.Recognition = null;
            LogAssert.Expect(LogType.Error, new Regex("Voice analysis server: "));
        }
        pipeline.SendText("I'm Max, please don't");
        await Until(() => agent.Sent.Count == 1);
        agent.ReportUser("Max", false);
        await Reply("All right, Max.");
        time += TimeSpan.FromMinutes(6);

        await Say(OneSecond);

        Assert.That(agent.Sent[1], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"conversation_start\":\"after 6 min\",\"camera\":\"off\"}\nHello Momo"));
    }

    // Shared workspace cues and utterance-time attention (#220, ADR 0021)

    [Test]
    public async Task WorkspaceCue_WhenEmptyAndNoTarget_CueLineIsUnchanged()
    {
        workspace = new FakeWorkspaceCueSource();
        Create();

        await Say(OneSecond);

        Assert.That(agent.Sent[0], Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello Momo"));
    }

    [Test]
    public async Task WorkspaceCue_UtteranceAttention_SurvivesLoweringHandAndLookingAwayBeforeSttFinishes()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("project-notes", "Project Notes"));
        workspace.Items.Add(new WorkspaceCueItem("budget", "Q3 Budget"));
        Create();
        speechToText.Holds = true;
        speechToText.Transcript = "Change this section";

        // User starts speaking while pointing at one item and looking at another (dwelling >= 250ms).
        microphone.State = ListeningState.HearingSpeech;
        workspace.PointingAt = "project-notes";
        workspace.LookingAt = "budget";
        pipeline.Update(Pipeline.AttentionDwellSeconds);

        // User lowers their hand and looks back at Momo before speech ends and before STT finishes.
        workspace.PointingAt = null;
        workspace.LookingAt = null;
        Step();

        microphone.State = ListeningState.Listening;
        Step();
        microphone.Detect(OneSecond, 16000);
        Step();

        Assert.That(agent.Sent, Is.Empty);
        speechToText.Release();
        await Until(() => agent.Sent.Count == 1);

        Assert.That(agent.Sent[0], Is.EqualTo(
            "cue: {\"speaker\":\"unknown voice\",\"workspace\":[{\"id\":\"project-notes\",\"title\":\"Project Notes\"},{\"id\":\"budget\",\"title\":\"Q3 Budget\"}],\"pointing_at\":\"project-notes\",\"looking_at\":\"budget\",\"camera\":\"off\"}\nChange this section"));
    }

    [Test]
    public async Task WorkspaceCue_DuringUtterance_KeepsLastNonNullPointingAndLookingTargetsSeparately()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("notes", "Notes"));
        workspace.Items.Add(new WorkspaceCueItem("budget", "Budget"));
        workspace.Items.Add(new WorkspaceCueItem("chart", "Chart"));
        Create();

        microphone.State = ListeningState.HearingSpeech;
        workspace.PointingAt = "notes";
        workspace.LookingAt = "chart";
        pipeline.Update(Pipeline.AttentionDwellSeconds);

        workspace.PointingAt = "budget";
        workspace.LookingAt = null;
        pipeline.Update(Pipeline.AttentionDwellSeconds);

        microphone.State = ListeningState.Listening;
        Step();
        await Say(OneSecond);

        var (cue, _) = Cue.Split(agent.Sent[0]);
        Assert.That((string)cue["pointing_at"], Is.EqualTo("budget"));
        Assert.That((string)cue["looking_at"], Is.EqualTo("chart"));
    }

    [Test]
    public async Task WorkspaceCue_NextUtteranceWithoutTargeting_OmitsPreviousAttention()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("notes", "Notes"));
        Create();

        microphone.State = ListeningState.HearingSpeech;
        workspace.PointingAt = "notes";
        workspace.LookingAt = "notes";
        pipeline.Update(Pipeline.AttentionDwellSeconds);
        microphone.State = ListeningState.Listening;
        Step();
        await Say(OneSecond);
        await Reply("Updated.");

        workspace.PointingAt = null;
        workspace.LookingAt = null;
        microphone.State = ListeningState.HearingSpeech;
        Step();
        microphone.State = ListeningState.Listening;
        Step();
        await Say(OneSecond);

        var (secondCue, _) = Cue.Split(agent.Sent[1]);
        Assert.That(secondCue["pointing_at"], Is.Null);
        Assert.That(secondCue["looking_at"], Is.Null);
        Assert.That(secondCue["workspace"], Is.Not.Null);
    }

    [Test]
    public async Task WorkspaceCue_BriefPointingOrGazeSweepBelowDwellThreshold_DoesNotLatch()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("notes", "Notes"));
        workspace.Items.Add(new WorkspaceCueItem("budget", "Budget"));
        Create();

        microphone.State = ListeningState.HearingSpeech;
        workspace.PointingAt = "notes";
        workspace.LookingAt = "budget";
        pipeline.Update(0.10f);
        pipeline.Update(0.10f); // total 0.20s < 0.25s dwell threshold
        workspace.PointingAt = null;
        workspace.LookingAt = null;
        Step();
        microphone.State = ListeningState.Listening;
        Step();
        await Say(OneSecond);

        var (cue, _) = Cue.Split(agent.Sent[0]);
        Assert.That(cue["pointing_at"], Is.Null, "brief pointing sweep under 250ms must not latch");
        Assert.That(cue["looking_at"], Is.Null, "brief gaze sweep under 250ms must not latch");
    }

    [Test]
    public async Task WorkspaceCue_BriefGlanceAtSecondItem_DoesNotOverwriteLatchedTarget()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("notes", "Notes"));
        workspace.Items.Add(new WorkspaceCueItem("budget", "Budget"));
        Create();

        microphone.State = ListeningState.HearingSpeech;
        workspace.PointingAt = "notes";
        workspace.LookingAt = "notes";
        pipeline.Update(Pipeline.AttentionDwellSeconds);

        // Brief sweep across "budget" (< 250ms) before speech ends
        workspace.PointingAt = "budget";
        workspace.LookingAt = "budget";
        pipeline.Update(0.10f);
        workspace.PointingAt = null;
        workspace.LookingAt = null;
        Step();
        microphone.State = ListeningState.Listening;
        Step();
        await Say(OneSecond);

        var (cue, _) = Cue.Split(agent.Sent[0]);
        Assert.That((string)cue["pointing_at"], Is.EqualTo("notes"));
        Assert.That((string)cue["looking_at"], Is.EqualTo("notes"));
    }

    [Test]
    public async Task WorkspaceCue_TypedMessage_IncludesCurrentWorkspaceAndAttention()
    {
        workspace = new FakeWorkspaceCueSource();
        workspace.Items.Add(new WorkspaceCueItem("notes", "Notes"));
        workspace.PointingAt = "notes";
        Create();

        pipeline.SendText("Summarize this");
        await Until(() => agent.Sent.Count == 1);

        Assert.That(agent.Sent[0], Is.EqualTo(
            "cue: {\"speaker\":\"unknown voice\",\"workspace\":[{\"id\":\"notes\",\"title\":\"Notes\"}],\"pointing_at\":\"notes\",\"camera\":\"off\"}\nSummarize this"));
    }

    // Speech reports (#140)

    // The speech reports of the cue of the message sent n-th, as "reply|outcome|spoken|reason" lines.
    string[] Reports(int n) =>
        ((JArray)Cue.Split(agent.Sent[n]).cue["speech_reports"] ?? new JArray())
            .Select(r => $"{(string)r["reply"]}|{(string)r["outcome"]}|{(string)r["spoken"]}|{(string)r["reason"]}").ToArray();

    // Sends a message, has the agent reply to it and the voice end that reply with the given outcome, then sends a second message.
    async Task SpokenThenSend(string reply, SpeechOutcome outcome, string spoken = "", string reason = null)
    {
        pipeline.SendText("Question");
        await Until(() => agent.Sent.Count == 1);
        await Reply(reply);
        await Until(() => voice.Replies.Count == 1);
        var spokenReply = voice.Replies.Last();
        spokenReply.SpokenSoFar = spoken;
        spokenReply.FailureReason = reason;
        spokenReply.Outcome = outcome;
        Step();
        pipeline.SendText("Next");
        await Until(() => agent.Sent.Count == 2);
    }

    [Test]
    public async Task SpeechReports_AReplySpokenInFull_IsReportedOnTheNextMessage()
    {
        Create(withVoice: true);

        await SpokenThenSend("Sure, I can help you with that.", SpeechOutcome.Done);

        Assert.That(Reports(0), Is.Empty);
        Assert.That(Reports(1), Is.EqualTo(new[] { "Sure, I can help you with|done||" }));
    }

    [Test]
    public async Task SpeechReports_AFailedReply_IsReportedWithWhatWasSpokenAndTheReason()
    {
        LogAssert.Expect(LogType.Error, new Regex("Voice output"));
        Create(withVoice: true);

        await SpokenThenSend("The weather today is sunny.", SpeechOutcome.Failed, "The weather", "timeout");

        Assert.That(Reports(1), Is.EqualTo(new[] { "The weather today is sunny.|failed|The weather|timeout" }));
    }

    [Test]
    public async Task SpeechReports_AnInterruptedReply_IsReportedWithWhatWasSpoken()
    {
        Create(withVoice: true);

        await SpokenThenSend("Let me explain how this works.", SpeechOutcome.Stopped, "Let me");

        Assert.That(Reports(1), Is.EqualTo(new[] { "Let me explain how this works.|interrupted|Let me|" }));
    }

    [Test]
    public async Task SpeechReports_AreReportedOnce()
    {
        Create(withVoice: true);
        await SpokenThenSend("Sure, I can help.", SpeechOutcome.Done);
        await Reply("Okay.");

        pipeline.SendText("Third");
        await Until(() => agent.Sent.Count == 3);

        Assert.That(Reports(2), Is.Empty);
    }

    [Test]
    public async Task SpeechReports_AReplyStillSpokenWhenTheMessageGoesOut_IsReportedOnALaterMessage()
    {
        Create(withVoice: true);
        pipeline.SendText("Question");
        await Until(() => agent.Sent.Count == 1);
        await Reply("A long reply that is still spoken.");
        await Until(() => voice.Replies.Count == 1);
        voice.Replies[0].Outcome = SpeechOutcome.Speaking;
        pipeline.SendText("Next");
        await Until(() => agent.Sent.Count == 2);
        await Reply("Okay.");
        voice.Replies[0].Outcome = SpeechOutcome.Done;
        await Until(() => voice.Replies.Count == 2);
        voice.Replies[1].Outcome = SpeechOutcome.Done;
        Step();

        pipeline.SendText("Third");
        await Until(() => agent.Sent.Count == 3);

        Assert.That(Reports(1), Is.Empty);
        Assert.That(Reports(2), Is.EqualTo(new[] { "A long reply that is still|done||", "Okay.|done||" }));
    }

    [Test]
    public async Task SpeechReports_TheMessageIsNotSent_TheyStayPending()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        Create(withVoice: true);
        await SpokenThenSend("Sure, I can help.", SpeechOutcome.Done);
        agent.Fail("OpenClaw request failed (500)");
        await Until(() => AgentFree);

        pipeline.SendText("Again");
        await Until(() => agent.Sent.Count == 3);

        Assert.That(Reports(1), Is.EqualTo(new[] { "Sure, I can help.|done||" }));
        Assert.That(Reports(2), Is.EqualTo(Reports(1)));
    }

    [Test]
    public async Task SpeechReports_AReplyCutOffByAModeSwitchTimeout_IsReportedAsInterrupted()
    {
        Create(withVoice: true);
        pipeline.SendText("Question");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Sure, I can help.");
        await Until(() => voice.Replies.Count == 1);
        voice.Replies[0].Outcome = SpeechOutcome.Speaking;
        voice.Replies[0].SpokenSoFar = "Sure";
        pipeline.Mode = InteractionMode.Text;
        LogAssert.Expect(LogType.Warning, new Regex("switch to Text mode timed out"));
        pipeline.Update(Pipeline.SwitchTimeoutSeconds + 1);

        pipeline.SendText("Next");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(Reports(1), Is.EqualTo(new[] { "Sure, I can help.|interrupted|Sure|" }));
    }

    [Test]
    public async Task SpeechReports_AMessageSteeredIntoARun_CarriesThem()
    {
        Create(withVoice: true);
        agent.Connect();
        pipeline.SendText("Question");
        await Until(() => agent.Sent.Count == 1);
        await Reply("Sure, I can help.");
        await Until(() => voice.Replies.Count == 1);
        voice.Replies[0].Outcome = SpeechOutcome.Speaking;
        pipeline.SendText("Look it up");
        await Until(() => agent.Sent.Count == 2);
        agent.StartRun();
        agent.Activity = AgentActivity.LookingUp;
        voice.Replies[0].Outcome = SpeechOutcome.Done;
        Step();

        pipeline.SendText("Not Kiel, Hamburg");
        await Until(() => agent.Sent.Count == 3);

        Assert.That(Reports(2), Is.EqualTo(new[] { "Sure, I can help.|done||" }));
    }

    // Voice emotion cue (#45)

    [Test]
    public async Task VoiceEmotionCue_AnalysedUtterance_IncludesVoiceEmotionInCueLine()
    {
        Create(withVoiceAnalysisServer: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(-0.426f, 0.714f, -0.001f);
        speechToText.Transcript = "I am fine";

        await Say(OneSecond);

        Assert.That(agent.Sent, Is.EqualTo(new[]
        {
            "cue: {\"speaker\":\"unknown voice\",\"voice_emotion\":{\"pleasure\":-0.43,\"arousal\":0.71,\"dominance\":0.0},\"camera\":\"off\"}\nI am fine",
        }));
    }

    [Test]
    public async Task VoiceEmotionCue_TypedMessageOpeningAndAbsentAnalysis_OmitVoiceEmotion()
    {
        Create(withVoiceAnalysisServer: true, openAtStart: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.5f, 0.4f, 0.3f);
        await pipeline.StartAsync(openAtStart: true);
        await Until(() => agent.Sent.Count == 1);
        await Reply("Hello!");

        pipeline.SendText("Typed hello");
        await Until(() => agent.Sent.Count == 2);

        Assert.That(Cue.Split(agent.Sent[0]).cue["voice_emotion"], Is.Null, "opening omits voice_emotion");
        Assert.That(Cue.Split(agent.Sent[1]).cue["voice_emotion"], Is.Null, "typed message omits voice_emotion");

        pipeline.Dispose();
        Create(withVoiceAnalysisServer: false);
        speechToText.Transcript = "Spoken without analysis";
        await Say(OneSecond);

        Assert.That(Cue.Split(agent.Sent[2]).cue["voice_emotion"], Is.Null, "absent voice analysis omits voice_emotion");
    }

    [Test]
    public async Task Resonance_ARecognizedVoiceEmotion_MovesTheCurrentEmotion_AndLogsItsNorm()
    {
        using var logged = new LoggedLines();
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f);

        await Say(OneSecond);

        Assert.That(pipeline.Affect.Current, Is.Not.EqualTo(trust));
        // Trust (0.56, -0.175, 0.4875) moves 30 %, 30 %, 15 % of the way to the voice emotion, the mood 4.5 %, 4.5 %, 2.25 %.
        Assert.That(Vector3.Distance(pipeline.Affect.Current, new Vector3(0.662f, 0.1175f, 0.519375f)), Is.LessThan(0.001f), "the current emotion moves part way to the voice emotion");
        Assert.That(Vector3.Distance(pipeline.Affect.Mood, new Vector3(0.5753f, -0.131125f, 0.49228125f)), Is.LessThan(0.001f), "the mood is pulled by MoodPull of that");
        Assert.That(logged.Lines.Single(l => l.StartsWith("Affect: resonance")), Does.Contain("norm 1.39").And.Contain("applied"));
    }

    [Test]
    public async Task Resonance_AWeakVoiceEmotion_LeavesMomoUnchanged_AndLogsIgnored()
    {
        using var logged = new LoggedLines();
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.1f, 0.1f, 0.1f);

        await Say(OneSecond);

        Assert.That(pipeline.Affect.Current, Is.EqualTo(trust));
        Assert.That(logged.Lines.Single(l => l.StartsWith("Affect: resonance")), Does.Contain("ignored"));
    }

    [Test]
    public async Task Resonance_ANonFiniteVoiceEmotion_LeavesMomoUnchanged_AndLogsIgnored()
    {
        using var logged = new LoggedLines();
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, float.NaN, 0.7f);

        await Say(OneSecond);

        Assert.That(pipeline.Affect.Current, Is.EqualTo(trust));
        Assert.That(logged.Lines.Single(l => l.StartsWith("Affect: resonance")), Does.Contain("ignored").And.Contain("non-finite"));
    }

    [Test]
    public async Task Resonance_AFailedAnalysis_LeavesMomoUnchanged()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.Recognition = null;
        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "Voice analysis server: Voice analysis server is down");

        await Say(OneSecond);

        Assert.That(pipeline.Affect.Current, Is.EqualTo(trust));
    }

    [Test]
    public async Task Resonance_WithEmotionalReactionOff_LeavesMomoUnchanged()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        pipeline.EmotionalReaction = false;
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f);

        await Say(OneSecond);

        Assert.That(pipeline.Affect.Current, Is.EqualTo(trust));
    }

    [Test]
    public async Task Resonance_HappensWhenAnalysingFinishes_BeforeAnyReplyArrives()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        var trust = pipeline.Affect.Current;
        voiceAnalysisServer.HoldsRecognitions = true;
        microphone.Detect(OneSecond, 16000);
        await Until(() => voiceAnalysisServer.Requests == 1);
        Assert.That(pipeline.Affect.Current, Is.EqualTo(trust), "still analysing");

        voiceAnalysisServer.ReleaseOldest(FakeVoiceAnalysisServer.Recognized(-0.9f, 0.5f, -0.5f));
        await Until(() => Quiet(PipelineComponent.VoiceAnalysis));

        Assert.That(pipeline.Affect.Current, Is.Not.EqualTo(trust));
    }

    // Affect log (#255)

    [Test]
    public async Task AffectLog_RecordsResonanceWithOriginalClockAndState_EnrichedWithSpeakerAndTranscript()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Anna", 0.9f));
        speechToText.Holds = true;
        speechToText.Transcript = "I am thrilled!";

        microphone.Detect(new float[32000], 16000);
        await Until(() => Quiet(PipelineComponent.VoiceAnalysis));
        var clockAtResonance = pipeline.Affect.Clock;
        var currentAtResonance = pipeline.Affect.Current;
        Assert.That(pipeline.AffectLog.Entries, Is.Empty, "held until transcript and speaker are settled");

        pipeline.Update(5);   // engine clock advances before transcript arrives
        speechToText.Release();
        await Until(() => agent.Sent.Count == 1);

        Assert.That(pipeline.AffectLog.Entries.Count, Is.EqualTo(1));
        var entry = pipeline.AffectLog.Entries[0];
        Assert.That(entry.kind, Is.EqualTo(AffectLog.ResonanceKind));
        Assert.That(entry.applied, Is.True);
        Assert.That(entry.reason, Is.Null);
        Assert.That(entry.clock, Is.EqualTo(clockAtResonance).Within(1e-4));
        Assert.That(entry.current[0], Is.EqualTo(currentAtResonance.x).Within(1e-4f));
        Assert.That(entry.speaker, Is.EqualTo("Anna"));
        Assert.That(entry.transcript, Is.EqualTo("I am thrilled!"));
        Assert.That(entry.utteranceId, Is.GreaterThan(0));
    }

    [Test]
    public async Task AffectLog_LogsUnknownAndGuestWithTranscript_OnResonanceAndAutomaticImpulse()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.8f, 0.6f, 0.4f);
        speechToText.Transcript = "Hello from unknown";

        await Say(OneSecond);
        agent.ReportEmotion("joy", 0.75f);

        Assert.That(pipeline.AffectLog.Entries.Count, Is.EqualTo(2));
        Assert.That(pipeline.AffectLog.Entries[0].kind, Is.EqualTo(AffectLog.ResonanceKind));
        Assert.That(pipeline.AffectLog.Entries[0].speaker, Is.EqualTo("unknown"));
        Assert.That(pipeline.AffectLog.Entries[0].transcript, Is.EqualTo("Hello from unknown"));
        Assert.That(pipeline.AffectLog.Entries[1].kind, Is.EqualTo(AffectLog.AutomaticImpulseKind));
        Assert.That(pipeline.AffectLog.Entries[1].speaker, Is.EqualTo("unknown"));
        Assert.That(pipeline.AffectLog.Entries[1].transcript, Is.EqualTo("Hello from unknown"));
        Assert.That(pipeline.AffectLog.Entries[1].category, Is.EqualTo("joy"));
        Assert.That(pipeline.AffectLog.Entries[1].intensity, Is.EqualTo(0.75f).Within(1e-4f));
        Assert.That(pipeline.AffectLog.Entries[1].applied, Is.True);

        await Reply("Hi!");
        pipeline.Mode = InteractionMode.Text;
        await Until(() => !pipeline.Switching);
        pipeline.SendText("Typed by guest");
        await Until(() => agent.Sent.Count == 2);
        agent.ReportEmotion("sadness", 0.5f);

        var last = pipeline.AffectLog.Entries[pipeline.AffectLog.Entries.Count - 1];
        Assert.That(last.kind, Is.EqualTo(AffectLog.AutomaticImpulseKind));
        Assert.That(last.speaker, Is.EqualTo("guest"));
        Assert.That(last.transcript, Is.EqualTo("Typed by guest"));
    }

    [Test]
    public async Task AffectLog_WithEmotionalReactionOff_LogsIgnoredResonanceAutomaticAndArtificialImpulses()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        pipeline.EmotionalReaction = false;
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, 0.8f, 0.7f, ("Anna", 0.9f));
        speechToText.Transcript = "Control condition";

        await Say(new float[32000]);
        agent.ReportEmotion("anger", 0.8f);
        pipeline.Impulse(new Vector3(0.5f, 0.5f, 0.5f), 0.6f, "Artificial impulse (joy)", "joy");

        Assert.That(pipeline.AffectLog.Entries.Select(e => e.kind), Is.EqualTo(new[]
        {
            AffectLog.EmotionalReactionKind,
            AffectLog.ResonanceKind,
            AffectLog.AutomaticImpulseKind,
            AffectLog.ArtificialImpulseKind,
        }));
        foreach (var e in pipeline.AffectLog.Entries.Skip(1))
        {
            Assert.That(e.reacting, Is.False);
            Assert.That(e.applied, Is.False);
            Assert.That(e.reason, Is.EqualTo(AffectLog.ReactionOffReason));
        }
        Assert.That(pipeline.AffectLog.Entries[1].speaker, Is.EqualTo("Anna"));
        Assert.That(pipeline.AffectLog.Entries[1].transcript, Is.EqualTo("Control condition"));
    }

    [Test]
    public async Task AffectLog_RecordsEmptyTranscriptAndNonFiniteAndBelowThresholdResonance()
    {
        Create(withVoiceAnalysisServer: true, emotionalReaction: true);
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.9f, float.NaN, 0.7f);
        speechToText.Transcript = "";

        microphone.Detect(OneSecond, 16000);
        await Until(() => Quiet(PipelineComponent.SpeechToText) && Quiet(PipelineComponent.VoiceAnalysis));

        Assert.That(pipeline.AffectLog.Entries.Count, Is.EqualTo(1));
        var nonFinite = pipeline.AffectLog.Entries[0];
        Assert.That(nonFinite.kind, Is.EqualTo(AffectLog.ResonanceKind));
        Assert.That(nonFinite.applied, Is.False);
        Assert.That(nonFinite.reason, Is.EqualTo(AffectLog.NonFiniteReason));
        Assert.That(nonFinite.voiceEmotion, Is.Null, "non-finite values are omitted for valid JSON");
        Assert.That(nonFinite.transcript, Is.EqualTo(""));

        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.05f, 0.05f, 0.05f);
        speechToText.Transcript = "Calm words";
        await Say(OneSecond);

        var weak = pipeline.AffectLog.Entries[1];
        Assert.That(weak.applied, Is.False);
        Assert.That(weak.reason, Is.EqualTo(AffectLog.BelowThresholdReason));
        Assert.That(weak.transcript, Is.EqualTo("Calm words"));
    }

    [Test]
    public void AffectLog_RecordsStartResetClockTemperamentCurrentSetAndHalfLives()
    {
        Create(withVoiceAnalysisServer: false, emotionalReaction: true);

        pipeline.RecordAffectStart();
        pipeline.ResetAffect();
        pipeline.SetAffectPaused(true);
        pipeline.Affect.Speed = 10;
        pipeline.CommitAffectSpeed();
        pipeline.Affect.Temperament = new Vector3(0.2f, 0.3f, 0.4f);
        pipeline.CommitTemperament();
        pipeline.Affect.CurrentHalfLife = 12;
        pipeline.CommitHalfLives();
        pipeline.EmotionalReaction = false;
        pipeline.Affect.Current = new Vector3(-0.1f, -0.2f, -0.3f);
        pipeline.CommitCurrentEmotion();

        Assert.That(pipeline.AffectLog.Entries.Select(e => e.kind), Is.EqualTo(new[]
        {
            AffectLog.StartKind,
            AffectLog.ResetKind,
            AffectLog.ClockKind,
            AffectLog.ClockKind,
            AffectLog.TemperamentKind,
            AffectLog.HalfLivesKind,
            AffectLog.EmotionalReactionKind,
            AffectLog.ClockKind,   // Off ended the pause
            AffectLog.CurrentSetKind,
        }));
    }
}
