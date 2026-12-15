using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public class AgentVoiceTests
{
    GameObject sphere;
    EmotionSmiley smiley;
    FakeTextToSpeech tts;
    AgentVoice voice;

    [SetUp]
    public void SetUp()
    {
        sphere = CreateVoice<FakeTextToSpeech>(out smiley, out tts, out voice);
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.Destroy(sphere);

    /// <summary>A voice with a smiley for its tone, speaking through a <typeparamref name="T"/>; configure tts before use.</summary>
    internal static GameObject CreateVoice<T>(out EmotionSmiley smiley, out T tts, out AgentVoice voice) where T : MonoBehaviour, ITextToSpeech
    {
        // Configure the components while inactive so Awake sees the test setup.
        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.SetActive(false);
        smiley = sphere.AddComponent<EmotionSmiley>();
        var json = File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"));
        TestUtil.SetField(smiley, "facesJson", new TextAsset(json));
        TestUtil.SetField(smiley, "textureWidth", 256);
        tts = sphere.AddComponent<T>();
        voice = sphere.AddComponent<AgentVoice>();
        TestUtil.SetField(voice, "smiley", smiley);
        TestUtil.SetField(voice, "waitingSnippetDelay", 0f);
        TestUtil.SetField(voice, "waitingSnippetDelayVariation", 0f);
        sphere.SetActive(true);
        return sphere;
    }

    string[] Requested => tts.Requests.Select(r => r.text).ToArray();

    async Task Played(ISpokenReply reply)
    {
        reply.Complete();
        await TestUtil.WaitUntil(() => reply.Outcome != SpeechOutcome.Waiting && reply.Outcome != SpeechOutcome.Speaking);
    }

    // SpeechStream

    [Test]
    public void SpeechStream_ReadReturnsWrittenSamplesThenSilence()
    {
        var stream = new SpeechStream();
        stream.Write(new[] { 0.1f, 0.2f, 0.3f }, 3);

        var buffer = new float[2];
        stream.Read(buffer);
        Assert.That(buffer, Is.EqualTo(new[] { 0.1f, 0.2f }));
        stream.Read(buffer);
        Assert.That(buffer, Is.EqualTo(new[] { 0.3f, 0f }));
        Assert.That(stream.Available, Is.Zero);
        Assert.That(stream.Written, Is.EqualTo(3));
    }

    // Issue #27: silence filled in while no samples were available is played too, so the speech ends later.
    [Test]
    public void SpeechStream_End_CountsTheSilenceFilledIn()
    {
        var stream = new SpeechStream();
        stream.Write(new[] { 0.1f, 0.2f, 0.3f }, 3);
        stream.Read(new float[5]);
        stream.Write(new[] { 0.4f, 0.5f }, 2);
        stream.Read(new float[5]);

        Assert.That(stream.Written, Is.EqualTo(5));
        Assert.That(stream.End, Is.EqualTo(7));
    }

    [Test]
    public void SpeechStream_CancelCallsCancelledOnceAndCompletes()
    {
        var stream = new SpeechStream();
        var calls = 0;
        stream.Cancelled += () => calls++;

        stream.Cancel();
        stream.Cancel();

        Assert.That(calls, Is.EqualTo(1));
        Assert.That(stream.IsComplete, Is.True);
        Assert.That(stream.Error, Is.Null);
    }

    // A whole reply (#30, #35, #53)

    [Test]
    public async Task Reply_IsSpokenPieceByPieceAsItArrives_AndIsDoneWhenAllOfItIsPlayed()
    {
        var reply = voice.Reply(withWaitingSnippet: false);
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Waiting));

        reply.Arrived("Hi! It is");
        Assert.That(Requested, Is.EqualTo(new[] { "Hi!" }), "the first piece goes out at once");
        reply.Arrived("Hi! It is sunny in Kiel today. Enjoy");
        Assert.That(Requested, Is.EqualTo(new[] { "Hi!", "It is sunny in Kiel today." }));
        await Played(reply);

        Assert.That(Requested, Is.EqualTo(new[] { "Hi!", "It is sunny in Kiel today.", "Enjoy" }));
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Done));
        Assert.That(reply.SpokenSoFar, Is.EqualTo("Hi! It is sunny in Kiel today. Enjoy"));
    }

    // Bluetooth output reads ahead; what has not arrived by then is played as silence, a gap in the speech.
    [Test]
    public async Task Reply_AnIncompletePieceStartsOnlyOnceEnoughOfItHasArrived()
    {
        tts.Hold = true;
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("Hello there, this is a long piece.");
        var stream = tts.Requests[0].stream;
        stream.SetSampleRate(24000);

        stream.Write(new float[24000 / 5], 24000 / 5);   // 0.2 s: less than the prebuffer
        for (var i = 0; i < 5; i++)
            await Awaitable.NextFrameAsync();
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Waiting));

        stream.Write(new float[24000 / 2], 24000 / 2);
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking);
    }

    // #49: the holding remark is spoken while the tool runs, not only once the reply is complete.
    [Test]
    public async Task Reply_AHoldingRemarkIsSpokenBeforeTheReplyIsComplete()
    {
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("I'll check that online.");

        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking);
        Assert.That(reply.SpokenSoFar, Is.EqualTo("I'll check that online."));
        await TestUtil.WaitUntil(() => !voice.IsSpeaking);
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Speaking), "more may follow");
    }

    [Test]
    public async Task Reply_SpokenToTheEndBeforeItIsComplete_IsDoneWhenComplete()
    {
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("Hello there, nice to see you.");
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking && !voice.IsSpeaking);

        reply.Complete();

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Done));
    }

    [Test]
    public async Task Reply_IsSpokenWithoutMarkdownAndEmoji_AndSymbolsAreSpokenOut()
    {
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("**No rain** this afternoon, only 10°C. 🙂");
        await Played(reply);

        Assert.That(Requested, Is.EqualTo(new[] { "No rain this afternoon, only 10 degrees." }));
    }

    // #53: italics cut between pieces leave no * for the TTS.
    [Test]
    public async Task Reply_ItalicsSplitBetweenPieces_ReachTheVoiceWithoutAsterisks()
    {
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("*In italics. Then more text that goes on*");
        await Played(reply);

        Assert.That(Requested, Is.EqualTo(new[] { "In italics.", "Then more text that goes on" }));
    }

    // #157: the face is going to the destination, so the voice takes the category of the destination, not the
    // in-between point the smiley is at while it glides; and it takes it once per reply.
    [Test]
    public async Task Reply_IsSpokenInTheCategoryOfTheDestinationOfTheSmileyWhenItsFirstPieceArrives()
    {
        var plutchik = new EmotionTranslationPlutchik();
        plutchik.TryToPad("joy", out var joy);
        plutchik.TryToPad("sadness", out var sadness);
        smiley.TransitionTo(joy.x, joy.y, joy.z);   // the smiley is still at neutral
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("It is sunny in Kiel. ");
        smiley.TransitionTo(sadness.x, sadness.y, sadness.z);
        reply.Arrived("It is sunny in Kiel. No rain all day long. ");
        await Played(reply);

        Assert.That(tts.Requests, Has.Count.EqualTo(2));
        Assert.That(tts.Requests.Select(r => r.category), Is.All.EqualTo("joy"));
        Assert.That(tts.Requests.Select(r => r.intensity), Is.All.EqualTo(joy.magnitude).Within(1e-4f));
    }

    [Test]
    public async Task Reply_IsSpokenInTheCategoryOfTheEmotionModelOfTheSmiley()
    {
        smiley.EmotionModel = EmotionModel.Russell;
        new EmotionTranslationRussell().TryToPad("tense", out var tense);
        smiley.TransitionTo(tense.x, tense.y, tense.z);
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("It is sunny in Kiel.");
        await Played(reply);

        Assert.That(tts.Requests.Select(r => r.category), Is.EqualTo(new[] { "tense" }));
    }

    [TestCase(0f, 0f, 0f, 0f)]
    [TestCase(0.3f, 0f, 0f, 0.3f)]
    [TestCase(0.6f, 0.6f, 0.6f, 1f)]   // farther from neutral than 1: the intensity stops at 1
    public async Task Reply_IntensityIsTheDistanceOfTheDestinationFromNeutral_AtMostOne(float p, float a, float d, float intensity)
    {
        smiley.TransitionTo(p, a, d);
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("It is sunny in Kiel.");
        await Played(reply);

        Assert.That(tts.Requests.Select(r => r.intensity), Is.EqualTo(new[] { intensity }).Within(1e-4f));
    }

    // #30: the TTS server handles one request at a time.
    [Test]
    public async Task Reply_IsSynthesizedOnePieceAtATime()
    {
        tts.Hold = true;
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("First piece of it. The second piece of it.");
        await Awaitable.NextFrameAsync();
        Assert.That(Requested, Is.EqualTo(new[] { "First piece of it." }));
        tts.Finish(0);

        await TestUtil.WaitUntil(() => tts.Requests.Count == 2);
        Assert.That(Requested, Is.EqualTo(new[] { "First piece of it.", "The second piece of it." }));
        tts.Finish(1);
        await Played(reply);
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Done));
    }

    [Test]
    public async Task Reply_TheVoiceFails_TheReplyFails()
    {
        tts.Error = "TTS failed (500)";
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("Hi!");
        await Played(reply);

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Failed));
    }

    [Test]
    public async Task Reply_TheVoiceFails_TheReplyHasTheReasonOfTheFailure()
    {
        tts.Error = "TTS failed";
        tts.Reason = "timeout";
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("Hi!");
        await Played(reply);

        Assert.That(reply.FailureReason, Is.EqualTo("timeout"));
    }

    [Test]
    public async Task Reply_TheVoiceDoesNotFail_HasNoFailureReason()
    {
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("Hi!");
        await Played(reply);

        Assert.That(reply.FailureReason, Is.Null);
    }

    [Test]
    public void Reply_WithoutAnythingToSpeak_IsDoneWhenComplete()
    {
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("🙂");
        reply.Complete();

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Done));
        Assert.That(tts.Requests, Is.Empty);
    }

    // Stopping a reply (#53)

    [Test]
    public async Task Stop_EndsTheReplyAsStopped_AndCancelsAllOfItsSpeech()
    {
        tts.Hold = true;
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("First piece of it. The second piece of it.");
        tts.Finish(0);
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking);

        voice.Stop();

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Stopped));
        Assert.That(voice.IsSpeaking, Is.False);
        Assert.That(tts.Requests.Select(r => r.stream.IsComplete), Is.All.True);
        var requested = tts.Requests.Count;
        reply.Arrived("First piece of it. The second piece of it. A third piece of it.");
        reply.Complete();
        await Awaitable.NextFrameAsync();
        Assert.That(tts.Requests, Has.Count.EqualTo(requested), "nothing more is spoken");
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Stopped));
    }

    [Test]
    public async Task SpokenSoFar_IsEveryPieceThatStartedToPlay_AlsoOneThatWasCutOff()
    {
        tts.Hold = true;
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("It is **sunny** in Kiel. No rain all day long.");
        Assert.That(reply.SpokenSoFar, Is.Empty);
        tts.Finish(0);
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking);

        reply.Stop();

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Stopped));
        Assert.That(reply.SpokenSoFar, Is.EqualTo("It is sunny in Kiel."));
        Assert.That(voice.IsSpeaking, Is.False);
    }

    [Test]
    public async Task Stop_AReplyThatIsDone_StaysDone()
    {
        var reply = voice.Reply(withWaitingSnippet: false);
        reply.Arrived("Hi!");
        await Played(reply);

        voice.Stop();

        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Done));
    }

    [Test]
    public void Reply_ANewReply_StopsTheOneBefore()
    {
        var first = voice.Reply(withWaitingSnippet: false);
        first.Arrived("Hello there.");

        var second = voice.Reply(withWaitingSnippet: false);

        Assert.That(first.Outcome, Is.EqualTo(SpeechOutcome.Stopped));
        Assert.That(second.Outcome, Is.EqualTo(SpeechOutcome.Waiting));
    }

    // The waiting snippet

    static AudioClip Snippet(string name, float seconds = 0.3f) =>
        AudioClip.Create(name, (int)(24000 * seconds), 1, 24000, false);

    AudioSource Source => sphere.GetComponent<AudioSource>();

    [Test]
    public void Reply_WithWaitingSnippet_PlaysOneOfTheSnippets()
    {
        var snippets = new[] { Snippet("Hmm"), Snippet("OK") };
        TestUtil.SetField(voice, "waitingSnippets", snippets);

        voice.Reply(withWaitingSnippet: true);

        Assert.That(snippets, Does.Contain(Source.clip));
        Assert.That(voice.IsPlayingWaitingSnippet, Is.True);
        Assert.That(voice.IsSpeaking, Is.False);
    }

    [Test]
    public void Reply_WithoutWaitingSnippet_PlaysNone()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });

        voice.Reply(withWaitingSnippet: false);

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
    }

    [Test]
    public async Task WaitingSnippet_WithADelay_IsPlayedWhenTheDelayIsOver()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        TestUtil.SetField(voice, "waitingSnippetDelay", 0.2f);
        var start = Time.time;

        voice.Reply(withWaitingSnippet: true);

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
        await TestUtil.WaitUntil(() => voice.IsPlayingWaitingSnippet);
        Assert.That(Time.time - start, Is.GreaterThanOrEqualTo(0.2f));
    }

    [Test]
    public async Task WaitingSnippet_TheDelayVariesAtRandomWithinTheVariation()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        TestUtil.SetField(voice, "waitingSnippetDelay", 0.3f);
        TestUtil.SetField(voice, "waitingSnippetDelayVariation", 0.2f);

        var delays = new float[6];
        for (var i = 0; i < delays.Length; i++)
        {
            var start = Time.time;
            voice.Reply(withWaitingSnippet: true);
            await TestUtil.WaitUntil(() => voice.IsPlayingWaitingSnippet);
            delays[i] = Time.time - start;
            voice.Stop();
        }

        Assert.That(delays, Is.All.InRange(0.0999f, 0.6f), "0.1 to 0.5 s, plus a frame");
        Assert.That(delays.Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public async Task WaitingSnippet_SpeechWithinTheDelay_IsSpokenAtOnceWithoutASnippet()
    {
        var snippet = Snippet("Hmm");
        TestUtil.SetField(voice, "waitingSnippets", new[] { snippet });
        TestUtil.SetField(voice, "waitingSnippetDelay", 0.2f);
        var reply = voice.Reply(withWaitingSnippet: true);

        reply.Arrived("Hello.");
        await Played(reply);
        await Awaitable.WaitForSecondsAsync(0.3f);

        Assert.That(Source.clip, Is.Not.SameAs(snippet));
        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
    }

    [Test]
    public async Task WaitingSnippet_StopWithinTheDelay_CancelsIt()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        TestUtil.SetField(voice, "waitingSnippetDelay", 0.2f);
        voice.Reply(withWaitingSnippet: true);

        voice.Stop();
        await Awaitable.WaitForSecondsAsync(0.3f);

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
    }

    [Test]
    public void WaitingSnippet_IsNeverTheSameTwiceInARow()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm"), Snippet("OK"), Snippet("Well") });

        voice.Reply(withWaitingSnippet: true);
        for (var i = 0; i < 30; i++)
        {
            var before = Source.clip;
            voice.Reply(withWaitingSnippet: true);
            Assert.That(Source.clip, Is.Not.SameAs(before));
        }
    }

    [Test]
    public void WaitingSnippet_WithoutSnippets_NothingIsPlayed()
    {
        voice.Reply(withWaitingSnippet: true);

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
        Assert.That(Source.isPlaying, Is.False);
    }

    [Test]
    public void WaitingSnippet_SwitchedOff_NothingIsPlayed()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        TestUtil.SetField(voice, "playWaitingSnippets", false);

        voice.Reply(withWaitingSnippet: true);

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
        Assert.That(Source.isPlaying, Is.False);
    }

    // The waiting snippet and the spoken reply are logged at level LOG, for the log of the microphone to be read beside them.
    [Test]
    public async Task WaitingSnippet_AndTheSpokenReply_AreLoggedAtLevelLog()
    {
        var before = XrClawConfig.Current;
        var lines = new System.Collections.Generic.List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
            var reply = voice.Reply(withWaitingSnippet: true);
            reply.Arrived("Hello.");
            await Played(reply);
            voice.Reply(withWaitingSnippet: true);
            voice.Stop();
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        var order = new[] { "waiting snippet in", "waiting snippet \"Hmm\" plays", "a piece of the reply is spoken", "spoken in full", "stopped" };
        var at = -1;
        foreach (var expected in order)
        {
            var found = lines.FindIndex(at + 1, l => l.Contains(expected));
            Assert.That(found, Is.GreaterThan(at), $"\"{expected}\" comes after the line before it:\n{string.Join("\n", lines)}");
            at = found;
        }
    }

    [Test]
    public void WaitingSnippet_SwitchedOff_IsLogged()
    {
        var before = XrClawConfig.Current;
        var lines = new System.Collections.Generic.List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
        try
        {
            TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
            TestUtil.SetField(voice, "playWaitingSnippets", false);
            voice.Reply(withWaitingSnippet: true);
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }

        Assert.That(lines, Has.Some.Contains("no waiting snippet (switched off)"));
    }

    [Test]
    public async Task WaitingSnippet_StopsTheReplySpokenBefore()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        var before = voice.Reply(withWaitingSnippet: false);
        before.Arrived("Hello.");
        await TestUtil.WaitUntil(() => before.Outcome == SpeechOutcome.Speaking);

        voice.Reply(withWaitingSnippet: true);

        Assert.That(before.Outcome, Is.EqualTo(SpeechOutcome.Stopped));
        Assert.That(voice.IsSpeaking, Is.False);
        Assert.That(voice.IsPlayingWaitingSnippet, Is.True);
    }

    [Test]
    public async Task WaitingSnippet_SpeechDuringIt_StartsWhenItHasFinished()
    {
        var snippet = Snippet("Hmm");
        TestUtil.SetField(voice, "waitingSnippets", new[] { snippet });
        var reply = voice.Reply(withWaitingSnippet: true);

        reply.Arrived("Hello.");
        await Awaitable.NextFrameAsync();

        Assert.That(voice.IsPlayingWaitingSnippet, Is.True, "the snippet is not cut off");
        Assert.That(reply.Outcome, Is.EqualTo(SpeechOutcome.Waiting));
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Speaking);
        Assert.That(Source.clip, Is.Not.SameAs(snippet), "the speech follows");
        await Played(reply);
    }

    [Test]
    public void Stop_StopsAWaitingSnippet()
    {
        TestUtil.SetField(voice, "waitingSnippets", new[] { Snippet("Hmm") });
        voice.Reply(withWaitingSnippet: true);

        voice.Stop();

        Assert.That(voice.IsPlayingWaitingSnippet, Is.False);
    }
}

