using UnityEngine;

/// <summary>
/// Speech-to-text backend. Takes mono samples in the range -1..1 and returns the transcript with the language detected.
/// </summary>
public interface ISpeechToText
{
    Awaitable<Transcription> TranscribeAsync(float[] samples, int sampleRate);

    /// <summary>Whether a transcript says nothing: no text, only blanks, or Whisper's <c>[BLANK_AUDIO]</c> for silence.</summary>
    static bool IsEmpty(string transcript) =>
        string.IsNullOrWhiteSpace(transcript) || transcript.Trim() == "[BLANK_AUDIO]";
}
