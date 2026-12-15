using Newtonsoft.Json.Linq;
using NUnit.Framework;

// The choice of the STT language (#361, #360): Auto or a language of the TTS list, saved in the developer settings.
public class SttSettingsTests
{
    [Test]
    public void Language_DefaultsToAuto()
    {
        Assert.That(new SttSettings().Language, Is.EqualTo(SttSettings.Auto));
        Assert.That(SttSettings.Languages[0], Is.EqualTo(SttSettings.Auto), "Auto is the first entry");
        Assert.That(SttSettings.Languages, Is.EqualTo(new[] { "Auto", "English", "French", "German", "Chinese", "Japanese" }));
    }

    [TestCase("English", "en")]
    [TestCase("French", "fr")]
    [TestCase("German", "de")]
    [TestCase("Chinese", "zh")]
    [TestCase("Japanese", "ja")]
    [TestCase("Auto", "auto")]
    public void WhisperLanguageCode_IsTheCodeOfTheChoice(string language, string code)
    {
        var settings = new SttSettings();
        settings.SelectLanguage(language);

        Assert.That(settings.WhisperLanguageCode, Is.EqualTo(code));
    }

    [Test]
    public void Detected_ShowsTheLanguageUnderAuto_AndADashUnderAFixedLanguage()
    {
        var settings = new SttSettings();
        Assert.That(settings.DetectedText, Is.EqualTo("–"), "nothing detected yet");

        settings.SetDetected("German");
        Assert.That(settings.DetectedText, Is.EqualTo("German"));

        settings.SelectLanguage("English");
        Assert.That(settings.DetectedText, Is.EqualTo("–"));
    }

    [Test]
    public void Detected_ForgetsWhatWasDetectedBeforeAFixedLanguage()
    {
        var settings = new SttSettings();
        settings.SetDetected("German");
        settings.SelectLanguage("English");
        settings.SelectLanguage("Auto");

        Assert.That(settings.DetectedText, Is.EqualTo("–"));
    }

    [Test]
    public void SelectLanguage_ForALanguageOutsideTheList_IsIgnored()
    {
        var settings = new SttSettings();
        settings.SelectLanguage("Klingon");

        Assert.That(settings.Language, Is.EqualTo("Auto"));
    }

    [Test]
    public void SavedAndRestored_ThroughTheSettingsFile()
    {
        var config = new XrClawConfig();
        config.Stt.SelectLanguage("French");
        var path = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "stt-settings-test.json");
        try
        {
            config.Save(path);
            var loaded = XrClawConfig.Load(path);

            Assert.That(loaded.Stt.Language, Is.EqualTo("French"));
            Assert.That(JObject.Parse(System.IO.File.ReadAllText(path))["stt"]["language"].ToString(), Is.EqualTo("French"));
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Test]
    public void SpokenLanguage_IsEnglishBeforeTheFirstUtterance_ThenTheDetectedOne_ThenTheFixedChoice()
    {
        var settings = new SttSettings();
        Assert.That(settings.SpokenLanguage, Is.EqualTo("English"));

        settings.SetDetected("French");
        Assert.That(settings.SpokenLanguage, Is.EqualTo("French"));

        settings.SelectLanguage("German");
        Assert.That(settings.SpokenLanguage, Is.EqualTo("German"));
    }

    [Test]
    public void ALanguageWithoutVoice_KeepsTheLastSupportedLanguage_AndSetsAHint()
    {
        var settings = new SttSettings();
        settings.SetDetected("French");

        settings.SetDetected("Spanish");

        Assert.That(settings.SpokenLanguage, Is.EqualTo("French"));
        Assert.That(settings.DetectedText, Is.EqualTo("Spanish"));
        Assert.That(settings.Hint, Is.EqualTo(string.Format(SttSettings.NoVoiceFormat, "Spanish", "French")));

        settings.SetDetected("German");
        Assert.That(settings.Hint, Is.Null, "a supported language clears the hint");
        Assert.That(settings.SpokenLanguage, Is.EqualTo("German"));
    }

    [Test]
    public void SelectingAFixedLanguage_ClearsTheHint()
    {
        var settings = new SttSettings();
        settings.SetDetected("Spanish");
        Assert.That(settings.Hint, Is.EqualTo(string.Format(SttSettings.NoVoiceFormat, "Spanish", "English")));

        settings.SelectLanguage("French");

        Assert.That(settings.Hint, Is.Null);
    }
}
