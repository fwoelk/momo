/// <summary>What speech-to-text made of an utterance: the text, and the language Whisper detected (#361); null if the server did not say.</summary>
public readonly struct Transcription
{
    public string Text { get; }
    public string Language { get; }

    public Transcription(string text, string language = null)
    {
        Text = text;
        Language = language;
    }
}
