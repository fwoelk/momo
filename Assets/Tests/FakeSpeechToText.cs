using System;
using UnityEngine;

/// <summary>Stand-in backend so the chat GUI transcribes utterances; returns <see cref="Transcript"/> if set.</summary>
public class FakeSpeechToText : MonoBehaviour, ISpeechToText
{
    public string Transcript;
    public int Requests { get; private set; }

    public async Awaitable<Transcription> TranscribeAsync(float[] samples, int sampleRate)
    {
        Requests++;
        await Awaitable.NextFrameAsync();
        return new Transcription(Transcript ?? throw new NotImplementedException());
    }
}