public class QwenTtsServerTTSTests
{
    const string PcmType = "audio/L16;rate=24000;channels=1";

    FakeHttpServer server;
    GameObject sphere;
    EmotionSmiley smiley;
    QwenTtsServerTTS tts;
    AgentVoice voice;

    [Serializable]
    class TtsRequest
    {
        public string text;
        public string instruct;
        public string model;
        public string speaker;
        public string language;
        public float speed;
        public float temperature;
    }

    [SetUp]
    public void SetUp()
    {
        server = new FakeHttpServer { ResponseData = Pcm(0f, 0.5f, -0.5f, 0.25f), ResponseContentType = PcmType };
        sphere = AgentVoiceTests.CreateVoice(out smiley, out tts, out voice);
        TestUtil.SetField(tts, "baseUrl", server.Url + "/");
        tts.Settings = new TtsSettings();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.Destroy(sphere);
        server.Dispose();
    }

    static byte[] Pcm(params float[] samples) =>
        samples.SelectMany(s => BitConverter.GetBytes((short)(s * 32767))).ToArray();

    static float[] ReadAll(SpeechStream stream)
    {
        var buffer = new float[stream.Available];
        stream.Read(buffer);
        return buffer;
    }

    [Test]
    public async Task Synthesize_PostsTextAndStyleInstructionToTtsAndStreamsPcm()
    {
        var stream = new SpeechStream();
        tts.Synthesize(stream, "Hello there.", "joy", 0.9f);
        await TestUtil.WaitUntil(() => stream.IsComplete);

        var request = server.LastRequest;
        Assert.That(request.Method, Is.EqualTo("POST"));
        Assert.That(request.Path, Is.EqualTo("/tts"));
        Assert.That(request.ContentType, Is.EqualTo("application/json"));
        var body = JsonUtility.FromJson<TtsRequest>(request.BodyText);
        Assert.That(body.text, Is.EqualTo("Hello there."));
        Assert.That(body.instruct, Is.EqualTo("Very joyful, happy and cheerful."));
        StringAssert.DoesNotContain("pleasure", request.BodyText);

        Assert.That(stream.Error, Is.Null);
        Assert.That(stream.SampleRate, Is.EqualTo(24000));
        Assert.That(ReadAll(stream), Is.EqualTo(new[] { 0f, 0.5f, -0.5f, 0.25f }).Within(1e-4f));
    }

