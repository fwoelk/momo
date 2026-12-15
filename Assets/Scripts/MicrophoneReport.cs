using System;
using System.Collections.Generic;

/// <summary>
/// Measures the microphone signal per second and notices when it falls far below its level before the headset slept
/// (#114). The level before is the quietest second of the last minute, which is the room noise; the level after is
/// compared with it second by second.
/// </summary>
public class MicrophoneReport
{
    const float FloorSeconds = 60;      // the room noise is taken from this much time before the sleep
    const int MinimumFloorSeconds = 5;  // without that much history only a dead stream counts as degraded
    const int DegradedSeconds = 3;      // this many quiet seconds in a row after the wake
    const float DegradedRatio = 0.5f;   // quieter than this part of the room noise before
    const float DeadLevel = 0.0001f;    // a live microphone always has more noise than this

    readonly int sampleRate;
    readonly Queue<float> peaks = new Queue<float>();   // of the last seconds, oldest first
    int secondCount;
    float secondPeak, secondSquares;
    bool afterWake, reported;
    int quietSeconds;

    public MicrophoneReport(int sampleRate) => this.sampleRate = sampleRate;

    /// <summary>The room noise before the last sleep: the quietest second of the minute before, or 0 if there was no such history yet.</summary>
    public float Floor { get; private set; }

    /// <summary>The loudest sample of the last whole second.</summary>
    public float LastPeak { get; private set; }

    /// <summary>The RMS of the last whole second.</summary>
    public float LastRms { get; private set; }

    /// <summary>Called once after a wake when the signal stays far below <see cref="Floor"/>.</summary>
    public event Action Degraded;

    /// <summary>Adds samples (mono, -1..1). Seconds in which nobody listened (the agent spoke) are not to be fed.</summary>
    public void Feed(float[] samples)
    {
        foreach (var sample in samples)
        {
            var value = Math.Abs(sample);
            if (value > secondPeak)
                secondPeak = value;
            secondSquares += sample * sample;
            if (++secondCount == sampleRate)
                EndSecond();
        }
    }

    /// <summary>The headset goes to sleep: remembers the room noise and starts over.</summary>
    public void Slept()
    {
        if (peaks.Count >= MinimumFloorSeconds)
            Floor = Min(peaks);
        peaks.Clear();
        secondCount = 0;
        secondPeak = secondSquares = 0;
        afterWake = true;
        reported = false;
        quietSeconds = 0;
    }

    void EndSecond()
    {
        LastPeak = secondPeak;
        LastRms = (float)Math.Sqrt(secondSquares / secondCount);
        secondCount = 0;
        secondPeak = secondSquares = 0;

        var quiet = afterWake && LastPeak < Math.Max(Floor * DegradedRatio, DeadLevel);
        quietSeconds = quiet ? quietSeconds + 1 : 0;
        if (quietSeconds >= DegradedSeconds && !reported)
        {
            reported = true;
            Degraded?.Invoke();
        }
        if (quiet)
            return;   // not the room noise
        peaks.Enqueue(LastPeak);
        while (peaks.Count > FloorSeconds)
            peaks.Dequeue();
    }

    static float Min(IEnumerable<float> values)
    {
        var min = float.MaxValue;
        foreach (var value in values)
            min = Math.Min(min, value);
        return min;
    }
}
