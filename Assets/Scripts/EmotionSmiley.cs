using UnityEngine;

/// <summary>
/// Shows a smiley for a point in the PAD emotion space (pleasure, arousal, dominance, each -1..1)
/// as the texture of this object's material. The face is interpolated from the reference faces that
/// <see cref="facesJson"/> has for the <see cref="EmotionModel"/> and redrawn whenever one of the values or
/// the emotion model changes. See docs/adr/0008; the posture that goes with the face, docs/adr/0013.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class EmotionSmiley : MonoBehaviour
{
    [Tooltip("Reference faces, usually Assets/Smiley/emotion_faces.json.")]
    [SerializeField] TextAsset facesJson;
    [Tooltip("Texture width in pixels; the height is half of it.")]
    [SerializeField] int textureWidth = 2048;
    // Set in the inspector of EmotionInput, which also gives the emotion category.
    [SerializeField, HideInInspector] float pleasure;
    [SerializeField, HideInInspector] float arousal;
    [SerializeField, HideInInspector] float dominance;
    [SerializeField, HideInInspector] EmotionModel emotionModel = EmotionModel.Plutchik;
    [Tooltip("Approximate time in seconds TransitionTo takes to reach its target.")]
    [SerializeField] float transitionTime = 0.5f;

    SmileyFaces[] faces;   // by EmotionModel
    Texture2D texture;
    Color32[] pixels;
    Vector3 drawn = new Vector3(-2, -2, -2);
    EmotionModel drawnModel;
    Vector3? target;
    Vector3 velocity;

    // Setting a value directly cancels a running transition.
    public float Pleasure { get => pleasure; set { target = null; pleasure = Mathf.Clamp(value, -1, 1); } }
    public float Arousal { get => arousal; set { target = null; arousal = Mathf.Clamp(value, -1, 1); } }
    public float Dominance { get => dominance; set { target = null; dominance = Dominant(value); } }

    /// <summary>
    /// The emotion model: it names the emotion and decides which reference faces show it. Russell's model has no
    /// dominance: while it is selected, the dominance is 0. Pleasure and arousal stay when the model changes.
    /// </summary>
    public EmotionModel EmotionModel
    {
        get => emotionModel;
        set
        {
            emotionModel = value;
            dominance = Dominant(dominance);
            if (target.HasValue)
                target = new Vector3(target.Value.x, target.Value.y, Dominant(target.Value.z));
        }
    }

    /// <summary>The point the smiley is at, or is moving to during a transition.</summary>
    public Vector3 Destination => target ?? new Vector3(pleasure, arousal, dominance);

    public Texture2D Texture => texture;

    /// <summary>Approximate time in seconds <see cref="TransitionTo"/> takes to reach its target.</summary>
    public float TransitionTime => transitionTime;

    /// <summary>
    /// The posture of the current point, blended from the reference postures of the emotion model like the face
    /// (docs/adr/0013); <see cref="EmotionPosture"/> shows it.
    /// </summary>
    public PostureParams Posture => faces[(int)emotionModel].InterpolatePosture(pleasure, arousal, dominance);

    public void SetEmotion(float v, float a, float d)
    {
        Pleasure = v;
        Arousal = a;
        Dominance = d;
    }

    /// <summary>Move smoothly from the current values to the given ones.</summary>
    public void TransitionTo(float v, float a, float d)
    {
        target = new Vector3(Mathf.Clamp(v, -1, 1), Mathf.Clamp(a, -1, 1), Dominant(d));
    }

    // The dominance the smiley takes for a requested one.
    float Dominant(float d) => emotionModel == EmotionModel.Russell ? 0 : Mathf.Clamp(d, -1, 1);

    void Awake()
    {
        faces = new[] { new SmileyFaces(facesJson.text, EmotionModel.Plutchik), new SmileyFaces(facesJson.text, EmotionModel.Russell) };
        dominance = Dominant(dominance);
        texture = new Texture2D(textureWidth, textureWidth / 2, TextureFormat.RGBA32, true)
        {
            name = "EmotionSmiley",
            wrapModeV = TextureWrapMode.Clamp
        };
        pixels = new Color32[texture.width * texture.height];
        GetComponent<Renderer>().material.mainTexture = texture;
        Redraw();
    }

    void Update()
    {
        if (target.HasValue)
        {
            var current = Vector3.SmoothDamp(new Vector3(pleasure, arousal, dominance), target.Value, ref velocity, transitionTime);
            if ((current - target.Value).sqrMagnitude < 1e-6f)
            {
                current = target.Value;
                target = null;
                velocity = Vector3.zero;
            }
            (pleasure, arousal, dominance) = (current.x, current.y, current.z);
        }
        if (drawn != new Vector3(pleasure, arousal, dominance) || drawnModel != emotionModel)
            Redraw();
    }

    void OnDestroy()
    {
        Destroy(texture);
    }

    void Redraw()
    {
        drawn = new Vector3(pleasure, arousal, dominance);
        drawnModel = emotionModel;
        SmileyRasterizer.Draw(faces[(int)emotionModel].Interpolate(pleasure, arousal, dominance), pixels, texture.width, texture.height);
        texture.SetPixels32(pixels);
        texture.Apply(true);
    }
}