    [Test]
    public async Task Synthesize_DispatchesActiveConfigurationValues()
    {
        var customSettings = new TtsSettings();
        customSettings.SelectModel("Qwen3-TTS 0.6B CustomVoice");
        customSettings.SelectSpeaker("ryan");
        customSettings.SelectLanguage("German");
        customSettings.SetSpeed(1.25f);
        customSettings.SetTemperature(0.65f);
        tts.Settings = customSettings;

        var stream = new SpeechStream();
        tts.Synthesize(stream, "Guten Tag.", "joy", 0.9f);
        await TestUtil.WaitUntil(() => stream.IsComplete);

        var request = server.LastRequest;
        var body = JsonUtility.FromJson<TtsRequest>(request.BodyText);
        Assert.That(body.text, Is.EqualTo("Guten Tag."));
        Assert.That(body.model, Is.EqualTo("mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit"));
        Assert.That(body.speaker, Is.EqualTo("ryan"));
        Assert.That(body.language, Is.EqualTo("german"));
        Assert.That(body.speed, Is.EqualTo(1.25f));
        Assert.That(body.temperature, Is.EqualTo(0.65f));
    }

    [Test]
    public async Task Synthesize_UnderTtsAuto_SendsTheSttLanguageAsVoiceLanguage()
    {
        var stt = new SttSettings();
        stt.SelectLanguage("French");
        var autoSettings = new TtsSettings(stt);
        autoSettings.SelectLanguage(TtsSettings.Auto);
        tts.Settings = autoSettings;

        var stream = new SpeechStream();
        tts.Synthesize(stream, "Bonjour.", "joy", 0.9f);
        await TestUtil.WaitUntil(() => stream.IsComplete);

        Assert.That(JsonUtility.FromJson<TtsRequest>(server.LastRequest.BodyText).language, Is.EqualTo("french"));
    }

