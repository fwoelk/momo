using NUnit.Framework;

// A lesson sets the conversation language to the lesson language, also under Auto, and its end restores the choices (#364, ADR 0028).
public class LessonLanguageTests
{
    static (SttSettings stt, TtsSettings tts, LessonLanguage lesson) Create()
    {
        var stt = new SttSettings();
        var tts = new TtsSettings(stt);
        return (stt, tts, new LessonLanguage(stt, tts));
    }

    [Test]
    public void Start_UnderAutoForBoth_UsesTheLessonLanguageForSttAndVoice_AndEndRestoresAuto()
    {
        var (stt, tts, lesson) = Create();
        tts.SelectLanguage(TtsSettings.Auto);

        lesson.Start("French");

        Assert.That(stt.WhisperLanguageCode, Is.EqualTo("fr"));
        Assert.That(tts.VoiceLanguage, Is.EqualTo("French"));

        lesson.End();

        Assert.That(stt.Language, Is.EqualTo(SttSettings.Auto));
        Assert.That(tts.Language, Is.EqualTo(TtsSettings.Auto));
        Assert.That(stt.WhisperLanguageCode, Is.EqualTo("auto"));
    }

    [Test]
    public void Saving_WhileALessonRuns_WritesTheChoicesFromBeforeIt()
    {
        var (stt, tts, lesson) = Create();
        lesson.Start("French");

        Assert.That((string)stt.ToJObject()["language"], Is.EqualTo(SttSettings.Auto));
        Assert.That((string)tts.ToJObject()["language"], Is.EqualTo(TtsSettings.Auto));

        lesson.End();
        stt.SelectLanguage("German");

        Assert.That((string)stt.ToJObject()["language"], Is.EqualTo("German"));
    }

    [Test]
    public void StartAndEnd_WithFixedLanguages_RestoreThePreviousOnes()
    {
        var (stt, tts, lesson) = Create();
        stt.SelectLanguage("German");
        tts.SelectLanguage("English");

        lesson.Start("Japanese");

        Assert.That(stt.Language, Is.EqualTo("Japanese"));
        Assert.That(tts.VoiceLanguage, Is.EqualTo("Japanese"));

        lesson.End();

        Assert.That(stt.Language, Is.EqualTo("German"));
        Assert.That(tts.Language, Is.EqualTo("English"));
    }

    [Test]
    public void Start_WhileALessonRuns_StillRestoresTheChoicesBeforeTheFirstLesson()
    {
        var (stt, tts, lesson) = Create();

        lesson.Start("French");
        lesson.Start("German");
        lesson.End();

        Assert.That(stt.Language, Is.EqualTo(SttSettings.Auto));
        Assert.That(tts.Language, Is.EqualTo(TtsSettings.Auto));
    }

    [Test]
    public void End_WithoutALesson_ChangesNothing()
    {
        var (stt, tts, lesson) = Create();
        stt.SelectLanguage("German");

        lesson.End();

        Assert.That(stt.Language, Is.EqualTo("German"));
        Assert.That(tts.Language, Is.EqualTo(TtsSettings.Auto));
    }
}
