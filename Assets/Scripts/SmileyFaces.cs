using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// Parameters of one smiley face. Field names match Assets/Smiley/emotion_faces.json
/// (read with <see cref="JsonUtility"/>), units are pixels of a 2048x1024 texture.
/// </summary>
[Serializable]
public class FaceParams
{
    public float[] pad;          // position in the PAD cube: pleasure, arousal, dominance (-1..1)
    public string label;
    public float brow_tilt;      // -1 inner end down (angry) .. +1 inner end up (worried)
    public float brow_raise;
    public float brow_arch;
    public float eye_top;        // bulge of upper lid curve, positive = up
    public float eye_bottom;     // bulge of lower lid curve, positive = up
    public float mouth_width;
    public float mouth_curve;    // positive = smile
    public float mouth_open;
    public float mouth_slant;    // lopsided mouth: positive = right corner up, left corner down; 0 if missing in the JSON
    public float mouth_round;    // 0 = lips as two arcs meeting in the corners, 1 = oval mouth without teeth; 0 if missing in the JSON
    public PostureParams posture;   // the reference posture designed with this face (docs/adr/0013)

    public const int Count = 10;

    public float[] ToVector() => new[]
    {
        brow_tilt, brow_raise, brow_arch, eye_top, eye_bottom, mouth_width, mouth_curve, mouth_open, mouth_slant, mouth_round
    };

    public static FaceParams FromVector(float[] p) => new FaceParams
    {
        brow_tilt = p[0], brow_raise = p[1], brow_arch = p[2], eye_top = p[3], eye_bottom = p[4],
        mouth_width = p[5], mouth_curve = p[6], mouth_open = p[7], mouth_slant = p[8], mouth_round = p[9]
    };
}

/// <summary>
/// A posture of the smiley: each value is a fraction of a maximum set in <see cref="EmotionPosture"/>. Field names
/// match the <c>posture</c> object of a face in Assets/Smiley/emotion_faces.json; all 0 is rest.
/// </summary>
[Serializable]
public class PostureParams
{
    public float rise;            // up (+) or down (-)
    public float pitch;           // face up (+) or down (-)
    public float roll;            // head tilted sideways
    public float yaw;             // head turned away
    public float scale;           // larger (+) or smaller (-)
    public float approach;        // towards (+) or away from (-) the one the face looks at
    public float bob_amplitude;   // 0..1
    public float bob_frequency;   // -1 slowest .. 1 fastest
    public float bob_bounce;      // 0 smooth sine .. 1 bouncing like a ball
    public float tremble;         // 0..1

    public const int Count = 10;

    public float[] ToVector() => new[] { rise, pitch, roll, yaw, scale, approach, bob_amplitude, bob_frequency, bob_bounce, tremble };

    public static PostureParams FromVector(float[] p) => new PostureParams
    {
        rise = p[0], pitch = p[1], roll = p[2], yaw = p[3], scale = p[4], approach = p[5],
        bob_amplitude = p[6], bob_frequency = p[7], bob_bounce = p[8], tremble = p[9]
    };

    /// <summary>Limits the values to their ranges: a blend may exaggerate a reference posture beyond them.</summary>
    public void Bound()
    {
        rise = Mathf.Clamp(rise, -1, 1);
        pitch = Mathf.Clamp(pitch, -1, 1);
        roll = Mathf.Clamp(roll, -1, 1);
        yaw = Mathf.Clamp(yaw, -1, 1);
        scale = Mathf.Clamp(scale, -1, 1);
        approach = Mathf.Clamp(approach, -1, 1);
        bob_amplitude = Mathf.Clamp01(bob_amplitude);
        bob_frequency = Mathf.Clamp(bob_frequency, -1, 1);
        bob_bounce = Mathf.Clamp01(bob_bounce);
        tremble = Mathf.Clamp01(tremble);
    }
}

/// <summary>
/// The reference faces of one emotion model in the PAD (pleasure, arousal, dominance) cube and interpolation
/// between them. Same algorithm as tools/smiley/smiley.py: the neutral face is at (0, 0, 0); every other reference face stands
/// for a direction from neutral and looks as designed at its own point. The face of a PAD point is a blend of all
/// reference faces, weighted by 1 / angle² between the direction of the point and that of the face. Its
/// expression, the difference from the neutral face, is scaled by the distance of the point from neutral
/// relative to the distance of the reference face, up to <see cref="MaxStrength"/>. See docs/adr/0007 and 0008.
/// The posture of a point is blended from the reference postures in the same way (docs/adr/0013).
/// </summary>
public class SmileyFaces
{
    /// <summary>How far an expression is exaggerated beyond the reference face.</summary>
    public const float MaxStrength = 1.5f;