    [Test]
    public void ComposeInstruction_CombinesSpeakingStyleModifierWithEmotionOn17B()
    {
        var composed = QwenTtsServerTTS.ComposeInstruction(
            "Qwen3-TTS 1.7B CustomVoice",
            "A warm and gentle companion.",
            "Joyful, happy and cheerful."
        );
        Assert.That(composed, Is.EqualTo("A warm and gentle companion. Joyful, happy and cheerful."));
    }

    [Test]
    public void ComposeInstruction_OmitsModifierOn06B()
    {
        var composed = QwenTtsServerTTS.ComposeInstruction(
            "Qwen3-TTS 0.6B CustomVoice",
            "A warm and gentle companion.",
            "Joyful, happy and cheerful."
        );
        Assert.That(composed, Is.EqualTo("Joyful, happy and cheerful."));
    }

    [Test]
    public void Settings_DefaultsToXrClawConfigCurrentTts()
    {
        var saved = XrClawConfig.Current;
        var go = new GameObject("FreshTTS");
        try
        {
            var custom = XrClawConfig.Parse("{ \"tts\": { \"speaker\": \"serena\" } }", out _);
            XrClawConfig.Current = custom;
            var fresh = go.AddComponent<QwenTtsServerTTS>();

            Assert.That(fresh.Settings, Is.SameAs(custom.Tts));
            Assert.That(fresh.Settings.Speaker, Is.EqualTo("serena"));
        }
        finally
        {
            XrClawConfig.Current = saved;
            UnityEngine.Object.Destroy(go);
        }
    }

