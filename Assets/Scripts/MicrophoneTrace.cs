using System;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// What <see cref="MicrophoneInput"/> tells about itself while the microphone is being debugged (#130; not the
/// VAD tab, which is for the user): how long the
/// stream takes to deliver, how long after a wake the first speech is heard, the state changes, the loudness every 5 s,
/// and, with <see cref="XrClawConfig.RecordAudio"/>, WAV files of the last 30 s at the sleep, 10 s and 25 s after
/// a wake, and when the signal stays far below the level before the sleep (<see cref="MicrophoneReport"/>).
/// The messages need the log level LOG. With neither LOG nor recordAudio it does nothing.
/// </summary>
public class MicrophoneTrace
{
    const float RecordedSeconds = 30;
    const float EarlyWakeRecordingSeconds = 10;
    const float LateWakeRecordingSeconds = 25;
    const float LogSeconds = 5;
    const float LongFrameSeconds = 1;   // the frame after a wake is long and counts as one second
    const int MaxRecordings = 20;

    readonly bool enabled;
    readonly MicrophoneReport report;
    readonly RollingRecorder recorder;   // null unless audio is recorded
    readonly string folder;
    readonly Func<float> now;
    ListeningState loggedState;
    float openedAt, wakeAt = -1;   // when the stream was opened and the headset woke up; -1 for none
    float sinceWake = -1;   // while the recordings after the wake are due
    float logTime, peak;
    bool waitingForSamples;

    /// <param name="recordingFolder">Where the WAV files go (the app's data folder).</param>
    /// <param name="now">Seconds, for the timings (Time.realtimeSinceStartup).</param>
    public MicrophoneTrace(int sampleRate, string recordingFolder, bool recordAudio, Func<float> now)
    {
        folder = recordingFolder;
        this.now = now;
        enabled = recordAudio || AppLog.LogEnabled;
        report = new MicrophoneReport(sampleRate);
        report.Degraded += () =>
        {
            AppLog.Warn($"Microphone: far quieter than before the sleep (room noise then {report.Floor:0.0000}); {Probe()}");
            Save("degraded");
        };
        if (recordAudio)
            recorder = new RollingRecorder(sampleRate, RecordedSeconds);
    }

    /// <summary>The stream was opened.</summary>
    public void Opened()
    {
        if (!enabled)
            return;
        openedAt = now();
        waitingForSamples = true;
    }

    /// <summary>The application is paused (the headset sleeps).</summary>
    public void Slept()
    {
        if (!enabled)
            return;
        AppLog.Log($"Microphone: application paused; {Probe()}");
        report.Slept();
        if (recorder != null && recorder.Count > 0)
            Save("sleep");
    }

    /// <summary>The application resumes.</summary>
    public void Woke()
    {
        if (!enabled)
            return;
        AppLog.Log($"Microphone: application resumed; {Probe()}");
        sinceWake = 0;
        wakeAt = now();
    }

    /// <summary>Called every frame while the microphone is open.</summary>
    public void Update(float deltaTime, ListeningState state)
    {
        if (!enabled)
            return;
        if (state != loggedState)
        {
            AppLog.Log($"Microphone: {loggedState} -> {state}");
            loggedState = state;
            if (state == ListeningState.HearingSpeech && wakeAt >= 0)
            {
                AppLog.Log($"Microphone: first speech heard {now() - wakeAt:0.0} s after the wake");
                wakeAt = -1;
            }
        }
        if (sinceWake < 0)
            return;
        var before = sinceWake;
        sinceWake += Math.Min(deltaTime, LongFrameSeconds);
        if (before < EarlyWakeRecordingSeconds && sinceWake >= EarlyWakeRecordingSeconds)
            Save("wake10");
        if (sinceWake >= LateWakeRecordingSeconds)
        {
            Save("wake25");
            sinceWake = -1;
        }
    }

    /// <summary>Called with the samples read in a frame. <paramref name="listened"/> is false while the agent speaks, when the signal says nothing.</summary>
    public void Delivered(float[] samples, bool listened, float deltaTime, ListeningState state)
    {
        if (!enabled)
            return;
        if (waitingForSamples)
        {
            waitingForSamples = false;
            AppLog.Log($"Microphone: first samples {(now() - openedAt) * 1000:0} ms after opening");
        }
        recorder?.Add(samples);
        if (listened)
            report.Feed(samples);
        if (!AppLog.LogEnabled)
            return;
        foreach (var sample in samples)
            peak = Math.Max(peak, Math.Abs(sample));
        logTime += deltaTime;
        if (logTime > LogSeconds)
        {
            AppLog.Log($"Microphone: peak {peak:0.0000} in the last {logTime:0} s, last second rms {report.LastRms:0.0000}, state {state}, {Probe()}");
            logTime = 0;
            peak = 0;
        }
    }

    static string Probe() => AppLog.LogEnabled ? RecordingProbe.Describe() : "";

    // Saves the last seconds of the signal, to listen to it: adb pull the file from the app's data folder.
    void Save(string reason)
    {
        if (recorder == null)
            return;
        var path = Path.Combine(folder, $"mic-{DateTime.Now:HHmmss}-{reason}.wav");
        try
        {
            recorder.Save(path);
            AppLog.Log($"Microphone: saved the last {RecordedSeconds:0} s to {path}");
            foreach (var old in new DirectoryInfo(folder).GetFiles("mic-*.wav").OrderByDescending(f => f.LastWriteTime).Skip(MaxRecordings))
                old.Delete();
        }
        catch (Exception e)
        {
            AppLog.Warn($"Microphone: could not save {path}: {e.Message}");
        }
    }
}
