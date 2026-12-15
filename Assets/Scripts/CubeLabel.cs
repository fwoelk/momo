using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A label of the <see cref="PadCube"/> (#281): a small world-space <see cref="UIDocument"/> of its own, so that it stands at the depth
/// of its PAD point, facing the window, in Inter like the window (<see cref="PanelFont"/>). It may hold a round dot at its point; its
/// text stands centred on the point, right of it, or above and right of it. The document builds a new tree each time it is enabled
/// (the cube shown again), and the label builds its content into it again. It takes no pointer: the drag goes to the window behind it.
/// </summary>
public class CubeLabel : MonoBehaviour
{
    /// <summary>Where the text stands: centred on the point, starting 5 right of it, or its lower left corner 8 right of and 4 above it.</summary>
    public enum Place { Centre, Right, AboveRight }

    // The panel: as large as any label needs, its middle at the point.
    static readonly Vector2 Size = new Vector2(200, 40);

    string text;
    Color color;
    float fontSize;
    bool bold;
    Place place;
    (float size, Color color)[] dots = new (float, Color)[0];
    int sortingOrder;
    bool shown = true, textShown = true;
    VisualElement builtFor;   // the tree the content is in
    Label label;
    VisualElement content;

    /// <summary>Makes a label named <paramref name="name"/> in <paramref name="parent"/>, on the window's <paramref name="panelSettings"/>; it is drawn after <paramref name="sortingOrder"/> panels.</summary>
    public static CubeLabel Create(Transform parent, string name, PanelSettings panelSettings, int sortingOrder, string text, Color color,
        float fontSize, bool bold, Place place, params (float size, Color color)[] dots)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.layer = 2;   // Ignore Raycast: the ray goes on to the window
        go.transform.SetParent(parent, false);
        var document = go.AddComponent<UIDocument>();
        document.panelSettings = panelSettings;
        document.worldSpaceSizeMode = WorldSpaceSizeMode.Fixed;
        document.worldSpaceSize = Size;
        document.sortingOrder = sortingOrder;
        var cubeLabel = go.AddComponent<CubeLabel>();
        cubeLabel.text = text;
        cubeLabel.color = color;
        cubeLabel.fontSize = fontSize;
        cubeLabel.bold = bold;
        cubeLabel.place = place;
        cubeLabel.dots = dots;
        cubeLabel.sortingOrder = sortingOrder;
        go.SetActive(true);
        cubeLabel.Build();
        return cubeLabel;
    }

    /// <summary>The text.</summary>
    public string Text => text;

    /// <summary>Whether the label is drawn, its dot included.</summary>
    public bool Shown
    {
        get => shown;
        set
        {
            shown = value;
            Show();
        }
    }

    /// <summary>Whether the text is drawn; the dot is while the label is.</summary>
    public bool TextShown
    {
        get => textShown;
        set
        {
            textShown = value;
            Show();
        }
    }

    void LateUpdate() => Build();

    // Builds the content into the document's tree, if it is new.
    void Build()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        if (root == null || root == builtFor)
            return;
        builtFor = root;
        // The document's own order does not reach its renderer, which would sort by distance: behind the window for the far half.
        if (TryGetComponent<UIRenderer>(out var renderer))
            renderer.sortingOrder = sortingOrder;
        root.pickingMode = PickingMode.Ignore;
        root.style.unityFontDefinition = PanelFont.Regular;
        content = new VisualElement { pickingMode = PickingMode.Ignore };
        content.style.position = Position.Absolute;
        content.style.left = content.style.top = content.style.right = content.style.bottom = 0;
        root.Add(content);
        float middleX = Size.x / 2, middleY = Size.y / 2;
        foreach (var (size, dotColor) in dots)
        {
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.position = Position.Absolute;
            dot.style.left = middleX - size / 2;
            dot.style.top = middleY - size / 2;
            dot.style.width = dot.style.height = size;
            dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = size / 2;
            dot.style.backgroundColor = dotColor;
            content.Add(dot);
        }
        label = new Label(text) { name = "Label", pickingMode = PickingMode.Ignore };
        label.style.position = Position.Absolute;
        label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
        label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
        label.style.fontSize = fontSize;
        label.style.color = color;
        label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
        label.style.whiteSpace = WhiteSpace.NoWrap;
        switch (place)
        {
            case Place.Centre:
                label.style.left = label.style.right = label.style.top = label.style.bottom = 0;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                break;
            case Place.Right:
                label.style.left = middleX + 5;
                label.style.top = middleY - 8;
                label.style.height = 16;
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                break;
            default:
                label.style.left = middleX + 8;
                label.style.bottom = middleY + 4;
                label.style.height = 16;
                label.style.unityTextAlign = TextAnchor.LowerLeft;
                break;
        }
        content.Add(label);
        Show();
    }

    void Show()
    {
        if (content == null)
            return;
        content.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        label.style.display = textShown ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