    [Test]
    public void Instruction_MissingCategories_FallsBackToNeutral()
    {
        var empty = new TtsSettings.TtsDefaultsData { slightlyBelow = 0.5f, veryFrom = 0.85f, categories = null };
        Assert.That(QwenTtsServerTTS.Instruction("joy", 0.9f, empty), Is.EqualTo(QwenTtsServerTTS.FallbackNeutralInstruction));
    }

    [Test]
    public async Task Synthesize_SendsTheGatewayTokenAsABearerHeader()
    {
        var originalToken = Environment.GetEnvironmentVariable(TestUtil.TokenEnvVar);
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, "test-token");
        try
        {
            var stream = new SpeechStream();
            tts.Synthesize(stream, "Hello there.", "neutral", 0);
            await TestUtil.WaitUntil(() => stream.IsComplete);

            Assert.That(server.LastRequest.Authorization, Is.EqualTo("Bearer test-token"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, originalToken);
        }
    }

    [Test]
    public async Task Synthesize_HttpError_CompletesWithError()
    {
        server.ResponseData = null;
        server.ResponseContentType = "application/json";
        server.StatusCode = 400;
        server.ResponseBody = "{\"error\": \"empty text\"}";

        var stream = new SpeechStream();
        tts.Synthesize(stream, "", "neutral", 0);
        await TestUtil.WaitUntil(() => stream.IsComplete);

        StringAssert.Contains("400", stream.Error);
        StringAssert.Contains("empty text", stream.Error);
        Assert.That(stream.Available, Is.Zero);
    }

