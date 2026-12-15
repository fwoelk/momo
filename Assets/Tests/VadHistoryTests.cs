using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>What the <see cref="VadHistory"/> shows of an <see cref="UtteranceDetector"/>, checked against synthetic signals of a known level (#196).</summary>
public class VadHistoryTests
{
    const int Rate = 16000;
    const float Quiet = 0.001f;

    VadHistory history;
    UtteranceDetector detector;
    List<float[]> sent;

    [SetUp]
    public void SetUp()
    {
        history = new VadHistory();
        detector = new UtteranceDetector(Rate, 1, history);
        sent = new List<float[]>();
        detector.UtteranceDetected += sent.Add;
    }

    [Test]
    public void AnUtteranceThatWasSent_NoLongerRuns_AtTheFrameThatSentIt()
    {
        history.AddFrame(new VadFrame(0.1f, 0.01f, true, true));
        Assert.That(history.UtteranceRunning, Is.True);

        history.AddUtterance(0, 1, UtteranceEnd.Pause, new float[] { 0.1f }, Rate);

        Assert.That(history.UtteranceRunning, Is.False);
    }

    [Test]
    public void BeforeTheFirstFrame_ThereIsNoSpeechThreshold()
    {
        Assert.That(history.Stats.HasValue, Is.False);
        Assert.That(history.Stats.SpeechThreshold, Is.EqualTo(float.PositiveInfinity));
        Assert.That(history.Frames, Is.Empty);
    }

    [Test]
    public void AConstantLevel_ShowsBackgroundNoiseLevelSpeechThresholdAndFill()
    {
        Feed(Level(1.2f, 0.01f));

        var stats = history.Stats;
        Assert.That(stats.HasValue, Is.True);
        Assert.That(stats.FillSeconds, Is.EqualTo(1.2f).Within(0.001f));
        Assert.That(stats.BackgroundNoiseLevel, Is.EqualTo(0.01f).Within(1e-5f));
        Assert.That(stats.SpeechThreshold, Is.EqualTo(0.04f).Within(1e-4f));
        Assert.That(stats.AtMinimum, Is.False);
        Assert.That(stats.Max, Is.EqualTo(0.01f).Within(1e-5f));
        Assert.That(stats.Mean, Is.EqualTo(0.01f).Within(1e-5f));
        Assert.That(stats.Median, Is.EqualTo(0.01f).Within(1e-5f));
    }

    [Test]
    public void TheStatsAgreeWithTheDetector()
    {
        Feed(Level(2, 0.003f), Level(1, 0.02f), Level(0.5f, 0.005f));

        Assert.That(history.Stats.BackgroundNoiseLevel, Is.EqualTo(detector.BackgroundNoiseLevel).Within(1e-6f));
        Assert.That(history.Stats.SpeechThreshold, Is.EqualTo(detector.SpeechThreshold).Within(1e-6f));
        Assert.That(history.Stats.AtMinimum, Is.EqualTo(detector.IsSpeechThresholdAtMinimum));
        Assert.That(history.Stats.FillSeconds, Is.EqualTo(detector.WindowFillSeconds).Within(1e-4f));
    }

    [Test]
    public void MinMeanMedianMax_AreOverTheWindowOnly()
    {
        // 10 s of 0.5 fall out of the window of 5 s: 3 s of 0.002 and 2 s of 0.01 are left.
        Feed(Level(10, 0.5f), Level(3, 0.002f), Level(2, 0.01f));

        var stats = history.Stats;
        Assert.That(stats.FillSeconds, Is.EqualTo(5).Within(0.001f));
        Assert.That(stats.Min, Is.EqualTo(0.002f).Within(1e-5f));
        Assert.That(stats.Max, Is.EqualTo(0.01f).Within(1e-5f));
        Assert.That(stats.Mean, Is.EqualTo((3 * 0.002f + 2 * 0.01f) / 5).Within(1e-5f));
        Assert.That(stats.Median, Is.EqualTo(0.002f).Within(1e-5f));
    }

    [Test]
    public void SpeechThresholdIsAtMinimumWhenBackgroundNoiseTimesFourIsBelowIt_AndOnlyThen()
    {
        Feed(Level(1, 0.0001f));
        Assert.That(history.Stats.AtMinimum, Is.True);
        Assert.That(history.Stats.SpeechThreshold, Is.EqualTo(UtteranceDetector.MinSpeechThreshold));
        Assert.That(detector.IsSpeechThresholdAtMinimum, Is.True);

        SetUp();
        Feed(Level(1, 0.01f));
        Assert.That(history.Stats.AtMinimum, Is.False);
        Assert.That(detector.IsSpeechThresholdAtMinimum, Is.False);
    }

    [Test]
    public void AFrameOfDigitalSilence_IsCountedAndSetsTheBackgroundNoiseLevelToZero()
    {
        Feed(Level(1, 0.01f), Level(0.1f, 0), Level(1, 0.01f));

        Assert.That(history.Stats.DigitalSilenceFrames, Is.EqualTo(5));
        Assert.That(history.Stats.BackgroundNoiseLevel, Is.EqualTo(0));
        Assert.That(history.Stats.AtMinimum, Is.True);
        Assert.That(history.Frames.Count(f => f.DigitalSilence), Is.EqualTo(5));
    }

    [Test]
    public void TheTimelineKeepsThe30SecondsBefore()
    {
        Feed(Level(40, Quiet));

        Assert.That(history.Frames, Has.Count.EqualTo(1500));
        Assert.That(history.FramesProcessed, Is.EqualTo(2000));
    }

    [Test]
    public void FramesAboveTheSpeechThreshold_AreLoud_AndFramesOfAnUtteranceAreMarked()
    {
        Feed(Level(2, Quiet), Level(1, 0.3f), Level(0.5f, Quiet));

        var frames = history.Frames.ToArray();
        Assert.That(frames[99].Loud, Is.False);
        Assert.That(frames[99].InUtterance, Is.False);
        Assert.That(frames[100].Loud, Is.True);
        Assert.That(frames[100].InUtterance, Is.True);
        Assert.That(frames[160].Loud, Is.False);
        Assert.That(frames[160].InUtterance, Is.True, "the pause belongs to the utterance until it ends");
        Assert.That(history.UtteranceRunning, Is.True);
        Assert.That(history.CurrentLevelDb, Is.EqualTo(-60).Within(0.1f));
    }

    [Test]
    public void AnUtteranceEndedByAPause_IsKeptWithItsSpanAndLevel()
    {
        Feed(Level(2, Quiet), Level(1, 0.3f), Level(1.5f, Quiet));

        Assert.That(history.Utterances, Has.Count.EqualTo(1));
        var utterance = history.Utterances[0];
        Assert.That(utterance.Number, Is.EqualTo(1));
        Assert.That(utterance.EndedBy, Is.EqualTo(UtteranceEnd.Pause));
        Assert.That(utterance.StartFrame, Is.EqualTo(85), "0.3 s before the first loud frame (frame 100)");
        Assert.That(utterance.EndFrame, Is.EqualTo(200), "sent after 1 s of pause after frame 150");
        Assert.That(utterance.Seconds, Is.EqualTo(1.6f).Within(0.001f));
        Assert.That(utterance.LevelDb, Is.EqualTo(-12.5f).Within(0.1f));   // sqrt(50 / 80 * 0.3²) = 0.237
        Assert.That(utterance.Samples, Is.SameAs(sent[0]));
        Assert.That(utterance.SampleRate, Is.EqualTo(Rate));
        Assert.That(utterance.Transcript, Is.Null);
        Assert.That(history.UtteranceRunning, Is.False);
    }

    [Test]
    public void AnUtteranceCutAt30Seconds_IsMarkedAsCut_AndSpeechGoesOnAsTheNext()
    {
        Feed(Level(2, Quiet), Syllables(31), Level(1.5f, Quiet));

        Assert.That(history.Utterances, Has.Count.EqualTo(2));
        Assert.That(history.Utterances[0].EndedBy, Is.EqualTo(UtteranceEnd.Cut));
        Assert.That(history.Utterances[0].EndFrame - history.Utterances[0].StartFrame, Is.EqualTo(1500));
        Assert.That(history.Utterances[1].EndedBy, Is.EqualTo(UtteranceEnd.Pause));
        Assert.That(history.Utterances[1].Number, Is.EqualTo(2));
    }

    [Test]
    public void SpeechShorterThanTheMinimum_IsNotAnUtterance()
    {
        Feed(Level(2, Quiet), Level(0.2f, 0.3f), Level(1.5f, Quiet));

        Assert.That(history.Utterances, Is.Empty);
    }

    [Test]
    public void OnlyTheLast5UtterancesAreKept()
    {
        Feed(Level(2, Quiet));
        for (var i = 0; i < 6; i++)
            Feed(Level(0.5f, 0.3f), Level(1.5f, Quiet));

        Assert.That(history.Utterances.Select(u => u.Number), Is.EqualTo(new[] { 2, 3, 4, 5, 6 }));
    }

    [Test]
    public void ATranscript_IsFoundByTheSamplesThatWereSent()
    {
        Feed(Level(2, Quiet), Level(1, 0.3f), Level(1.5f, Quiet), Level(1, 0.3f), Level(1.5f, Quiet));

        history.SetTranscript(sent[1], "[BLANK_AUDIO]");
        history.SetTranscript(sent[0], "Hello there");

        Assert.That(history.Utterances[0].Transcript, Is.EqualTo("Hello there"));
        Assert.That(history.Utterances[0].IsEmpty, Is.False);
        Assert.That(history.Utterances[1].IsEmpty, Is.True);
        history.SetTranscript(new float[1], "unknown utterance");   // one that has left the list is ignored
    }

    [Test]
    public void AFailedTranscription_IsMarked_AndIsNotAnEmptyTranscript()
    {
        Feed(Level(2, Quiet), Level(1, 0.3f), Level(1.5f, Quiet));

        history.SetTranscriptionFailed(sent[0]);

        Assert.That(history.Utterances[0].TranscriptionFailed, Is.True);
        Assert.That(history.Utterances[0].Transcript, Is.Null);
        Assert.That(history.Utterances[0].IsEmpty, Is.False);
    }

    [Test]
    public void Reset_KeepsTheWindowAndTheHistory()
    {
        Feed(Level(2, 0.01f), Level(1, 0.3f));
        var frames = history.FramesProcessed;

        detector.Reset();
        Feed(Level(0.5f, 0.01f));

        Assert.That(history.FramesProcessed, Is.EqualTo(frames + 25));
        Assert.That(history.Stats.FillSeconds, Is.EqualTo(3.5f).Within(0.001f));
        Assert.That(history.Utterances, Is.Empty);
        Assert.That(history.UtteranceRunning, Is.False);
    }

    [Test]
    public void Reset_EndsTheUtteranceInProgressAtOnce_SoMutingDoesNotLeaveItRunning()
    {
        Feed(Level(2, Quiet), Level(0.5f, 0.3f));
        Assert.That(history.UtteranceRunning, Is.True);

        detector.Reset();

        Assert.That(history.UtteranceRunning, Is.False);
        Assert.That(history.Frames.Last().InUtterance, Is.False);
        Assert.That(history.Frames.Last().Loud, Is.True, "what the frame was is kept");
    }

    // A signal whose every sample has the value of its level, so that its RMS is exactly that. In blocks that do not fit the frames.
    static float[] Level(float seconds, float level) =>
        Enumerable.Repeat(level, (int)Math.Round(seconds * Rate)).ToArray();

    // Loud for 0.2 s with gaps of 0.1 s, as between syllables: the quiet gaps keep the background noise level low.
    static float[] Syllables(float seconds)
    {
        var samples = new List<float>();
        while (samples.Count < seconds * Rate)
            samples.AddRange(Level(0.2f, 0.3f).Concat(Level(0.1f, Quiet)));
        return samples.Take((int)Math.Round(seconds * Rate)).ToArray();
    }

    void Feed(params float[][] parts)
    {
        var samples = parts.SelectMany(p => p).ToArray();
        for (var start = 0; start < samples.Length; start += 267)
        {
            var block = samples.Skip(start).Take(267).ToArray();
            detector.Process(block, block.Length);
        }
    }

    // Marks of the microphone being closed and opened again (#237)

    [Test]
    public void AMark_IsAtTheFrameWhereTheMicrophoneWasClosed_AndKeepsItsKind()
    {
        for (var i = 0; i < 5; i++)
            history.AddFrame(new VadFrame(0.01f, 0.1f, false, false));

        history.AddMark(MicrophoneEvent.AudioSystemReset);

        Assert.That(history.Marks.Count, Is.EqualTo(1));
        Assert.That(history.Marks[0].Frame, Is.EqualTo(5));
        Assert.That(history.Marks[0].Event, Is.EqualTo(MicrophoneEvent.AudioSystemReset));
    }

    [Test]
    public void AMark_LeavesTheTimeline_WithTheFramesItBelongedTo()
    {
        history.AddMark(MicrophoneEvent.Reopened);
        for (var i = 0; i < VadHistory.TimelineFrames - 1; i++)
            history.AddFrame(new VadFrame(0.01f, 0.1f, false, false));
        Assert.That(history.Marks.Count, Is.EqualTo(1));

        history.AddFrame(new VadFrame(0.01f, 0.1f, false, false));
        history.AddFrame(new VadFrame(0.01f, 0.1f, false, false));

        Assert.That(history.Marks, Is.Empty);
    }

    [Test]
    public void TheTagOfAMark_IsOneLetterPerKind()
    {
        Assert.That(MicrophoneMark.TagOf(MicrophoneEvent.Reopened), Is.EqualTo("R"));
        Assert.That(MicrophoneMark.TagOf(MicrophoneEvent.AudioSystemReset), Is.EqualTo("X"));
        Assert.That(MicrophoneMark.TagOf(MicrophoneEvent.AutoReopened), Is.EqualTo("A"));
    }
}
