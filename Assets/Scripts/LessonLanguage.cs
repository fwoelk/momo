/// <summary>
/// Switches the conversation language for a lesson (#364, ADR 0028): <see cref="Start"/> sets the STT and TTS choices to the lesson language,
/// also when they were Auto, and <see cref="End"/> restores the previous choices, Auto included.
/// </summary>
public class LessonLanguage
{
    readonly SttSettings stt;
    readonly TtsSettings tts;
    string previousStt;
    string previousTts;
    bool running;

    public LessonLanguage(SttSettings stt, TtsSettings tts)
    {
        this.stt = stt;
        this.tts = tts;
    }

    /// <summary>A lesson in <paramref name="language"/> starts; a start during a lesson keeps the choices from before the first one.</summary>
    public void Start(string language)
    {
        if (!running)
        {
            previousStt = stt.Language;
            previousTts = tts.Language;
            running = true;
            stt.SavedLanguage = previousStt;   // the settings file keeps these while the lesson runs
            tts.SavedLanguage = previousTts;
        }
        stt.SelectLanguage(language);
        tts.SelectLanguage(language);
    }

    /// <summary>The lesson ends: the choices from before it come back.</summary>
    public void End()
    {
        if (!running)
            return;
        running = false;
        stt.SavedLanguage = null;
        tts.SavedLanguage = null;
        stt.SelectLanguage(previousStt);
        tts.SelectLanguage(previousTts);
    }
}
