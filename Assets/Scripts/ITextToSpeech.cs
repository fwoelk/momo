/// <summary>
/// Text-to-speech backend. Speaks <c>text</c> in the voice of an emotion: <c>category</c> is a category of the
/// selected emotion model (e.g. "joy", in lower case; "neutral" is in every model) and <c>intensity</c> says how strong it
/// is, from 0 (neutral) to 1. Each backend words the emotion for its own model. Synthesis starts right away; the audio
/// arrives in <c>stream</c> while it is generated.
/// </summary>
public interface ITextToSpeech
{
    void Synthesize(SpeechStream stream, string text, string category, float intensity);
}
