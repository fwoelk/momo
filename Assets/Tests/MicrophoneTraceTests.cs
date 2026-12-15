using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

public class MicrophoneTraceTests
{
    const int Rate = 16000;

    XrClawConfig before;
    string folder;
    float time;
    List<string> lines;

    [SetUp]
    public void SetUp()
    {
        before = XrClawConfig.Current;
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        folder = Path.Combine(Path.GetTempPath(), "xrclaw-mic-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        time = 100;
        lines = new List<string>();
        Application.logMessageReceived += Capture;
    }

    [TearDown]
    public void TearDown()
    {
        Application.logMessageReceived -= Capture;
        XrClawConfig.Current = before;
        Directory.Delete(folder, true);
    }

    void Capture(string text, string stackTrace, LogType type) => lines.Add(text);

    MicrophoneTrace Create(bool recordAudio) => new MicrophoneTrace(Rate, folder, recordAudio, () => time);

    string[] Files => Directory.GetFiles(folder, "mic-*.wav").Select(Path.GetFileName).OrderBy(name => name).ToArray();

    static float[] Second(float level)
    {
        var samples = new float[Rate];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = level;
        return samples;
    }

    [Test]
    public void RecordAudioOff_NothingIsSaved()
    {
        var diagnostics = Create(false);
        diagnostics.Opened();
        diagnostics.Delivered(Second(0.1f), true, 1, ListeningState.Listening);

        diagnostics.Slept();
        diagnostics.Woke();
        for (var i = 0; i < 60; i++)
            diagnostics.Update(0.5f, ListeningState.Listening);

        Assert.That(Files, Is.Empty);
    }

    [Test]
    public void RecordAudioOn_SavesAtTheSleepAndTenAndTwentyFiveSecondsAfterTheWake()
    {
        var diagnostics = Create(true);
        diagnostics.Opened();
        diagnostics.Delivered(Second(0.1f), true, 1, ListeningState.Listening);

        diagnostics.Slept();
        diagnostics.Woke();
        for (var i = 0; i < 19; i++)
            diagnostics.Update(0.5f, ListeningState.Listening);   // 9.5 s
        Assert.That(Files.Select(name => name.Substring(name.LastIndexOf('-') + 1)), Is.EqualTo(new[] { "sleep.wav" }));
        for (var i = 0; i < 40; i++)
            diagnostics.Update(0.5f, ListeningState.Listening);   // 29.5 s

        var reasons = Files.Select(name => name.Substring(name.LastIndexOf('-') + 1)).OrderBy(name => name);
        Assert.That(reasons, Is.EqualTo(new[] { "sleep.wav", "wake10.wav", "wake25.wav" }));
    }

    [Test]
    public void LongFrameAfterAWake_CountsAsOneSecond()
    {
        var diagnostics = Create(true);
        diagnostics.Opened();
        diagnostics.Delivered(Second(0.1f), true, 1, ListeningState.Listening);
        diagnostics.Woke();

        diagnostics.Update(14, ListeningState.Listening);

        Assert.That(Files, Is.Empty, "the wake10 recording is 10 s of listening away");
    }

    [Test]
    public void ManyRecordings_OnlyTwentyAreKept()
    {
        for (var i = 0; i < 25; i++)
        {
            var path = Path.Combine(folder, $"mic-0000{i:00}-old.wav");
            File.WriteAllBytes(path, new byte[44]);
            File.SetLastWriteTime(path, new System.DateTime(2026, 1, 1, 0, 0, i));
        }
        var diagnostics = Create(true);
        diagnostics.Opened();
        diagnostics.Delivered(Second(0.1f), true, 1, ListeningState.Listening);

        diagnostics.Slept();

        Assert.That(Files, Has.Length.EqualTo(20));
        Assert.That(Files, Does.Contain("mic-000024-old.wav"), "the newest old file stays");
        Assert.That(Files.Any(name => name.EndsWith("-sleep.wav")), Is.True, "so does the new one");
    }

    [Test]
    public void FarQuieterThanBeforeTheSleep_SavesADegradedRecording()
    {
        var diagnostics = Create(true);
        diagnostics.Opened();
        for (var i = 0; i < 10; i++)
            diagnostics.Delivered(Second(0.0006f), true, 1, ListeningState.Listening);
        diagnostics.Slept();
        diagnostics.Woke();

        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("far quieter than before the sleep"));
        for (var i = 0; i < 4; i++)
            diagnostics.Delivered(Second(0f), true, 1, ListeningState.Listening);

        Assert.That(Files.Any(name => name.EndsWith("-degraded.wav")), Is.True);
    }

    [Test]
    public void LevelWarnAndRecordAudioOff_DoesNothing()
    {
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"WARN\" }", out _);
        var trace = Create(false);

        trace.Opened();
        trace.Woke();
        time += 0.3f;
        trace.Update(0.016f, ListeningState.HearingSpeech);
        trace.Delivered(Second(0.1f), true, 0.016f, ListeningState.HearingSpeech);

        Assert.That(lines.Where(line => line.StartsWith("Microphone")), Is.Empty);
    }

    [Test]
    public void FirstSpeechAfterAWake_IsTimed()
    {
        var diagnostics = Create(false);
        diagnostics.Opened();
        diagnostics.Woke();
        time += 0.3f;

        diagnostics.Update(0.016f, ListeningState.HearingSpeech);

        Assert.That(lines, Does.Contain("Microphone: first speech heard 0.3 s after the wake"));
    }

    [Test]
    public void FirstSamples_AreTimedAfterOpening()
    {
        var diagnostics = Create(false);
        diagnostics.Opened();
        time += 0.12f;

        diagnostics.Delivered(Second(0.1f), true, 0.016f, ListeningState.Listening);
        diagnostics.Delivered(Second(0.1f), true, 0.016f, ListeningState.Listening);

        Assert.That(lines.Count(line => line.StartsWith("Microphone: first samples")), Is.EqualTo(1));
        Assert.That(lines, Does.Contain("Microphone: first samples 120 ms after opening"));
    }
}
