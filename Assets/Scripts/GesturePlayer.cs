using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The axis a gesture turns the sphere about; pitch is positive when the face goes up.</summary>
public enum GestureAxis { Pitch, Yaw, Roll }

/// <summary>
/// The way a gesture moves: <see cref="Dip"/> reaches the angle and leaves it again each cycle, in one direction (a nod);
/// <see cref="Swing"/> goes to both sides, as a sine (a shake); <see cref="Tilt"/> eases in, holds and eases out (a doubt).
/// </summary>
public enum GestureShape { Dip, Swing, Tilt }

/// <summary>
/// Plays the agent's gestures, one-off head movements such as a nod (#7, docs/research/head-gestures.md), from the table
/// <c>Resources/Gestures.json</c>. A gesture is a rotation that <see cref="EmotionPosture"/> adds to the posture; this class
/// says which rotation, step by step. One gesture plays at a time: asking for another while one plays replaces it at once (#365).
/// </summary>
public class GesturePlayer
{
    [Serializable]
    class Entry
    {
        public string name;
        public string axis;
        public string shape;
        public float angle;
        public float cycles;
        public float cycleSeconds;
        public float decay;
        public float inSeconds;
        public float holdSeconds;
        public float outSeconds;
    }

    [Serializable]
    class Table
    {
        public Entry[] gestures;
    }

    class Gesture
    {
        public GestureAxis Axis;
        public GestureShape Shape;
        public float Angle, Cycles, CycleSeconds, Decay, InSeconds, HoldSeconds, OutSeconds;

        public float Duration => Shape == GestureShape.Tilt ? InSeconds + HoldSeconds + OutSeconds : Cycles * CycleSeconds;
    }

    readonly Dictionary<string, Gesture> gestures = new Dictionary<string, Gesture>();
    Gesture playing;
    float elapsed;

    /// <summary>Reads the gestures from the JSON of the table. An axis or shape that is none of the enum's throws, so a typo shows at start.</summary>
    public GesturePlayer(string json)
    {
        foreach (var e in JsonUtility.FromJson<Table>(json).gestures)
            gestures[e.name] = new Gesture
            {
                Axis = Enum.Parse<GestureAxis>(e.axis, true),
                Shape = Enum.Parse<GestureShape>(e.shape, true),
                Angle = e.angle, Cycles = e.cycles, CycleSeconds = e.cycleSeconds, Decay = e.decay,
                InSeconds = e.inSeconds, HoldSeconds = e.holdSeconds, OutSeconds = e.outSeconds,
            };
    }

    public bool IsPlaying => playing != null;

    /// <summary>Starts the head gesture of that name, from its start, in place of one that plays. False when there is none of that name.</summary>
    public bool Play(string name)
    {
        if (!gestures.TryGetValue(name, out var gesture))
            return false;
        playing = gesture;
        elapsed = 0;
        return true;
    }

    /// <summary>Advances the playing gesture by deltaTime seconds and returns its rotation now; identity when none plays.</summary>
    public Quaternion Step(float deltaTime)
    {
        if (playing == null)
            return Quaternion.identity;
        elapsed += deltaTime;
        if (elapsed >= playing.Duration)
        {
            playing = null;
            return Quaternion.identity;
        }
        var angle = playing.Angle * Wave(playing);
        switch (playing.Axis)
        {
            case GestureAxis.Pitch: return Quaternion.Euler(angle, 0, 0);
            case GestureAxis.Yaw: return Quaternion.Euler(0, angle, 0);
            default: return Quaternion.Euler(0, 0, angle);
        }
    }

    // The size of the movement now, as a fraction of the gesture's angle.
    float Wave(Gesture g)
    {
        if (g.Shape == GestureShape.Tilt)
        {
            if (elapsed < g.InSeconds)
                return Mathf.SmoothStep(0, 1, elapsed / g.InSeconds);
            var leaving = elapsed - g.InSeconds - g.HoldSeconds;
            return leaving <= 0 ? 1 : Mathf.SmoothStep(1, 0, leaving / g.OutSeconds);
        }
        // Dip and swing: each cycle is smaller than the one before by the decay.
        var cycle = Mathf.FloorToInt(elapsed / g.CycleSeconds);
        var phase = elapsed / g.CycleSeconds - cycle;
        var wave = g.Shape == GestureShape.Swing ? Mathf.Sin(2 * Mathf.PI * phase) : Mathf.Pow(Mathf.Sin(Mathf.PI * phase), 2);
        return Mathf.Pow(g.Decay, cycle) * wave;
    }
}
