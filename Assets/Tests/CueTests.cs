using System;
using NUnit.Framework;

public class CueTests
{
    [Test]
    public void Message_PutsTheCueLineAboveTheTranscript()
    {
        Assert.That(Cue.Message("Hello", "Anna", "after 3 h"), Is.EqualTo("cue: {\"speaker\":\"Anna\",\"conversation_start\":\"after 3 h\",\"camera\":\"off\"}\nHello"));
        Assert.That(Cue.Message("Hello", "unknown voice"), Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"camera\":\"off\"}\nHello"));
        Assert.That(Cue.Message("", conversationStart: ConversationStart.AppStarted), Is.EqualTo("cue: {\"conversation_start\":\"app started\",\"camera\":\"off\"}\n"));
        Assert.That(Cue.Message("Hi"), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_SpokenLanguage_IsSentOnlyWhenGiven()
    {
        Assert.That(Cue.Message("Hallo", spokenLanguage: "German"), Is.EqualTo("cue: {\"spoken_language\":\"German\",\"camera\":\"off\"}\nHallo"));
        Assert.That(Cue.Message("Hallo", spokenLanguage: ""), Is.EqualTo("cue: {\"camera\":\"off\"}\nHallo"));
    }

    [Test]
    public void Message_Lesson_IsSentWhileOneRuns_AndOmittedOtherwise()
    {
        Assert.That(Cue.Message("Bonjour", lesson: new LessonCue("French", "B2")),
            Is.EqualTo("cue: {\"lesson\":{\"language\":\"French\",\"level\":\"B2\"},\"camera\":\"off\"}\nBonjour"));
        Assert.That(Cue.Message("Hi", lesson: null), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Split(Cue.Message("Hi", "Anna", lesson: new LessonCue("German", "C1"))).cue["lesson"]["language"].ToString(), Is.EqualTo("German"));
    }

    [Test]
    public void Message_Camera_SaysOffByDefault_AndOnOnlyWhenAsked()
    {
        Assert.That(Cue.Message("Hi"), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", camera: true), Is.EqualTo("cue: {\"camera\":\"on\"}\nHi"));
    }

    [Test]
    public void Message_SpeechReports_AreListedOldestFirst_WithOnlyTheirFields()
    {
        var reports = new[]
        {
            new SpeechReport("Sure, I can", "done"),
            new SpeechReport("The weather today is", "failed", "The weather", "timeout"),
            new SpeechReport("Let me explain how", "interrupted", "Let me"),
        };

        Assert.That(Cue.Message("Hi", speechReports: reports), Is.EqualTo(
            "cue: {\"speech_reports\":[{\"reply\":\"Sure, I can\",\"outcome\":\"done\"},"
            + "{\"reply\":\"The weather today is\",\"outcome\":\"failed\",\"spoken\":\"The weather\",\"reason\":\"timeout\"},"
            + "{\"reply\":\"Let me explain how\",\"outcome\":\"interrupted\",\"spoken\":\"Let me\"}],\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_NoSpeechReports_OmitsTheField()
    {
        Assert.That(Cue.Message("Hi", speechReports: new SpeechReport[0]), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", speechReports: null), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_VoiceEmotion_SerializesPadInCanonicalOrderRoundedToTwoDecimals()
    {
        var emotion = new VoiceAnalysisServer.Emotion { pleasure = -0.346f, arousal = 0.624f, dominance = -0.001f };

        var message = Cue.Message("I am fine", "Anna", voiceEmotion: emotion);

        Assert.That(message, Is.EqualTo(
            "cue: {\"speaker\":\"Anna\",\"voice_emotion\":{\"pleasure\":-0.35,\"arousal\":0.62,\"dominance\":0.0},\"camera\":\"off\"}\nI am fine"));
    }

    [Test]
    public void Message_VoiceEmotion_OmitsWhenNullOrNonFinite()
    {
        Assert.That(Cue.Message("Hi", voiceEmotion: null), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", voiceEmotion: new VoiceAnalysisServer.Emotion()), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", voiceEmotion: new VoiceAnalysisServer.Emotion { pleasure = 0.1f, arousal = float.NaN, dominance = 0.2f }),
            Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", voiceEmotion: new VoiceAnalysisServer.Emotion { pleasure = 0.1f, arousal = 0.2f, dominance = float.PositiveInfinity }),
            Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_AgentMood_SerializesCategoryAndAxesRoundedToTwoDecimals_NeverNegativeZero_AfterVoiceEmotion()
    {
        var emotion = new VoiceAnalysisServer.Emotion { pleasure = 0.1f, arousal = 0.2f, dominance = 0.3f };

        var message = Cue.Message("Hi", voiceEmotion: emotion, agentMood: new AgentMood("trust", 0.556f, -0.001f, -0.346f));

        Assert.That(message, Is.EqualTo(
            "cue: {\"voice_emotion\":{\"pleasure\":0.1,\"arousal\":0.2,\"dominance\":0.3},"
            + "\"agent_mood\":{\"category\":\"trust\",\"pleasure\":0.56,\"arousal\":0.0,\"dominance\":-0.35},\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_AgentMood_OmitsWhenNotGivenOrNonFinite()
    {
        Assert.That(Cue.Message("Hi", agentMood: null), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
        Assert.That(Cue.Message("Hi", agentMood: new AgentMood("trust", float.NaN, 0f, 0f)), Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_EscapesTheValues()
    {
        Assert.That(Cue.Message("Hi", "An\"na"), Is.EqualTo("cue: {\"speaker\":\"An\\\"na\",\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Split_GivesTheCueAndTheTranscript_WithAllItsLines()
    {
        var (cue, transcript) = Cue.Split(Cue.Message("Hello\ncue: {} is not a cue here", "Anna?", "after 1 day"));

        Assert.That((string)cue["speaker"], Is.EqualTo("Anna?"));
        Assert.That((string)cue["conversation_start"], Is.EqualTo("after 1 day"));
        Assert.That(transcript, Is.EqualTo("Hello\ncue: {} is not a cue here"));
        Assert.That(Cue.SpeakerOf(cue), Is.EqualTo("Anna"));
    }

    [Test]
    public void Split_WithoutACueLine_GivesTheWholeMessage()
    {
        Assert.That(Cue.Split("[Anna] Hello"), Is.EqualTo(((Newtonsoft.Json.Linq.JObject)null, "[Anna] Hello")));
        Assert.That(Cue.Split("cue: not json\nHello").transcript, Is.EqualTo("cue: not json\nHello"));
        Assert.That(Cue.SpeakerOf(null), Is.Null);
    }

    [Test]
    public void Split_OfACueLineAlone_GivesAnEmptyTranscript()
    {
        Assert.That(Cue.Split("cue: {\"conversation_start\":\"app started\"}").transcript, Is.Empty);
        Assert.That(Cue.Split(Cue.Message("", conversationStart: ConversationStart.AppStarted)).transcript, Is.Empty);
    }

    // Shared workspace summary and attention targets

    [Test]
    public void Message_WithWorkspaceAndAttention_SerializesCompactItemsAndBothTargets()
    {
        var items = new[]
        {
            new WorkspaceCueItem("project-notes", "Project Notes"),
            new WorkspaceCueItem("budget", "Q3 Budget"),
        };

        var message = Cue.Message("Change this", "Anna", workspace: items, pointingAt: "project-notes", lookingAt: "budget");

        Assert.That(message, Is.EqualTo(
            "cue: {\"speaker\":\"Anna\",\"workspace\":[{\"id\":\"project-notes\",\"title\":\"Project Notes\"},{\"id\":\"budget\",\"title\":\"Q3 Budget\"}],\"pointing_at\":\"project-notes\",\"looking_at\":\"budget\",\"camera\":\"off\"}\nChange this"));

        var (cue, transcript) = Cue.Split(message);
        Assert.That(transcript, Is.EqualTo("Change this"));
        Assert.That((string)cue["pointing_at"], Is.EqualTo("project-notes"));
        Assert.That((string)cue["looking_at"], Is.EqualTo("budget"));
        Assert.That(cue["workspace"].ToString(Newtonsoft.Json.Formatting.None),
            Is.EqualTo("[{\"id\":\"project-notes\",\"title\":\"Project Notes\"},{\"id\":\"budget\",\"title\":\"Q3 Budget\"}]"));
    }

    [Test]
    public void Message_OmitsEmptyOrNullWorkspaceAndAttentionFields()
    {
        Assert.That(
            Cue.Message("Hello", "Anna", workspace: System.Array.Empty<WorkspaceCueItem>(), pointingAt: "", lookingAt: null),
            Is.EqualTo("cue: {\"speaker\":\"Anna\",\"camera\":\"off\"}\nHello"));
        Assert.That(
            Cue.Message("Hi", workspace: null, pointingAt: null, lookingAt: ""),
            Is.EqualTo("cue: {\"camera\":\"off\"}\nHi"));
    }

    [Test]
    public void Message_IncludesOnlyPresentAttentionField()
    {
        Assert.That(
            Cue.Message("Look here", pointingAt: "notes"),
            Is.EqualTo("cue: {\"pointing_at\":\"notes\",\"camera\":\"off\"}\nLook here"));
        Assert.That(
            Cue.Message("What is that", lookingAt: "diagram"),
            Is.EqualTo("cue: {\"looking_at\":\"diagram\",\"camera\":\"off\"}\nWhat is that"));
    }

    // ConversationStart

    static readonly TimeSpan SilenceThreshold = TimeSpan.FromMinutes(5);

    [Test]
    public void ConversationStart_Of_BelowTheThreshold_IsNone()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromMinutes(4.9), SilenceThreshold), Is.Null);
    }

    [Test]
    public void ConversationStart_Of_AfterMinutes_SaysTheMinutes()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromMinutes(5), SilenceThreshold), Is.EqualTo("after 5 min"));
        Assert.That(ConversationStart.Of(TimeSpan.FromMinutes(42.4), SilenceThreshold), Is.EqualTo("after 42 min"));
    }

    [Test]
    public void ConversationStart_Of_AfterHours_SaysTheRoundedHours()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromMinutes(59.7), SilenceThreshold), Is.EqualTo("after 1 h"));
        Assert.That(ConversationStart.Of(TimeSpan.FromHours(3.2), SilenceThreshold), Is.EqualTo("after 3 h"));
    }

    [Test]
    public void ConversationStart_Of_AfterDays_SaysTheRoundedDays()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromHours(23.6), SilenceThreshold), Is.EqualTo("after 1 day"));
        Assert.That(ConversationStart.Of(TimeSpan.FromDays(2.6), SilenceThreshold), Is.EqualTo("after 3 days"));
    }

    [Test]
    public void ConversationStart_Of_ShortSilence_SaysAtLeastOneMinute()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromSeconds(10), TimeSpan.Zero), Is.EqualTo("after 1 min"));
    }

    [Test]
    public void ConversationStart_Of_NewUser_NamesThem()
    {
        Assert.That(ConversationStart.Of(TimeSpan.FromMinutes(1), SilenceThreshold, "Anna"), Is.EqualTo("Anna"));
        Assert.That(ConversationStart.Of(TimeSpan.FromDays(1), SilenceThreshold, "Anna"), Is.EqualTo("Anna, after 1 day"));
    }
}
