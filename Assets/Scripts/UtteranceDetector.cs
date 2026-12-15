using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Voice activity detection by loudness (ADR 0009): takes blocks of microphone samples and reports utterances.
/// It works on frames of 20 ms. The background noise level is the quietest frame in the background noise detection
/// window (the last 5 s), so it follows a rising noise within seconds; a frame above the speech threshold, clearly
/// louder than it, counts as speech. A pause of
/// <see cref="PauseSeconds"/> ends the utterance. The utterance starts 0.3 s before the first loud frame, so the
/// first syllable is not lost, and ends 0.3 s after the last one. Speech shorter than 0.3 s is dropped; an utterance
/// is cut at 30 s and sent, and the speech after the cut goes on as the next one.
/// Writes every frame and every finished utterance into the <see cref="VadHistory"/> it is given (#196).
/// Knows nothing about the microphone, so it can be tested with synthetic samples.
/// </summary>
public class UtteranceDetector
{
    public const float FrameSeconds = 0.02f;
    public const float MarginSeconds = 0.3f;   // audio before the first and after the last loud frame
    public const float MinSeconds = 0.3f;
    public const float MaxSeconds = 30;
    public const float BackgroundNoiseDetectionWindowSeconds = 5;
    public const float SpeechThresholdFactor = 4;   // speech is this much louder than the background noise level (12 dB)
    public const float MinSpeechThreshold = 0.002f;   // so that digital silence does not make every sound speech

    /// <summary>Called with the samples of every finished utterance.</summary>
    public event Action<float[]> UtteranceDetected;

    /// <summary>Seconds of silence that end an utterance.</summary>
    public float PauseSeconds { get; set; }
    /// <summary>The loudness (RMS) of the last frame.</summary>
    public float Level { get; private set; }
    /// <summary>The loudness above which a frame counts as speech; infinite before the first frame.</summary>
    public float SpeechThreshold => SpeechThresholdOf(backgroundNoiseDetectionWindow);
    /// <summary>The background noise level of the background noise detection window now; 0 before the first frame.</summary>
    public float BackgroundNoiseLevel => BackgroundNoiseLevelOf(backgroundNoiseDetectionWindow);
    /// <summary>The speech threshold is the fixed minimum, not the background noise level times its factor.</summary>
    public bool IsSpeechThresholdAtMinimum => IsMinimum(backgroundNoiseDetectionWindow);

    // The rule of the detection (ADR 0009), as functions of the levels of a window, so that whatever shows the detection
    // (the VadHistory) applies the same one and not a copy.

    /// <summary>The background noise level of a window with these frame levels: the quietest frame; 0 without frames.</summary>
    public static float BackgroundNoiseLevelOf(IReadOnlyCollection<float> windowLevels) =>
        windowLevels.Count == 0 ? 0 : windowLevels.Min();
    /// <summary>The speech threshold of a window with these frame levels; infinite without frames.</summary>
    public static float SpeechThresholdOf(IReadOnlyCollection<float> windowLevels) => windowLevels.Count == 0 ? float.PositiveInfinity
        : Math.Max(BackgroundNoiseLevelOf(windowLevels) * SpeechThresholdFactor, MinSpeechThreshold);
    /// <summary>Whether the speech threshold of a window with these frame levels is pinned at the fixed minimum: the background noise level times its factor is below it. Not without frames.</summary>
    public static bool IsMinimum(IReadOnlyCollection<float> windowLevels) =>
        windowLevels.Count > 0 && BackgroundNoiseLevelOf(windowLevels) * SpeechThresholdFactor < MinSpeechThreshold;
    /// <summary>How much of the background noise detection window is filled, in seconds.</summary>
    public float WindowFillSeconds => backgroundNoiseDetectionWindow.Count * FrameSeconds;
    /// <summary>An utterance is in progress, and its speech has lasted the minimum length.</summary>
    public bool HearsSpeech => inUtterance && speechEnd - speechStart >= Samples(MinSeconds);

    readonly int sampleRate;
    readonly float[] frame;
    int frameFill;
    readonly VadHistory history;
    int frames;   // processed so far
    readonly Queue<float> backgroundNoiseDetectionWindow = new Queue<float>();   // the levels of its frames
    readonly Queue<float[]> before = new Queue<float[]>();   // the last frames before an utterance
    readonly List<float> utterance = new List<float>();
    bool inUtterance;
    int speechStart, speechEnd;   // in utterance: the first loud sample and the one after the last loud frame
    int silence;   // samples since the last loud frame

    public UtteranceDetector(int sampleRate, float pauseSeconds = 1, VadHistory history = null)
    {
        this.sampleRate = sampleRate;
        this.history = history;
        PauseSeconds = pauseSeconds;
        frame = new float[Samples(FrameSeconds)];
    }

    /// <summary>Processes the first <paramref name="count"/> samples of <paramref name="samples"/>.</summary>
    public void Process(float[] samples, int count)
    {
        for (var i = 0; i < count; i++)
        {
            frame[frameFill++] = samples[i];
            if (frameFill == frame.Length)
            {
                ProcessFrame();
                frameFill = 0;
            }
        }
    }

    public void Process(float[] samples) => Process(samples, samples.Length);

    /// <summary>Discards an utterance in progress and the audio before it; the background noise detection window is kept.</summary>
    public void Reset()
    {
        history?.DiscardRunningUtterance();
        inUtterance = false;
        utterance.Clear();
        before.Clear();
        frameFill = 0;
    }

    void ProcessFrame()
    {
        var sum = 0f;
        foreach (var s in frame)
            sum += s * s;
        Level = (float)Math.Sqrt(sum / frame.Length);
        frames++;
        var threshold = SpeechThreshold;   // before this frame joins the window
        var loud = Level > threshold;
        backgroundNoiseDetectionWindow.Enqueue(Level);
        if (backgroundNoiseDetectionWindow.Count > BackgroundNoiseDetectionWindowSeconds / FrameSeconds)
            backgroundNoiseDetectionWindow.Dequeue();

        if (!inUtterance)
        {
            if (!loud)
            {
                before.Enqueue((float[])frame.Clone());
                if (before.Count > MarginSeconds / FrameSeconds)
                    before.Dequeue();
                history?.AddFrame(new VadFrame(Level, threshold, false, false));
                return;
            }
            inUtterance = true;
            foreach (var f in before)
                utterance.AddRange(f);
            before.Clear();
            speechStart = utterance.Count;
        }

        utterance.AddRange(frame);
        history?.AddFrame(new VadFrame(Level, threshold, loud, true));
        if (loud)
        {
            speechEnd = utterance.Count;
            silence = 0;
        }
        else
        {
            silence += frame.Length;
        }

        if (silence >= Samples(PauseSeconds))
        {
            Emit(Math.Min(speechEnd + Samples(MarginSeconds), utterance.Count), UtteranceEnd.Pause);
            inUtterance = false;
            utterance.Clear();
        }
        else if (utterance.Count >= Samples(MaxSeconds))
        {
            Emit(utterance.Count, UtteranceEnd.Cut);
            utterance.Clear();
            speechStart = speechEnd = 0;
        }
    }

    void Emit(int length, UtteranceEnd endedBy)
    {
        if (speechEnd - speechStart < Samples(MinSeconds))
            return;
        var samples = utterance.GetRange(0, length).ToArray();
        history?.AddUtterance(frames - utterance.Count / frame.Length, frames, endedBy, samples, sampleRate);
        UtteranceDetected?.Invoke(samples);
    }

    int Samples(float seconds) => (int)Math.Round(seconds * sampleRate);
}
