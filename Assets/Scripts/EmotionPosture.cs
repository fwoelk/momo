using UnityEngine;

/// <summary>
/// Shows the emotion of the <see cref="EmotionSmiley"/> on this object as posture, by moving the object itself
/// around the pose it has at start. The posture is blended from the reference postures of the smiley's emotion model
/// like its face (<see cref="EmotionSmiley.Posture"/>, docs/adr/0013): it raises or lowers the face, tilts it up or
/// down, sideways and away, makes it larger or smaller, moves it towards or away from the one it looks at, and makes
/// it bob, smoothly or bouncing, and tremble. Each value of a posture is a fraction of a maximum set here; together
/// they are a subtle undertone to the face. A neutral smiley stays still.
/// A head gesture (<see cref="Gestures"/>) is added to the rotation of the posture, while it plays.
/// When the emotion model changes, the posture glides to that of the new model over the smiley's transition time,
/// while the face changes at once.
/// Put the object under a parent that stays in place if something else follows its position.
/// </summary>
[RequireComponent(typeof(EmotionSmiley))]
public class EmotionPosture : MonoBehaviour
{
    [Tooltip("Rise in meters at rise 1; -1 sinks as far.")]
    [SerializeField] float maxRise = 0.06f;
    [Tooltip("Pitch in degrees at pitch 1 (face up); -1 gives the opposite.")]
    [SerializeField] float maxPitch = 12;
    [Tooltip("Sideways tilt in degrees at roll 1.")]
    [SerializeField] float maxRoll = 12;
    [Tooltip("Turn in degrees at yaw 1.")]
    [SerializeField] float maxYaw = 12;
    [Tooltip("Relative change of size at scale 1; -1 gives the opposite.")]
    [SerializeField] float maxScale = 0.12f;
    [Tooltip("Movement in meters towards the one the face looks at, at approach 1; -1 withdraws as far.")]
    [SerializeField] float maxApproach = 0.06f;
    [Tooltip("Amplitude of the bobbing in meters at bob_amplitude 1.")]
    [SerializeField] float maxBobAmplitude = 0.009f;
    [Tooltip("Frequency of the bobbing in Hz, at bob_frequency -1 (x) and 1 (y).")]
    [SerializeField] Vector2 bobFrequency = new Vector2(0.2f, 1.5f);
    [Tooltip("Amplitude of the tremble in meters at tremble 1.")]
    [SerializeField] float maxTremble = 0.003f;
    [Tooltip("How fast the tremble jitters, in Hz.")]
    [SerializeField] float trembleFrequency = 9;

    EmotionSmiley smiley;
    GesturePlayer gestures;
    Vector3 restPosition, restScale;
    Quaternion restRotation;
    float bobPhase, trembleTime;
    EmotionModel model;
    float[] glideFrom;   // the posture when the emotion model changed; null when no glide is running
    float glideTime;
    float[] shown;       // the posture shown last

    /// <summary>The head gestures this sphere makes on top of its posture (#7): the one that plays is added to the posture's rotation.</summary>
    public GesturePlayer Gestures => gestures;

    void Awake()
    {
        smiley = GetComponent<EmotionSmiley>();
        gestures = new GesturePlayer(Resources.Load<TextAsset>("Gestures").text);
        restPosition = transform.localPosition;
        restRotation = transform.localRotation;
        restScale = transform.localScale;
        model = smiley.EmotionModel;
    }

    void Update()
    {
        var p = PostureParams.FromVector(shown = Glide(smiley.Posture.ToVector()));

        // The phases are accumulated, so a changing frequency does not make the motion jump.
        bobPhase += 2 * Mathf.PI * Mathf.Lerp(bobFrequency.x, bobFrequency.y, Mathf.InverseLerp(-1, 1, p.bob_frequency)) * Time.deltaTime;
        trembleTime += trembleFrequency * Time.deltaTime;
        // Bouncing: like a ball, sharp at the bottom and round at the top, with the same period as the sine.
        var wave = Mathf.Lerp(Mathf.Sin(bobPhase), 2 * Mathf.Abs(Mathf.Sin(bobPhase / 2)) - 1, p.bob_bounce);
        var bob = wave * p.bob_amplitude * maxBobAmplitude;
        var tremble = p.tremble * maxTremble * new Vector2(
            2 * Mathf.PerlinNoise(trembleTime, 0) - 1, 2 * Mathf.PerlinNoise(0, trembleTime + 100) - 1);

        // The face is on the -z side of the object.
        var facing = restRotation * Vector3.back;
        var side = restRotation * Vector3.right;
        transform.localPosition = restPosition + Vector3.up * (maxRise * p.rise + bob + tremble.y)
            + facing * (maxApproach * p.approach) + side * tremble.x;
        transform.localRotation = restRotation * Quaternion.Euler(maxPitch * p.pitch, maxYaw * p.yaw, maxRoll * p.roll) * gestures.Step(Time.deltaTime);
        transform.localScale = restScale * (1 + maxScale * p.scale);
    }

    // The posture to show for target: target itself, or on the way to it after the emotion model changed.
    float[] Glide(float[] target)
    {
        if (smiley.EmotionModel != model)
        {
            model = smiley.EmotionModel;
            glideFrom = shown;
            glideTime = 0;
        }
        if (glideFrom == null)
            return target;
        glideTime += Time.deltaTime;
        var t = smiley.TransitionTime > 0 ? Mathf.Clamp01(glideTime / smiley.TransitionTime) : 1;
        if (t >= 1)
        {
            glideFrom = null;
            return target;
        }
        var result = new float[target.Length];
        for (var i = 0; i < target.Length; i++)
            result[i] = Mathf.Lerp(glideFrom[i], target[i], Mathf.SmoothStep(0, 1, t));
        return result;
    }
}
