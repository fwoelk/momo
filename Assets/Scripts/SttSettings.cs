using System;
using System.Linq;
using Newtonsoft.Json.Linq;

/// <summary>
/// The language of speech-to-text, chosen on the STT tab of the <see cref="SettingsWindow"/> (#361, #360): <see cref="Auto"/>, or a
/// language of <see cref="TtsSettings.Languages"/>. Under Auto Whisper detects the language of each utterance; the language it detected for
/// the last one is kept for the tab. Saved with the other settings by <see cref="XrClawConfig"/>.
/// </summary>
public class SttSettings
{
    /// <summary>The choice that is not a language: Whisper detects the language of each utterance.</summary>
    public const string Auto = "Auto";
    /// <summary>What the tab shows for a language that is not detected.</summary>
    public const string NoLanguage = "–";

    /// <summary>The choices, Auto first.</summary>
    public static readonly string[] Languages = new[] { Auto }.Concat(TtsSettings.Languages).ToArray();

    static readonly string[] WhisperLanguageCodes = { "auto", "en", "fr", "de", "zh", "ja" };   // the whisper code of each of Languages

    /// <summary>Raised whenever the choice or the detected language changes.</summary>
    public event Action Changed;

    string language = Auto;
    string detected;
    string lastSupported;

    /// <summary>The choice: <see cref="Auto"/> or a fixed language.</summary>
    public string Language => language;

    /// <summary>The whisper code of the choice, sent with every transcription request; whisper's own "auto" for Auto.</summary>
    public string WhisperLanguageCode => WhisperLanguageCodes[Math.Max(0, Array.IndexOf(Languages, language))];

    /// <summary>The language detected for the last utterance, or a dash while a fixed language is chosen or nothing is detected yet.</summary>
    public string DetectedText => language == Auto && detected != null ? detected : NoLanguage;

    /// <summary>
    /// The language of the utterances: the fixed choice, or under Auto the language detected last that the voice speaks, English before
    /// the first (#362). The voice under TTS Auto follows it.
    /// </summary>
    public string SpokenLanguage => language != Auto ? language : lastSupported ?? TtsSettings.Languages[0];

    /// <summary>The text of <see cref="Hint"/>: {0} is the detected language, {1} the one the voice keeps.</summary>
    public const string NoVoiceFormat = "No voice for {0}, keeping {1}";

    /// <summary>"No voice for X, keeping Y" (<see cref="NoVoiceFormat"/>) while the language detected last has no voice; null otherwise (#362).</summary>
    public string Hint { get; private set; }

    public void SelectLanguage(string newLanguage)
    {
        if (Array.IndexOf(Languages, newLanguage) < 0 || newLanguage == language)
            return;
        language = newLanguage;
        detected = null;
        Hint = null;
        Changed?.Invoke();
    }

    /// <summary>Takes the language Whisper detected for an utterance; ignored under a fixed language, and when there is none.</summary>
    public void SetDetected(string detectedLanguage)
    {
        if (language != Auto || detectedLanguage == null || detectedLanguage == detected)
            return;
        detected = detectedLanguage;
        if (Array.IndexOf(TtsSettings.Languages, detectedLanguage) >= 0)
        {
            lastSupported = detectedLanguage;
            Hint = null;
        }
        else
            Hint = string.Format(NoVoiceFormat, detectedLanguage, SpokenLanguage);
        Changed?.Invoke();
    }

    /// <summary>Applies the <c>language</c> of an <c>stt</c> JSON object of the settings file, if it is a choice.</summary>
    public void ApplyOverrides(JObject data)
    {
        if (data?["language"] is JValue { Type: JTokenType.String } l && Array.IndexOf(Languages, (string)l) >= 0)
            language = (string)l;
    }

    /// <summary>The choice to save instead of <see cref="Language"/> while a lesson runs, so a crash keeps the choice from before it (#364); null otherwise.</summary>
    public string SavedLanguage { get; set; }

    public JObject ToJObject() => new JObject { ["language"] = SavedLanguage ?? language };
}
