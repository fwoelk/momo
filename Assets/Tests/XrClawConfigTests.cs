using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class XrClawConfigTests
{
    string folder;

    [SetUp]
    public void SetUp()
    {
        folder = Path.Combine(Path.GetTempPath(), "xrclaw-config-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(folder, true);

    [Test]
    public void Parse_ReadsBothKeys()
    {
        var config = XrClawConfig.Parse("{ \"logLevel\": \"LOG\", \"recordAudio\": true }", out var problem);

        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Log));
        Assert.That(config.RecordAudio, Is.True);
        Assert.That(problem, Is.Null);
    }

    [Test]
    public void Parse_LogUtterances_IsOnWithoutTheKey_AndOffWhenSwitchedOff()
    {
        Assert.That(XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _).LogUtterances, Is.True);
        Assert.That(XrClawConfig.Parse("{ \"logUtterances\": false }", out _).LogUtterances, Is.False);
        Assert.That(XrClawConfig.Parse("{ \"logUtterances\": true }", out _).LogUtterances, Is.True);
    }

    [Test]
    public void Parse_LogAffect_IsOnWithoutTheKey_OffWhenFalse_AndWarnsWhenUnreadable()
    {
        Assert.That(XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out var okProblem).LogAffect, Is.True);
        Assert.That(okProblem, Is.Null);
        Assert.That(XrClawConfig.Parse("{ \"logAffect\": false }", out _).LogAffect, Is.False);
        Assert.That(XrClawConfig.Parse("{ \"logAffect\": true }", out _).LogAffect, Is.True);

        var invalid = XrClawConfig.Parse("{ \"logAffect\": \"no\" }", out var problem);
        Assert.That(invalid.LogAffect, Is.True);
        Assert.That(problem, Does.Contain("logAffect"));
    }

    [TestCase("ERROR", LogLevel.Error)]
    [TestCase("error", LogLevel.Error)]
    [TestCase("Warn", LogLevel.Warn)]
    [TestCase("log", LogLevel.Log)]
    public void Parse_LogLevel_IgnoresCase(string text, LogLevel expected)
    {
        var config = XrClawConfig.Parse("{ \"logLevel\": \"" + text + "\" }", out _);

        Assert.That(config.LogLevel, Is.EqualTo(expected));
    }

    [TestCase("{ \"environment\": \"dev\" }", AppEnvironment.Dev)]
    [TestCase("{ \"environment\": \"DEMO\" }", AppEnvironment.Demo)]
    public void Parse_Environment_IgnoresCase(string text, AppEnvironment expected)
    {
        var config = XrClawConfig.Parse(text, out var problem);

        Assert.That(config.Environment, Is.EqualTo(expected));
        Assert.That(problem, Is.Null);
    }

    [Test]
    public void Parse_WithoutEnvironment_HasNone()
    {
        var config = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out var problem);

        Assert.That(config.Environment, Is.Null);
        Assert.That(problem, Is.Null);
    }

    [TestCase("{ \"environment\": \"staging\" }")]
    [TestCase("{ \"environment\": 1 }")]
    public void Parse_UnknownEnvironment_HasNoneAndSaysSo(string text)
    {
        var config = XrClawConfig.Parse(text, out var problem);

        Assert.That(config.Environment, Is.Null);
        Assert.That(problem, Does.Contain("environment"));
    }

    [Test]
    public void Parse_EmptyObject_KeepsTheDefaults()
    {
        var config = XrClawConfig.Parse("{}", out var problem);

        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Warn));
        Assert.That(config.RecordAudio, Is.False, "the recordings hold the user's voice");
        Assert.That(problem, Is.Null);
    }

    [TestCase("DEBUG")]
    [TestCase("1")]
    [TestCase("42")]
    public void Parse_UnknownLogLevel_KeepsTheDefaultAndSaysSo(string text)
    {
        var config = XrClawConfig.Parse("{ \"logLevel\": \"" + text + "\", \"recordAudio\": true }", out var problem);

        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Warn));
        Assert.That(config.RecordAudio, Is.True, "the rest is read");
        Assert.That(problem, Does.Contain(text));
    }

    [TestCase("not json")]
    [TestCase("")]
    public void Parse_Broken_GivesTheDefaultsAndSaysSo(string json)
    {
        var config = XrClawConfig.Parse(json, out var problem);

        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Warn));
        Assert.That(config.RecordAudio, Is.False);
        Assert.That(problem, Is.Not.Null);
    }

    [Test]
    public void Load_ReadsTheFirstFileThatExists()
    {
        var first = Path.Combine(folder, "missing.json");
        var second = Path.Combine(folder, "second.json");
        var third = Path.Combine(folder, "third.json");
        File.WriteAllText(second, "{ \"logLevel\": \"ERROR\" }");
        File.WriteAllText(third, "{ \"logLevel\": \"LOG\" }");

        Assert.That(XrClawConfig.Load(first, second, third).LogLevel, Is.EqualTo(LogLevel.Error));
    }

    [Test]
    public void Load_WithoutFile_GivesTheDefaults()
    {
        var config = XrClawConfig.Load(Path.Combine(folder, "missing.json"));

        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Warn));
        Assert.That(config.RecordAudio, Is.False);
    }

    [Test]
    public void Load_RecordAudioOn_WarnsAtStartup()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(file, "{ \"recordAudio\": true }");
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("recordAudio is on"));

        Assert.That(XrClawConfig.Load(file).RecordAudio, Is.True);
    }

    [Test]
    public void Load_BrokenFile_LogsAWarning()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(file, "not json");
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("xrclaw.json: not valid JSON"));

        Assert.That(XrClawConfig.Load(file).LogLevel, Is.EqualTo(LogLevel.Warn));
    }

    [TestCase("192.168.1.20", "192.168.1.20")]
    [TestCase("  192.168.1.20 \\n", "192.168.1.20")]
    public void Parse_ServiceHost_IsReadAndTrimmed(string text, string expected)
    {
        var config = XrClawConfig.Parse("{ \"serviceHost\": \"" + text + "\" }", out var problem);

        Assert.That(config.ServiceHost, Is.EqualTo(expected));
        Assert.That(problem, Is.Null);
    }

    [TestCase("laptop.local")]
    [TestCase("192.168.1.20:8080")]
    [TestCase("192.168.1")]
    [TestCase("300.1.1.1")]
    [TestCase("http://192.168.1.20")]
    public void Parse_InvalidServiceHost_FallsBackToCableModeAndSaysSo(string text)
    {
        var config = XrClawConfig.Parse("{ \"serviceHost\": \"" + text + "\", \"logLevel\": \"LOG\" }", out var problem);

        Assert.That(config.ServiceHost, Is.Null);
        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Log), "the rest is read");
        Assert.That(problem, Does.Contain("serviceHost"));
    }

    [Test]
    public void Parse_WithoutServiceHost_HasNone()
    {
        var config = XrClawConfig.Parse("{}", out var problem);

        Assert.That(config.ServiceHost, Is.Null);
        Assert.That(problem, Is.Null);
    }

    [Test]
    public void Parse_WithoutHttpsPort_DefaultsTo18443()
    {
        var config = XrClawConfig.Parse("{}", out var problem);

        Assert.That(config.HttpsPort, Is.EqualTo(18443));
        Assert.That(problem, Is.Null);
    }

    [TestCase(1)]
    [TestCase(8443)]
    [TestCase(18443)]
    [TestCase(65535)]
    public void Parse_ValidHttpsPort_IsRead(int port)
    {
        var config = XrClawConfig.Parse("{ \"httpsPort\": " + port + " }", out var problem);

        Assert.That(config.HttpsPort, Is.EqualTo(port));
        Assert.That(problem, Is.Null);
    }

    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("65536")]
    [TestCase("\"18443\"")]
    [TestCase("18443.5")]
    [TestCase("true")]
    public void Parse_InvalidHttpsPort_FallsBackToDefaultAndSaysSo(string rawValue)
    {
        var config = XrClawConfig.Parse("{ \"httpsPort\": " + rawValue + ", \"logLevel\": \"LOG\" }", out var problem);

        Assert.That(config.HttpsPort, Is.EqualTo(18443));
        Assert.That(config.LogLevel, Is.EqualTo(LogLevel.Log), "the rest is read");
        Assert.That(problem, Does.Contain("httpsPort"));
    }

    [TestCase("http://127.0.0.1:18789", "https://192.168.1.20:18443/openclaw")]
    [TestCase("ws://127.0.0.1:18789", "wss://192.168.1.20:18443/openclaw")]
    [TestCase("http://127.0.0.1:8080", "https://192.168.1.20:18443/whisper")]
    [TestCase("http://127.0.0.1:8090", "https://192.168.1.20:18443/voice")]
    [TestCase("http://127.0.0.1:8100/", "https://192.168.1.20:18443/tts/")]
    [TestCase("http://127.0.0.1:18789/xrclaw/workspace", "https://192.168.1.20:18443/openclaw/xrclaw/workspace")]
    public void WithServiceHost_RewritesLoopbackServiceUrlsToHttpsAndWss(string url, string expected)
    {
        var config = XrClawConfig.Parse("{ \"serviceHost\": \"192.168.1.20\" }", out _);

        Assert.That(config.WithServiceHost(url), Is.EqualTo(expected));
    }

    [Test]
    public void WithServiceHost_UsesConfiguredHttpsPort()
    {
        var config = XrClawConfig.Parse("{ \"serviceHost\": \"192.168.1.20\", \"httpsPort\": 9443 }", out _);

        Assert.That(config.WithServiceHost("http://127.0.0.1:8080"), Is.EqualTo("https://192.168.1.20:9443/whisper"));
        Assert.That(config.WithServiceHost("ws://127.0.0.1:18789"), Is.EqualTo("wss://192.168.1.20:9443/openclaw"));
    }

    [Test]
    public void WithServiceHost_WithoutServiceHost_KeepsTheUrl()
    {
        Assert.That(new XrClawConfig().WithServiceHost("http://127.0.0.1:8080"), Is.EqualTo("http://127.0.0.1:8080"));
        Assert.That(new XrClawConfig().WithServiceHost("ws://127.0.0.1:18789"), Is.EqualTo("ws://127.0.0.1:18789"));
    }

    [Test]
    public void ServiceHost_ReachesTheBaseUrlsOfTheFourServices_AndTheGatewayWebSocket()
    {
        var saved = XrClawConfig.Current;
        var go = new GameObject("Services");
        go.SetActive(false);   // no Start
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse("{ \"serviceHost\": \"192.168.1.20\" }", out _);
            var client = go.AddComponent<OpenClawClient>();

            Assert.That(client.BaseUrl, Is.EqualTo("https://192.168.1.20:18443/openclaw"));
            Assert.That(go.AddComponent<WhisperServerSTT>().BaseUrl, Is.EqualTo("https://192.168.1.20:18443/whisper"));
            Assert.That(go.AddComponent<VoiceAnalysisServer>().BaseUrl, Is.EqualTo("https://192.168.1.20:18443/voice"));
            Assert.That(go.AddComponent<QwenTtsServerTTS>().BaseUrl, Is.EqualTo("https://192.168.1.20:18443/tts"));
        }
        finally
        {
            XrClawConfig.Current = saved;
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void Parse_ReadsTopLevelAndTtsOverridesIntoOwnedTtsInstance()
    {
        var json = @"{
  ""logLevel"": ""LOG"",
  ""serviceHost"": ""192.168.1.42"",
  ""tts"": {
    ""model"": ""Qwen3-TTS 0.6B CustomVoice"",
    ""speaker"": ""ryan"",
    ""language"": ""German"",
    ""speed"": 1.25,
    ""temperature"": 0.0,
    ""speakingStyleModifier"": ""Warm, gentle tone""
  }
}";
        var first = XrClawConfig.Parse(json, out var problem);
        var second = XrClawConfig.Parse("{}", out _);

        Assert.That(problem, Is.Null);
        Assert.That(first.LogLevel, Is.EqualTo(LogLevel.Log));
        Assert.That(first.ServiceHost, Is.EqualTo("192.168.1.42"));
        Assert.That(first.Tts, Is.Not.SameAs(second.Tts), "each XrClawConfig owns its own TtsSettings");
        Assert.That(first.Tts.Model, Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That(first.Tts.Speaker, Is.EqualTo("ryan"));
        Assert.That(first.Tts.Language, Is.EqualTo("German"));
        Assert.That(first.Tts.Speed, Is.EqualTo(1.25f));
        Assert.That(first.Tts.Temperature, Is.EqualTo(0.0f));
        Assert.That(first.Tts.SpeakingStyleModifier, Is.EqualTo("Warm, gentle tone"));
        Assert.That(second.Tts.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
        Assert.That(second.Tts.Speaker, Is.EqualTo("aiden"));
    }

    [Test]
    public void Save_PreservesExistingAndUnknownJsonKeys()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(file, @"{
  ""logLevel"": ""LOG"",
  ""recordAudio"": true,
  ""serviceHost"": ""192.168.1.42"",
  ""customDeveloperNote"": ""keep me""
}");
        var config = XrClawConfig.Load(file);
        config.Tts.SelectModel("Qwen3-TTS 0.6B CustomVoice");
        config.Tts.SelectSpeaker("ryan");
        config.Save();

        var savedText = File.ReadAllText(file);
        var parsed = Newtonsoft.Json.Linq.JObject.Parse(savedText);
        Assert.That((string)parsed["logLevel"], Is.EqualTo("LOG"));
        Assert.That((bool)parsed["recordAudio"], Is.True);
        Assert.That((string)parsed["serviceHost"], Is.EqualTo("192.168.1.42"));
        Assert.That((string)parsed["customDeveloperNote"], Is.EqualTo("keep me"));
        Assert.That((string)parsed["tts"]?["model"], Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That((string)parsed["tts"]?["speaker"], Is.EqualTo("ryan"));
    }

    [Test]
    public void SttChoice_SurvivesSaveAndLoad()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        var config = new XrClawConfig { SavePath = file };
        config.Stt.SelectLanguage("French");

        config.Save();

        Assert.That(XrClawConfig.Load(file).Stt.Language, Is.EqualTo("French"));
    }

    [Test]
    public void SpeakerThresholds_SurviveSaveAndLoad()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        var config = new XrClawConfig { SavePath = file };
        config.Speaker.Set(0.7f, 0.5f);

        config.Save();

        var reloaded = XrClawConfig.Load(file);
        Assert.That(reloaded.Speaker.SureFrom, Is.EqualTo(0.7f));
        Assert.That(reloaded.Speaker.UnknownBelow, Is.EqualTo(0.5f));
    }

    [Test]
    public void TheUtteranceEndPause_IsOneSecondByDefault_AndSurvivesSaveAndLoad()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        var config = new XrClawConfig { SavePath = file };
        Assert.That(config.Pause.Seconds, Is.EqualTo(1f));
        config.Pause.Set(0.5f);

        config.Save();

        Assert.That(XrClawConfig.Load(file).Pause.Seconds, Is.EqualTo(0.5f));
    }

    [TestCase(0.1f, 0.25f)]
    [TestCase(10f, 3f)]
    [TestCase(0.6f, 0.5f)]
    public void TheUtteranceEndPause_StaysInItsRangeAndSteps(float set, float kept)
    {
        var config = XrClawConfig.Parse("{ \"vad\": { \"pauseSeconds\": " + set.ToString(System.Globalization.CultureInfo.InvariantCulture) + " } }", out _);

        Assert.That(config.Pause.Seconds, Is.EqualTo(kept));
    }

    [Test]
    public void Save_WhileALessonRuns_KeepsTheChoicesFromBeforeIt()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        var config = new XrClawConfig { SavePath = file };
        new LessonLanguage(config.Stt, config.Tts).Start("Japanese");

        config.Save();

        var reloaded = XrClawConfig.Load(file);
        Assert.That(reloaded.Stt.Language, Is.EqualTo(SttSettings.Auto));
        Assert.That(reloaded.Tts.Language, Is.EqualTo(TtsSettings.Auto));
    }

    [Test]
    public void Save_MalformedExistingFile_WarnsAndWritesFreshTtsObject()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(file, "{ broken json");
        var config = new XrClawConfig { SavePath = file };
        config.Tts.SelectSpeaker("serena");
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("malformed|parse|JSON", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        config.Save();

        var reloaded = XrClawConfig.Load(file);
        Assert.That(reloaded.Tts.Speaker, Is.EqualTo("serena"));
    }

    [Test]
    public void Load_ResolvesSavePathToExistingFileOrFirstCandidate()
    {
        var missing1 = Path.Combine(folder, "missing1.json");
        var existing = Path.Combine(folder, "existing.json");
        var missing2 = Path.Combine(folder, "missing2.json");
        File.WriteAllText(existing, "{ \"tts\": { \"speaker\": \"ryan\" } }");

        var loaded = XrClawConfig.Load(missing1, existing, missing2);
        Assert.That(loaded.SavePath, Is.EqualTo(existing));
        Assert.That(loaded.Tts.Speaker, Is.EqualTo("ryan"));

        var fallback = XrClawConfig.Load(missing1, missing2);
        Assert.That(fallback.SavePath, Is.EqualTo(missing1));
    }

    // Emotional reaction and the affect engine's temperament and half-lives (#264)

    readonly System.Collections.Generic.List<Pipeline> pipelines = new System.Collections.Generic.List<Pipeline>();

    [TearDown]
    public void DisposePipelines()
    {
        foreach (var pipeline in pipelines)
            pipeline.Dispose();
        pipelines.Clear();
    }

    Pipeline NewPipeline()
    {
        var pipeline = new Pipeline(new FakeAgentSession(), null, null, null, null, () => System.DateTime.UtcNow, System.TimeSpan.FromMinutes(5), 0);
        pipelines.Add(pipeline);
        return pipeline;
    }

    [Test]
    public void ThePipeline_StartsWithTheSavedEmotionalReaction_TemperamentAndHalfLives()
    {
        var config = XrClawConfig.Parse(
            "{ \"affect\": { \"temperament\": [0.5, -0.25, 0.1], \"currentHalfLife\": 5, \"moodHalfLife\": 120, \"emotionalReaction\": false } }",
            out var problem);
        var pipeline = NewPipeline();

        config.ApplyAffect(pipeline);

        Assert.That(problem, Is.Null);
        Assert.That(pipeline.EmotionalReaction, Is.False);
        var engine = pipeline.Affect;
        Assert.That(engine.Temperament, Is.EqualTo(new Vector3(0.5f, -0.25f, 0.1f)));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament), "Momo starts at her temperament");
        Assert.That(engine.Current, Is.EqualTo(engine.Temperament));
        Assert.That(engine.CurrentHalfLife, Is.EqualTo(5));
        Assert.That(engine.MoodHalfLife, Is.EqualTo(120));
        Assert.That(pipeline.AffectLog.Entries, Is.Empty, "applying saved settings at startup does not log a spurious toggle before start");
    }

    [Test]
    public void WithoutTheKey_ThePipelineKeepsTheDefaults()
    {
        var pipeline = NewPipeline();
        Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("trust", out var trust));

        XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _).ApplyAffect(pipeline);

        Assert.That(pipeline.EmotionalReaction, Is.True);
        Assert.That(pipeline.Affect.Temperament, Is.EqualTo(trust));
        Assert.That(pipeline.Affect.CurrentHalfLife, Is.EqualTo(20));
        Assert.That(pipeline.Affect.MoodHalfLife, Is.EqualTo(600));
    }

    [TestCase("{ \"affect\": { \"temperament\": [0.5, 0.2] } }")]
    [TestCase("{ \"affect\": { \"temperament\": \"joy\" } }")]
    [TestCase("{ \"affect\": { \"currentHalfLife\": 0 } }")]
    [TestCase("{ \"affect\": { \"moodHalfLife\": -3 } }")]
    [TestCase("{ \"affect\": { \"moodHalfLife\": \"long\" } }")]
    [TestCase("{ \"affect\": { \"emotionalReaction\": \"off\" } }")]
    public void Parse_UnreadableAffectValue_KeepsTheDefaultAndSaysSo(string json)
    {
        var config = XrClawConfig.Parse(json, out var problem);
        var pipeline = NewPipeline();
        var trust = pipeline.Affect.Temperament;

        config.ApplyAffect(pipeline);

        Assert.That(problem, Does.Contain("affect"));
        Assert.That(pipeline.EmotionalReaction, Is.True);
        Assert.That(pipeline.Affect.Temperament, Is.EqualTo(trust));
        Assert.That(pipeline.Affect.CurrentHalfLife, Is.EqualTo(AffectEngine.DefaultCurrentHalfLife));
        Assert.That(pipeline.Affect.MoodHalfLife, Is.EqualTo(AffectEngine.DefaultMoodHalfLife));
    }

    [Test]
    public void SaveAffect_WritesTheSettings_AndALaterRunStartsWithThem()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(file, "{ \"logLevel\": \"LOG\", \"affect\": { \"note\": \"keep me\" } }");
        var pipeline = NewPipeline();
        pipeline.EmotionalReaction = false;
        pipeline.Affect.Temperament = new Vector3(-0.5f, 0.25f, 0);
        pipeline.Affect.CurrentHalfLife = 7.5f;
        pipeline.Affect.MoodHalfLife = 90;

        XrClawConfig.Load(file).SaveAffect(pipeline);

        var parsed = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file));
        Assert.That((string)parsed["logLevel"], Is.EqualTo("LOG"));
        Assert.That((string)parsed["affect"]?["note"], Is.EqualTo("keep me"));
        var later = NewPipeline();
        XrClawConfig.Load(file).ApplyAffect(later);
        Assert.That(later.EmotionalReaction, Is.False);
        Assert.That(later.Affect.Temperament, Is.EqualTo(new Vector3(-0.5f, 0.25f, 0)));
        Assert.That(later.Affect.CurrentHalfLife, Is.EqualTo(7.5f));
        Assert.That(later.Affect.MoodHalfLife, Is.EqualTo(90));
    }

    [Test]
    public void SavingTheTtsSettings_KeepsTheAffectSettings()
    {
        var file = Path.Combine(folder, "xrclaw.json");
        var pipeline = NewPipeline();
        pipeline.Affect.MoodHalfLife = 90;
        pipeline.EmotionalReaction = false;
        var config = XrClawConfig.Load(file);
        config.SaveAffect(pipeline);

        config.Tts.SelectSpeaker("ryan");
        config.Save();

        var later = NewPipeline();
        XrClawConfig.Load(file).ApplyAffect(later);
        Assert.That(later.Affect.MoodHalfLife, Is.EqualTo(90));
        Assert.That(later.EmotionalReaction, Is.False);
    }
}
