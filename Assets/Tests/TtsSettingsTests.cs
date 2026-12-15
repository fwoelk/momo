using NUnit.Framework;

public class TtsSettingsTests
{
    [Test]
    public void DefaultValues_MatchCanonicalTtsDefaults()
    {
        var settings = new TtsSettings();
        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("aiden"));
        Assert.That(settings.Language, Is.EqualTo("Auto"));
        Assert.That(settings.Speed, Is.EqualTo(1.0f));
        Assert.That(settings.Temperature, Is.EqualTo(0.3f));
        Assert.That(settings.SpeakingStyleModifier, Is.Empty);
    }

    [Test]
    public void OverlayUserOverrides_OverridesTakePrecedence()
    {
        var json = @"
{
  ""logLevel"": ""WARN"",
  ""tts"": {
    ""model"": ""Qwen3-TTS 0.6B CustomVoice"",
    ""speaker"": ""ryan"",
    ""language"": ""German"",
    ""speed"": 1.25,
    ""temperature"": 0.45,
    ""speakingStyleModifier"": ""Warm, gentle tone""
  }
}";
        var settings = TtsSettings.LoadFromText(null, json);
        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("ryan"));
        Assert.That(settings.Language, Is.EqualTo("German"));
        Assert.That(settings.Speed, Is.EqualTo(1.25f));
        Assert.That(settings.Temperature, Is.EqualTo(0.45f));
        Assert.That(settings.SpeakingStyleModifier, Is.EqualTo("Warm, gentle tone"));
    }

    [Test]
    public void OverlayUserOverrides_ClampsSpeedTemperatureAndModifier()
    {
        var longModifier = new string('x', 450);
        var json = $@"
{{
  ""tts"": {{
    ""speed"": 5.0,
    ""temperature"": -2.0,
    ""speakingStyleModifier"": ""{longModifier}""
  }}
}}";
        var settings = TtsSettings.LoadFromText(null, json);
        Assert.That(settings.Speed, Is.EqualTo(2.0f));
        Assert.That(settings.Temperature, Is.EqualTo(0.0f));
        Assert.That(settings.SpeakingStyleModifier.Length, Is.EqualTo(400));
    }

    [Test]
    public void OverlayUserOverrides_OmittingKeysLeavesDefaultsIntact()
    {
        var json = @"
{
  ""tts"": {
    ""model"": ""Qwen3-TTS 0.6B CustomVoice""
  }
}";
        var settings = TtsSettings.LoadFromText(null, json);
        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("aiden"));
        Assert.That(settings.Speed, Is.EqualTo(1.0f));
        Assert.That(settings.Temperature, Is.EqualTo(0.3f));
    }

    [Test]
    public void EmptyOrCorruptedJson_FallsBackCleanlyToDefaults()
    {
        var emptySettings = TtsSettings.LoadFromText(null, "{}");
        Assert.That(emptySettings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));

        var brokenSettings = TtsSettings.LoadFromText(null, "{ broken json ... !@# }");
        Assert.That(brokenSettings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
    }

    [Test]
    public void SelectModel_To06B_FallsBackToAiden_WhenUnsupportedSpeakerSelected()
    {
        var settings = new TtsSettings();
        settings.SelectSpeaker("serena");
        Assert.That(settings.Speaker, Is.EqualTo("serena"));

        settings.SelectModel("Qwen3-TTS 0.6B CustomVoice");
        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("aiden"));
    }

    [Test]
    public void ResetDefaults_RestoresCanonicalDefaults()
    {
        var settings = new TtsSettings();
        settings.SelectModel("Qwen3-TTS 0.6B CustomVoice");
        settings.SelectSpeaker("ryan");
        settings.SelectLanguage("Japanese");
        settings.SetSpeed(1.8f);
        settings.SetTemperature(0.9f);
        settings.SetSpeakingStyleModifier("Temporary test modifier");

        settings.ResetDefaults();

        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("aiden"));
        Assert.That(settings.Language, Is.EqualTo("Auto"));
        Assert.That(settings.Speed, Is.EqualTo(1.0f));
        Assert.That(settings.Temperature, Is.EqualTo(0.3f));
        Assert.That(settings.SpeakingStyleModifier, Is.Empty);
    }

    [Test]
    public void Choices_ListAutoFirst()
    {
        Assert.That(TtsSettings.Choices, Is.EqualTo(new[] { "Auto", "English", "French", "German", "Chinese", "Japanese" }));
    }

    [Test]
    public void VoiceLanguage_UnderAuto_IsTheSttLanguage_ElseTheFixedChoice()
    {
        var stt = new SttSettings();
        var settings = new TtsSettings(stt);
        Assert.That(settings.VoiceLanguage, Is.EqualTo("English"), "before the first utterance");

        stt.SetDetected("French");
        Assert.That(settings.VoiceLanguage, Is.EqualTo("French"));

        stt.SelectLanguage("German");
        Assert.That(settings.VoiceLanguage, Is.EqualTo("German"), "a fixed STT language");

        settings.SelectLanguage("Japanese");
        Assert.That(settings.VoiceLanguage, Is.EqualTo("Japanese"), "a fixed TTS language wins");
    }

    [Test]
    public void VoiceLanguage_WithoutSttSettings_IsEnglishUnderAuto()
    {
        Assert.That(new TtsSettings().VoiceLanguage, Is.EqualTo("English"));
    }
}
