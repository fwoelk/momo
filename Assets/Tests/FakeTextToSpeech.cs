using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The text-to-speech backend: notes every request, and answers it at once with 0.1 s of audio, or with
/// <see cref="Error"/>. With <see cref="Hold"/> the test answers each request with <see cref="Finish"/>.
/// </summary>
public class FakeTextToSpeech : MonoBehaviour, ITextToSpeech
{
    const int SampleRate = 24000;

    public readonly List<(string text, string category, float intensity, SpeechStream stream)> Requests = new List<(string, string, float, SpeechStream)>();
    public bool Hold { get; set; }
    public string Error { get; set; }
    public string Reason { get; set; }

    public void Synthesize(SpeechStream stream, string text, string category, float intensity)
    {
        Requests.Add((text, category, intensity, stream));
        if (!Hold)
            Finish(Requests.Count - 1);
    }

    /// <summary>Answers request <paramref name="index"/>.</summary>
    public void Finish(int index)
    {
        var stream = Requests[index].stream;
        if (Error != null)
        {
            stream.Complete(Error, Reason);
            return;
        }
        stream.SetSampleRate(SampleRate);
        stream.Write(new float[SampleRate / 10], SampleRate / 10);
        stream.Complete();
    }
}