    [Test]
    public async Task Synthesize_NotPcm_CompletesWithError()
    {
        server.ResponseData = null;
        server.ResponseContentType = "application/json";

        var stream = new SpeechStream();
        tts.Synthesize(stream, "Hello.", "neutral", 0);
        await TestUtil.WaitUntil(() => stream.IsComplete);

        StringAssert.Contains("Content-Type", stream.Error);
    }

    [Test]
    public async Task Reply_IsSpokenThroughTheTtsServer_WithTheStyleInstructionOfTheSmileysEmotion()
    {
        new EmotionTranslationPlutchik().TryToPad("sadness", out var sadness);
        smiley.TransitionTo(sadness.x, sadness.y, sadness.z);
        var reply = voice.Reply(withWaitingSnippet: false);

        reply.Arrived("Hello there.");
        reply.Complete();
        await TestUtil.WaitUntil(() => reply.Outcome == SpeechOutcome.Done);

        var body = JsonUtility.FromJson<TtsRequest>(server.LastRequest.BodyText);
        Assert.That(body.text, Is.EqualTo("Hello there."));
        Assert.That(body.instruct, Is.EqualTo("Very sad and quiet."));   // the typical point of sadness is 0.90 from neutral
    }

    [Test]
    public void Synthesize_KeepsTheLastInstructionAndTheStartOfItsText()
    {
        tts.Synthesize(new SpeechStream(), "A text that is longer than the start the tab shows of it.", "anger", 0.6f);

        Assert.That(tts.LastInstruction, Is.EqualTo("Angry and annoyed."));
        Assert.That(tts.LastTextStart, Is.EqualTo("A text that is longer than the start the"));
    }

