using System;
using UnityEngine;

/// <summary>
/// Stand-in for the microphone: tests hand over utterances with <see cref="Detect"/> and set the <see cref="State"/>,
/// which is <see cref="ListeningState.Muted"/> while <see cref="Muted"/>.
/// </summary>
public class FakeUtteranceSource : MonoBehaviour, IUtteranceSource
{
    public event Action<float[], int> UtteranceDetected;

    ListeningState state = ListeningState.Listening;

    public ListeningState State
    {
        get => Muted ? ListeningState.Muted : state;
        set => state = value;
    }

    public VadHistory History { get; } = new VadHistory();
    public bool Muted { get; set; }
    public bool AutoReopen { get; set; } = true;
    public float Level { get; set; }
    public float SpeechThreshold { get; set; } = 0.01f;
    public int Discarded { get; private set; }
    public int Reopened { get; private set; }
    public int AudioSystemResets { get; private set; }
    public Action OnResetAudioSystem { get; set; }

    public void DiscardUtterance() => Discarded++;
    public void Reopen() => Reopened++;
    public void ResetAudioSystem()
    {
        AudioSystemResets++;
        OnResetAudioSystem?.Invoke();
    }
    public void Detect(float[] samples, int sampleRate) => UtteranceDetected?.Invoke(samples, sampleRate);
}