    // Limits of what can be drawn, whatever the face: features stay on the face.
    const float MinBrowRaise = -30, MaxBrowRaise = 34, MinMouthWidth = 50;

    // One set of reference faces per emotion model.
    [Serializable]
    class FaceSets { public FaceParams[] plutchik, russell; }

    // A reference face other than neutral: its point, and its expression as the difference from the neutral face.
    readonly struct Direction
    {
        public readonly Vector3 Point;
        public readonly float[] Expression;
        public readonly float[] Posture;   // the reference posture as the difference from the neutral one

        public Direction(FaceParams face, float[] neutral, float[] neutralPosture)
        {
            Point = new Vector3(face.pad[0], face.pad[1], face.pad[2]);
            Expression = Difference(face.ToVector(), neutral);
            Posture = Difference(PostureOf(face).ToVector(), neutralPosture);
        }

        static float[] Difference(float[] values, float[] neutral)
        {
            for (var i = 0; i < values.Length; i++)
                values[i] -= neutral[i];
            return values;
        }
    }

    readonly float[] neutral, neutralPosture;
    readonly Direction[] directions;

    public FaceParams[] All { get; }

    public SmileyFaces(string json, EmotionModel model)
    {
        var sets = JsonUtility.FromJson<FaceSets>(json);
        All = model switch
        {
            EmotionModel.Plutchik => sets.plutchik,
            EmotionModel.Russell => sets.russell,
            _ => throw new ArgumentOutOfRangeException(nameof(model)),
        };
        var neutralFaces = All.Where(IsNeutral).ToArray();
        if (neutralFaces.Length != 1)
            throw new ArgumentException($"Expected 1 neutral face at (0, 0, 0), found {neutralFaces.Length}.");
        neutral = neutralFaces[0].ToVector();
        neutralPosture = PostureOf(neutralFaces[0]).ToVector();
        directions = All.Where(f => !IsNeutral(f)).Select(f => new Direction(f, neutral, neutralPosture)).ToArray();
    }

    public FaceParams Interpolate(float v, float a, float d)
    {
        var face = FaceParams.FromVector(Blend(new Vector3(v, a, d), neutral, dir => dir.Expression));
        Bound(face);
        face.pad = new[] { v, a, d };
        return face;
    }

    /// <summary>The posture of the PAD point (v, a, d), blended from the reference postures like the face.</summary>
    public PostureParams InterpolatePosture(float v, float a, float d)
    {
        var posture = PostureParams.FromVector(Blend(new Vector3(v, a, d), neutralPosture, dir => dir.Posture));
        posture.Bound();
        return posture;
    }

    // The neutral values plus the blend of the differences that expression picks from each direction.
    float[] Blend(Vector3 point, float[] neutralValues, Func<Direction, float[]> expression)
    {
        var distance = point.magnitude;
        var p = (float[])neutralValues.Clone();
        if (distance >= 1e-6f)
        {
            var weights = new float[directions.Length];
            var total = 0f;
            for (var i = 0; i < directions.Length; i++)
            {
                // angle between the directions, exact also for small angles
                var angle = Mathf.Atan2(Vector3.Cross(point, directions[i].Point).magnitude, Vector3.Dot(point, directions[i].Point));
                if (angle < 1e-6f)
                {
                    // in the direction of a reference face: that face alone
                    Array.Clear(weights, 0, weights.Length);
                    weights[i] = total = 1;
                    break;
                }
                weights[i] = 1 / (angle * angle);
                total += weights[i];
            }
            for (var i = 0; i < directions.Length; i++)
            {
                var strength = Mathf.Min(MaxStrength, distance / directions[i].Point.magnitude);
                var values = expression(directions[i]);
                for (var k = 0; k < p.Length; k++)
                    p[k] += weights[i] / total * strength * values[k];
            }
        }
        return p;
    }

    static void Bound(FaceParams face)
    {
        face.brow_raise = Mathf.Clamp(face.brow_raise, MinBrowRaise, MaxBrowRaise);
        face.mouth_width = Mathf.Max(MinMouthWidth, face.mouth_width);
        face.mouth_round = Mathf.Clamp01(face.mouth_round);
        // the lids never cross: a closed eye at most
        if (face.eye_top < face.eye_bottom)
            face.eye_top = face.eye_bottom = (face.eye_top + face.eye_bottom) / 2;
    }

    static bool IsNeutral(FaceParams f) => f.pad.All(c => c == 0);

    // A face without a posture in the JSON stands still.
    static PostureParams PostureOf(FaceParams f) => f.posture ?? new PostureParams();
}
