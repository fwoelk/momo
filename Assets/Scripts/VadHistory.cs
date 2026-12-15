using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>How an utterance ended: after the pause, or cut at <see cref="UtteranceDetector.MaxSeconds"/>.</summary>
public enum UtteranceEnd { Pause, Cut }

/// <summary>One frame of 20 ms as <see cref="UtteranceDetector"/> saw it.</summary>
public readonly struct VadFrame
{
    /// <summary>The loudness (RMS) of the frame.</summary>
    public readonly float Level;
    /// <summary>The speech threshold the frame was judged against; infinite for the first frame.</summary>
    public readonly float SpeechThreshold;
    /// <summary>The frame counted as speech: its level was above the speech threshold.</summary>
    public readonly bool Loud;
    /// <summary>An utterance was in progress at this frame, pauses in it included.</summary>
    public readonly bool InUtterance;

    /// <summary>A frame of 20 ms as the detector judged it.</summary>
    public VadFrame(float level, float speechThreshold, bool loud, bool inUtterance)
    {
        Level = level;
        SpeechThreshold = speechThreshold;
        Loud = loud;
        InUtterance = inUtterance;
    }

    /// <summary>All samples were exactly zero.</summary>
    public bool DigitalSilence => Level == 0;
}

/// <summary>An utterance the detector sent on, with the transcript once speech recognition has returned it.</summary>
public class UtteranceRecord
{
    /// <summary>Counts from 1 since the app started; the u1, u2, … of the VAD tab.</summary>
    public int Number { get; }
    /// <summary>The frame (<see cref="VadHistory.FramesProcessed"/>) at which the audio starts, with its margin before the speech.</summary>
    public int StartFrame { get; }
    /// <summary>The frame at which the utterance was sent.</summary>
    public int EndFrame { get; }
    /// <summary>How the utterance ended: after the pause, or cut at the maximum length.</summary>
    public UtteranceEnd EndedBy { get; }
    /// <summary>The loudness of the audio that was sent, in dBFS.</summary>
    public float LevelDb { get; }
    /// <summary>The audio exactly as it was sent to speech recognition; the same array, so a transcript finds its utterance.</summary>
    public float[] Samples { get; }
    /// <summary>The sample rate of <see cref="Samples"/>, in Hz.</summary>
    public int SampleRate { get; }
    /// <summary>When the utterance was sent.</summary>
    public DateTime Time { get; }
    /// <summary>What speech recognition returned; null until it has.</summary>
    public string Transcript { get; internal set; }
    /// <summary>Speech recognition failed for this utterance, so there is no transcript.</summary>
    public bool TranscriptionFailed { get; internal set; }

    /// <summary>The length of the audio, in seconds.</summary>
    public float Seconds => (float)Samples.Length / SampleRate;
    /// <summary>The transcript came back empty.</summary>
    public bool IsEmpty => Transcript != null && ISpeechToText.IsEmpty(Transcript);

    internal UtteranceRecord(int number, int startFrame, int endFrame, UtteranceEnd endedBy, float levelDb, float[] samples, int sampleRate, DateTime time)
    {
        Number = number;
        StartFrame = startFrame;
        EndFrame = endFrame;
        EndedBy = endedBy;
        LevelDb = levelDb;
        Samples = samples;
        SampleRate = sampleRate;
        Time = time;
    }
}

/// <summary>The levels of the background noise detection window.</summary>
public class VadStats
{
    public static readonly VadStats Empty = new VadStats();

    /// <summary>At least one frame has come in; before that there is no speech threshold.</summary>
    public bool HasValue { get; private set; }
    /// <summary>How much of the window is filled, in seconds, up to <see cref="UtteranceDetector.BackgroundNoiseDetectionWindowSeconds"/>.</summary>
    public float FillSeconds { get; private set; }
    /// <summary>The level (RMS) of the quietest frame of the window.</summary>
    public float Min { get; private set; }
    /// <summary>The mean level (RMS) of the frames of the window.</summary>
    public float Mean { get; private set; }
    /// <summary>The median level (RMS) of the frames of the window.</summary>
    public float Median { get; private set; }
    /// <summary>The level (RMS) of the loudest frame of the window.</summary>
    public float Max { get; private set; }
    /// <summary>How many frames of the window are exact zeros.</summary>
    public int DigitalSilenceFrames { get; private set; }
    /// <summary>The background noise level of the window, by the rule of <see cref="UtteranceDetector"/>.</summary>
    public float BackgroundNoiseLevel { get; private set; }
    /// <summary>The speech threshold now; infinite before the first frame.</summary>
    public float SpeechThreshold { get; private set; } = float.PositiveInfinity;
    /// <summary>The speech threshold is the fixed minimum and not the background noise level times its factor.</summary>
    public bool AtMinimum { get; private set; }

