/// <summary>An utterance of the user as the VAD hands it on: the audio, with the running number that reserves its place in the order.</summary>
public class Utterance
{
    public int Id { get; }
    public float[] Samples { get; }
    public int SampleRate { get; }

    public Utterance(int id, float[] samples, int sampleRate)
    {
        Id = id;
        Samples = samples;
        SampleRate = sampleRate;
    }
}

/// <summary>Keeps an utterance whose transcript came back empty, so that it can be examined later.</summary>
public interface IUtteranceKeeper
{
    /// <summary>Called with the utterance and the transcript speech recognition returned for it ("" or "[BLANK_AUDIO]").</summary>
    void Keep(Utterance utterance, string transcript);
}
