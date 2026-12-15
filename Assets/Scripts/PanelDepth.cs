using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The depth of a world-space panel (#283): UI Toolkit panels write no depth, so where two windows cross in space, the one drawn last
/// would cover the other whole. Each opaque card of the panel gets a quad that writes only depth (shader
/// <c>Assets/Resources/Shaders/PanelDepth.shader</c>, drawn before the panels): it has the card's outline and round corners, follows its
/// size, and is hidden while the card is. On the GameObject of the panel's <see cref="UIDocument"/>, which has the fixed size mode.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class PanelDepth : MonoBehaviour
{
    /// <summary>How far behind the panel the depth lies, in meters: behind the page of a website item too, which lies 3 mm behind the window while a hint covers it.</summary>
    public const float DefaultBehind = 0.004f;

    /// <summary>The cards: for each, the name of its element, or its class (a workspace item's frame).</summary>
    [SerializeField] string[] cards = { "Surface" };

    static Mesh quadMesh;
    static Material material;
    static readonly int SizeId = Shader.PropertyToID("_Size"), RadiusId = Shader.PropertyToID("_Radius"), BehindId = Shader.PropertyToID("_Behind");

    MeshRenderer[] quads;
    MaterialPropertyBlock properties;

    /// <summary>The names or classes of the cards.</summary>
    public string[] Cards => cards;

    /// <summary>How far behind the panel the depth lies, in meters; more while 3D geometry of the window reaches behind its panel (the PAD cube).</summary>
    public float Behind { get; set; } = DefaultBehind;

    /// <summary>The quad of the card at <paramref name="index"/> of <see cref="Cards"/>; null until the first frame.</summary>
    public Transform Quad(int index) => quads?[index].transform;

    /// <summary>The element of <paramref name="card"/>, a name or a class, below <paramref name="root"/>, or null.</summary>
    public static VisualElement Find(VisualElement root, string card) => root?.Q(card) ?? root?.Q(className: card);

    void LateUpdate()
    {
        if (quads == null)
            CreateQuads();
        var document = GetComponent<UIDocument>();
        for (var i = 0; i < cards.Length; i++)
            Follow(quads[i], document, Find(document.rootVisualElement, cards[i]));
    }

    void Follow(MeshRenderer quad, UIDocument document, VisualElement card)
    {
        var shown = card != null && IsShown(card) && card.layout.width > 0 && card.layout.height > 0;
        if (quad.gameObject.activeSelf != shown)
            quad.gameObject.SetActive(shown);
        if (!shown)
            return;

        var rect = PanelHint.BoundsIn(document.rootVisualElement, card);
        quad.transform.localPosition = PanelPixels.LocalPoint(document, rect.center);
        quad.transform.localScale = new Vector3(rect.width * UiKit.MetersPerPixel, rect.height * UiKit.MetersPerPixel, 1);
        properties.SetVector(SizeId, rect.size);
        properties.SetFloat(RadiusId, Mathf.Min(card.resolvedStyle.borderTopLeftRadius, rect.width / 2, rect.height / 2));
        properties.SetFloat(BehindId, Behind);
        quad.SetPropertyBlock(properties);
    }

    void CreateQuads()
    {
        if (quadMesh == null)
            quadMesh = CreateQuadMesh();
        if (material == null)
            material = new Material(Resources.Load<Shader>("Shaders/PanelDepth")) { name = "PanelDepth" };
        properties = new MaterialPropertyBlock();
        quads = new MeshRenderer[cards.Length];
        for (var i = 0; i < cards.Length; i++)
        {
            var quad = new GameObject("Depth." + cards[i]) { layer = gameObject.layer };
            quad.transform.SetParent(transform, false);
            quad.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            quads[i] = quad.AddComponent<MeshRenderer>();
            quads[i].sharedMaterial = material;
            quads[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quads[i].receiveShadows = false;
        }
    }

    // Whether the element and every element above it are displayed and visible.
    static bool IsShown(VisualElement element)
    {
        for (var e = element; e != null; e = e.parent)
            if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden)
                return false;
        return true;
    }

    // A 1 x 1 quad around its middle, in the panel's plane.
    static Mesh CreateQuadMesh()
    {
        var mesh = new Mesh { name = "PanelDepthQuad" };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateBounds();
        return mesh;
    }
}