    internal static VadStats Of(IReadOnlyList<VadFrame> frames, int window)
    {
        var count = Math.Min(frames.Count, window);
        if (count == 0)
            return Empty;
        var levels = new float[count];
        var zeros = 0;
        for (var i = 0; i < count; i++)
        {
            var frame = frames[frames.Count - count + i];
            levels[i] = frame.Level;
            if (frame.DigitalSilence)
                zeros++;
        }
        Array.Sort(levels);
        var threshold = UtteranceDetector.SpeechThresholdOf(levels);
        return new VadStats
        {
            HasValue = true,
            FillSeconds = count * UtteranceDetector.FrameSeconds,
            Min = levels[0],
            BackgroundNoiseLevel = UtteranceDetector.BackgroundNoiseLevelOf(levels),
            Max = levels[count - 1],
            Mean = levels.Average(),
            Median = count % 2 == 1 ? levels[count / 2] : (levels[count / 2 - 1] + levels[count / 2]) / 2,
            DigitalSilenceFrames = zeros,
            SpeechThreshold = threshold,
            AtMinimum = UtteranceDetector.IsMinimum(levels),
        };
    }
}

/// <summary>
/// What the VAD tab and the mic button's level bar show of the voice activity detection (#196): the last
/// <see cref="TimelineSeconds"/> of frames, the last <see cref="KeptUtterances"/> utterances with their audio and
/// transcript, and the levels of the background noise detection window. <see cref="UtteranceDetector"/> writes into it,
/// <see cref="Pipeline"/> adds the transcripts, everything else only reads. Kept in memory only. Knows nothing of Unity.
/// </summary>
/// <summary>Why the microphone was closed and opened again (#237): by the Reopen button, by the Reset audio system button, or by the watchdog.</summary>
public enum MicrophoneEvent { Reopened, AudioSystemReset, AutoReopened }

/// <summary>A microphone event on the timeline: the frame count when the microphone was closed (no frames come in while it is closed).</summary>
public readonly struct MicrophoneMark
{
    public int Frame { get; }
    public MicrophoneEvent Event { get; }

    public MicrophoneMark(int frame, MicrophoneEvent microphoneEvent)
    {
        Frame = frame;
        Event = microphoneEvent;
    }

    /// <summary>The letter that marks <paramref name="microphoneEvent"/> on the timeline: R, X or A.</summary>
    public static string TagOf(MicrophoneEvent microphoneEvent) => microphoneEvent switch
    {
        MicrophoneEvent.Reopened => "R",
        MicrophoneEvent.AudioSystemReset => "X",
        _ => "A",
    };
}

public class VadHistory
{
    /// <summary>How much of the signal <see cref="Frames"/> keeps, in seconds.</summary>
    public const float TimelineSeconds = 30;
    /// <summary>How many utterances <see cref="Utterances"/> keeps.</summary>
    public const int KeptUtterances = 5;
    /// <summary>The floor of <see cref="Decibels"/>, below which a level is shown as this.</summary>
    public const float FloorDb = -100;

    /// <summary>How many frames the timeline holds.</summary>
    public static readonly int TimelineFrames = (int)Math.Round(TimelineSeconds / UtteranceDetector.FrameSeconds);
    /// <summary>How many frames the background noise detection window holds.</summary>
    public static readonly int WindowFrames = (int)Math.Round(UtteranceDetector.BackgroundNoiseDetectionWindowSeconds / UtteranceDetector.FrameSeconds);

    readonly List<VadFrame> frames = new List<VadFrame>();
    readonly List<UtteranceRecord> utterances = new List<UtteranceRecord>();
    readonly List<MicrophoneMark> marks = new List<MicrophoneMark>();
    readonly Func<DateTime> now;
    int utteranceCount;

