using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class UtteranceDetectorTests
{
    const int Rate = 16000;
    const float NoiseRms = 0.001f;

    UtteranceDetector detector;
    List<float[]> utterances;
    Random random;

    [SetUp]
    public void SetUp()
    {
        detector = new UtteranceDetector(Rate);
        utterances = new List<float[]>();
        detector.UtteranceDetected += utterances.Add;
        random = new Random(1);
    }

    [Test]
    public void SpeechAfterSilence_IsReportedWithAMarginBeforeAndAfter()
    {
        Feed(Noise(2), Speech(1), Noise(1.5f));

        Assert.That(utterances, Has.Count.EqualTo(1));
        Assert.That(Seconds(utterances[0]), Is.EqualTo(0.3f + 1 + 0.3f).Within(0.001f));
        Assert.That(Rms(utterances[0].Take(Rate / 4)), Is.LessThan(0.01f), "the margin before is the noise before the speech");
    }

    [Test]
    public void SpeechAfterSilence_IsReportedOnlyAfterThePause()
    {
        Feed(Noise(2), Speech(1), Noise(0.9f));

        Assert.That(utterances, Is.Empty);
        Assert.That(detector.HearsSpeech, Is.True);

        Feed(Noise(0.1f));

        Assert.That(utterances, Has.Count.EqualTo(1));
        Assert.That(detector.HearsSpeech, Is.False);
    }

    [Test]
    public void PauseShorterThanTheLimit_KeepsOneUtterance()
    {
        Feed(Noise(2), Speech(0.5f), Noise(0.6f), Speech(0.5f), Noise(1.5f));

        Assert.That(utterances, Has.Count.EqualTo(1));
        Assert.That(Seconds(utterances[0]), Is.EqualTo(0.3f + 1.6f + 0.3f).Within(0.001f));
    }

    [Test]
    public void PauseLongerThanTheLimit_SplitsTheUtterance()
    {
        Feed(Noise(2), Speech(0.5f), Noise(1.2f), Speech(0.5f), Noise(1.5f));

        Assert.That(utterances, Has.Count.EqualTo(2));
        Assert.That(Seconds(utterances[0]), Is.EqualTo(0.3f + 0.5f + 0.3f).Within(0.001f));
    }

    [Test]
    public void PauseSeconds_SetsTheLimit()
    {
        detector.PauseSeconds = 0.5f;

        Feed(Noise(2), Speech(0.5f), Noise(0.6f), Speech(0.5f), Noise(1.5f));

        Assert.That(utterances, Has.Count.EqualTo(2));
    }

    [Test]
    public void NoiseShorterThanTheMinimumLength_IsDropped()
    {
        Feed(Noise(2), Speech(0.2f), Noise(1.5f));

        Assert.That(utterances, Is.Empty);
    }

    [Test]
    public void SpeechLongerThanTheCap_IsCutAndSentAndGoesOn()
    {
        Feed(Noise(2), Syllables(31), Noise(1.5f));

        Assert.That(utterances, Has.Count.EqualTo(2));
        Assert.That(Seconds(utterances[0]), Is.EqualTo(30).Within(0.001f));
        Assert.That(Seconds(utterances[1]), Is.EqualTo(31 + 0.3f + 0.3f - 30).Within(0.15f));
    }

    [Test]
    public void RisingBackgroundNoise_IsNotSpeech()
    {
        // From the noise of a quiet room to a ten times louder one within 15 s.
        var rising = new List<float>();
        for (var i = 0; i < 750; i++)
            rising.AddRange(Noise(0.02f, NoiseRms * MathF.Pow(10, i / 750f)));
        Feed(Noise(2), rising.ToArray(), Noise(5, NoiseRms * 10));

        Assert.That(utterances, Is.Empty);
        Assert.That(detector.SpeechThreshold, Is.GreaterThan(NoiseRms * 10));

        Feed(Speech(1), Noise(1.5f, NoiseRms * 10));

        Assert.That(utterances, Has.Count.EqualTo(1));
    }

    [Test]
    public void Reset_DiscardsTheUtteranceInProgress()
    {
        Feed(Noise(2), Speech(1));
        detector.Reset();
        Feed(Noise(1.5f));

        Assert.That(utterances, Is.Empty);
    }

    // The rule, as functions of the levels of a background noise detection window (#196: the VAD tab uses them too).

    [Test]
    public void TheRule_BackgroundNoiseLevelIsTheQuietestFrame_AndTheSpeechThresholdFourTimesIt()
    {
        var window = new[] { 0.5f, 0.01f, 0.2f };

        Assert.That(UtteranceDetector.BackgroundNoiseLevelOf(window), Is.EqualTo(0.01f));
        Assert.That(UtteranceDetector.SpeechThresholdOf(window), Is.EqualTo(0.04f).Within(1e-6f));
        Assert.That(UtteranceDetector.IsMinimum(window), Is.False);
    }

    [Test]
    public void TheRule_ASpeechThresholdBelowTheMinimum_IsTheMinimum()
    {
        var window = new[] { 0.0001f, 0.3f };

        Assert.That(UtteranceDetector.SpeechThresholdOf(window), Is.EqualTo(UtteranceDetector.MinSpeechThreshold));
        Assert.That(UtteranceDetector.IsMinimum(window), Is.True);
    }

    [Test]
    public void TheRule_ABackgroundNoiseLevelTimesTheFactorEqualToTheMinimum_IsNotPinned()
    {
        var window = new[] { UtteranceDetector.MinSpeechThreshold / UtteranceDetector.SpeechThresholdFactor };

        Assert.That(UtteranceDetector.IsMinimum(window), Is.False);
    }

    [Test]
    public void TheRule_WithoutFrames_ThereIsNoSpeechThreshold()
    {
        Assert.That(UtteranceDetector.SpeechThresholdOf(new float[0]), Is.EqualTo(float.PositiveInfinity));
        Assert.That(UtteranceDetector.IsMinimum(new float[0]), Is.False);
        Assert.That(UtteranceDetector.BackgroundNoiseLevelOf(new float[0]), Is.EqualTo(0));
    }

    // In blocks of a size that does not fit the frames, as the microphone delivers them.
    void Feed(params float[][] parts)
    {
        var samples = parts.SelectMany(p => p).ToArray();
        for (var start = 0; start < samples.Length; start += 267)
        {
            var block = samples.Skip(start).Take(267).ToArray();
            detector.Process(block, block.Length);
        }
    }

    float[] Noise(float seconds, float rms = NoiseRms)
    {
        // Uniform noise in -a..a has an RMS of a / sqrt(3).
        var amplitude = rms * MathF.Sqrt(3);
        return Enumerable.Range(0, (int)Math.Round(seconds * Rate)).Select(_ => (float)(random.NextDouble() * 2 - 1) * amplitude).ToArray();
    }

    static float[] Speech(float seconds) =>
        Enumerable.Range(0, (int)Math.Round(seconds * Rate)).Select(i => 0.3f * MathF.Sin(2 * MathF.PI * 200 * i / Rate)).ToArray();

    // Speech of 0.2 s with gaps of 0.1 s, as between syllables: loud all the time, it would become the background noise.
    float[] Syllables(float seconds)
    {
        var samples = new List<float>();
        while (samples.Count < seconds * Rate)
            samples.AddRange(Speech(0.2f).Concat(Noise(0.1f)));
        return samples.Take((int)Math.Round(seconds * Rate)).ToArray();
    }

    static float Seconds(float[] samples) => (float)samples.Length / Rate;

    static float Rms(IEnumerable<float> samples) => MathF.Sqrt(samples.Average(s => s * s));
}