    [TestCase("joy", 0f, "Slightly joyful, happy and cheerful.")]
    [TestCase("joy", 0.49f, "Slightly joyful, happy and cheerful.")]
    [TestCase("joy", 0.5f, "Joyful, happy and cheerful.")]
    [TestCase("joy", 0.84f, "Joyful, happy and cheerful.")]
    [TestCase("joy", 0.85f, "Very joyful, happy and cheerful.")]
    [TestCase("joy", 1f, "Very joyful, happy and cheerful.")]
    [TestCase("trust", 0.83f, "Calm and relaxed.")]
    [TestCase("Trust", 0.83f, "Calm and relaxed.")]
    [TestCase("disgust", 0.42f, "Slightly disgusted.")]
    public void Instruction_WordsTheCategoryByTheIntensity(string category, float intensity, string expected)
    {
        Assert.That(QwenTtsServerTTS.Instruction(category, intensity), Is.EqualTo(expected));
    }

    [TestCase("neutral", 0f)]
    [TestCase("neutral", 1f)]
    [TestCase("tense", 1f)]   // a category of Russell's model: it has no wording yet (#169)
    [TestCase("", 0.5f)]
    public void Instruction_OfNeutralOrACategoryWithoutWording_IsTheEvenTone(string category, float intensity)
    {
        Assert.That(QwenTtsServerTTS.Instruction(category, intensity), Is.EqualTo("Neutral, even tone."));
    }

    [Test]
    public void Instruction_EveryPlutchikCategoryHasItsOwnWording()
    {
        foreach (var category in new EmotionTranslationPlutchik().Categories.Where(c => c != "neutral"))
            foreach (var intensity in new[] { 0.1f, 0.6f, 1f })
                Assert.That(QwenTtsServerTTS.Instruction(category, intensity), Is.Not.EqualTo("Neutral, even tone.").And.Not.Empty, category);
    }
}