    /// <summary>An empty history; <paramref name="now"/> is the clock for <see cref="UtteranceRecord.Time"/>, the system clock if omitted.</summary>
    public VadHistory(Func<DateTime> now = null) => this.now = now ?? (() => DateTime.Now);

    /// <summary>The last <see cref="TimelineSeconds"/> of frames, the oldest first.</summary>
    public IReadOnlyList<VadFrame> Frames => frames;
    /// <summary>The last <see cref="KeptUtterances"/> utterances, the oldest first.</summary>
    public IReadOnlyList<UtteranceRecord> Utterances => utterances;
    /// <summary>The microphone events within the last <see cref="TimelineSeconds"/>, the oldest first.</summary>
    public IReadOnlyList<MicrophoneMark> Marks => marks;
    /// <summary>How many frames have come in since the app started; the clock of the frames and the utterances.</summary>
    public int FramesProcessed { get; private set; }
    /// <summary>The levels of the background noise detection window now.</summary>
    public VadStats Stats => VadStats.Of(frames, WindowFrames);
    /// <summary>The level of the last frame, in dBFS.</summary>
    public float CurrentLevelDb => Decibels(frames.Count == 0 ? 0 : frames[frames.Count - 1].Level);
    /// <summary>An utterance is in progress.</summary>
    public bool UtteranceRunning => frames.Count > 0 && frames[frames.Count - 1].InUtterance;

    /// <summary>The level <paramref name="rms"/> in dBFS, not below <see cref="FloorDb"/>.</summary>
    public static float Decibels(float rms) => Math.Max(20 * (float)Math.Log10(Math.Max(rms, 1e-10f)), FloorDb);

    /// <summary>Adds the next frame; called by <see cref="UtteranceDetector"/>.</summary>
    public void AddFrame(VadFrame frame)
    {
        frames.Add(frame);
        if (frames.Count > TimelineFrames)
            frames.RemoveAt(0);
        FramesProcessed++;
        while (marks.Count > 0 && marks[0].Frame < FramesProcessed - TimelineFrames)
            marks.RemoveAt(0);
    }

    /// <summary>Marks that the microphone was closed now, for <paramref name="microphoneEvent"/>.</summary>
    public void AddMark(MicrophoneEvent microphoneEvent) => marks.Add(new MicrophoneMark(FramesProcessed, microphoneEvent));

    /// <summary>Marks the utterance that was sent with <paramref name="samples"/> as one whose transcription failed.</summary>
    public void SetTranscriptionFailed(float[] samples)
    {
        var utterance = utterances.FirstOrDefault(u => ReferenceEquals(u.Samples, samples));
        if (utterance != null)
            utterance.TranscriptionFailed = true;
    }

    /// <summary>The utterance in progress was discarded (muting, a typed message): it no longer runs.</summary>
    public void DiscardRunningUtterance() => EndRunningUtterance();

    // The last frame is where the utterance in progress ends.
    void EndRunningUtterance()
    {
        if (!UtteranceRunning)
            return;
        var last = frames[frames.Count - 1];
        frames[frames.Count - 1] = new VadFrame(last.Level, last.SpeechThreshold, last.Loud, false);
    }

    /// <summary>Adds an utterance the detector has sent, from <paramref name="startFrame"/> to <paramref name="endFrame"/>.</summary>
    public void AddUtterance(int startFrame, int endFrame, UtteranceEnd endedBy, float[] samples, int sampleRate)
    {
        EndRunningUtterance();   // the frame that sent it was still part of it
        var sum = 0.0;
        foreach (var s in samples)
            sum += (double)s * s;
        var level = Decibels((float)Math.Sqrt(sum / samples.Length));
        utterances.Add(new UtteranceRecord(++utteranceCount, startFrame, endFrame, endedBy, level, samples, sampleRate, now()));
        if (utterances.Count > KeptUtterances)
            utterances.RemoveAt(0);
    }

    /// <summary>Sets the transcript of the utterance that was sent with <paramref name="samples"/>; ignored when it has left the list.</summary>
    public void SetTranscript(float[] samples, string transcript)
    {
        var utterance = utterances.FirstOrDefault(u => ReferenceEquals(u.Samples, samples));
        if (utterance != null)
            utterance.Transcript = transcript;
    }
}
