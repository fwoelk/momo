using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.UIElements;

/// <summary>
/// The title bar of the <see cref="StatusWindow"/> in UI Toolkit (#125, #276), a panel of its own below
/// the window's lower edge (<c>Assets/UI/StatusTitleBar.uxml</c>, prefab <c>StatusTitleBar</c>): at rest only a short dim white
/// line; while the pointer is over its zone a pill with the app's name and version and a close button, which widens from the line and
/// collapses <see cref="HoverProgress.Linger"/> seconds after the pointer left. Its zone is a fixed slot (<see cref="Slot"/>), the same
/// with the pill shown or not, so the handle below it does not jump. The close button works only while the pill is fully shown.
/// The title bar of a workspace item (#283, prefab <c>ItemTitleBar</c>, <c>Assets/UI/ItemTitleBar.uxml</c>) is the same bar with the
/// item's title and two more buttons, Resize and Pin, which a status window's UXML does not have.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class TitleBarView : MonoBehaviour
{
    // In panel pixels. The zone has the size of the pill and is centered on the line, a gap below the window's lower edge.
    public const float Slot = 44, Gap = 16;
    public const float PillWidth = 260, PillHeight = 26;   // wide enough for a development version such as "v0.1.0-31-g6878f7e-dirty"
    public const float LineWidth = 40, LineHeight = 3;
    public const float RestAlpha = 0.55f;   // the line is dimmed while the pointer is not over the bar
    /// <summary>The width of the panel: wider than the pill, so that the hint of the close button (300 wide) fits.</summary>
    public const float PanelWidth = 320;
    /// <summary>The room below the zone in the panel for the hint of the close button, while the hint shows; at rest it is <see cref="Above"/>, so the collider does not reach over the handle.</summary>
    public const float HintRoom = 30;
    /// <summary>The room above and below the zone in the panel at rest: the collider's edge is not where the pointer arrives (the zone's top edge flickered on the headset), and it is the same on both sides, so the collider is centered on the line.</summary>
    public const float Above = 12;
    /// <summary>Distance in meters from a window's lower edge to the top of the title bar's panel: the zone sits <see cref="Gap"/> below the edge, with <see cref="Above"/> of panel room above it.</summary>
    public const float PanelOffset = (Gap - Above) * UiKit.MetersPerPixel;

    public const string ZoneClass = "zone";
    public const string LineName = "Line", PillName = "Pill", PillContentName = "PillContent", VersionName = "Version", CloseName = "Close";
    public const string ResizeName = "Resize", PinName = "Pin", UnpinnedState = "unpinned", UnpinnedClass = "pin--unpinned";

    /// <summary>Every element name the code looks up; each must exist in the UXML (checked by a test).</summary>
    public static readonly string[] ElementNames = { LineName, PillName, PillContentName, VersionName, CloseName, PanelHint.HintName };
    /// <summary>Every element name the code looks up in a workspace item's bar; each must exist in its UXML (checked by a test).</summary>
    public static readonly string[] ItemElementNames = { LineName, PillName, PillContentName, VersionName, CloseName, ResizeName, PinName,
        PinName + "." + UnpinnedState, PanelHint.HintName };

    VisualElement root;
    VisualElement pill, pillContent;
    Label version;
    PanelHint hints;
    string title;   // null until set: the app's name and version (AppVersion loads a resource, which a field initializer must not)
    bool expanded;
    bool pinned = true;

    /// <summary>The close button was clicked while the pill was fully shown.</summary>
    public event Action CloseClicked;

    /// <summary>The resize or the pin button (a workspace item's bar) was clicked while the pill was fully shown.</summary>
    public event Action ResizeClicked, PinClicked;

    /// <summary>A pointer entered or left the bar's zone, by its id (a workspace item counts as pointed at meanwhile).</summary>
    public event Action<int> PointerEntered, PointerLeft;

    /// <summary>Whether the pin button shows the item pinned (a filled pin) or following the status window (an outlined one, with its own hint).</summary>
    public bool Pinned
    {
        get => pinned;
        set
        {
            pinned = value;
            root?.Q(PinName)?.EnableInClassList(UnpinnedClass, !pinned);
        }
    }

    /// <summary>Whether the pointer is over the bar; the pointer's enter and exit events drive it, and so can a test.</summary>
    public HoverProgress Hover { get; } = new HoverProgress();

    /// <summary>The rectangle of the element named <paramref name="name"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect Bounds(string name) => PanelHint.BoundsIn(root, root.Q(name));

    /// <summary>The rectangle of the <see cref="Zone"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect ZoneBounds => PanelHint.BoundsIn(root, Zone);

    /// <summary>True once the UXML is loaded and the elements are found.</summary>
    public bool Ready => root != null;

    /// <summary>The element named <paramref name="name"/>, or null.</summary>
    public VisualElement Find(string name) => root?.Q(name);

    /// <summary>The zone that follows the pointer: unnamed, as it takes the pointer without a hint of its own.</summary>
    public VisualElement Zone => root?.Q(className: ZoneClass);

    /// <summary>Whether the pill, with the close button, is shown.</summary>
    public bool Expanded => expanded;

    /// <summary>The height of the slot in meters; it is the same with the pill shown or not, so the handle below it does not jump.</summary>
    public float Height => Slot * UiKit.MetersPerPixel;

    /// <summary>The title in the pill: the app's name and version, or a workspace item's title.</summary>
    public string Title
    {
        get => title ?? AppVersion.Title;
        set
        {
            title = value;
            if (version != null)
                version.text = value;
        }
    }

    /// <summary>The hint shown now; null while none is.</summary>
    public string Hint => hints?.Text;

    /// <summary>The world position of a point of the panel, in panel pixels from its upper left corner; the panel hangs from the middle of its top edge.</summary>
    public Vector3 WorldPoint(Vector2 pixel) => PanelPixels.WorldPoint(GetComponent<UIDocument>(), pixel);

    // The pointer is over the zone as UI Toolkit tells (the mouse, and the rays when it does), or a ray points at the zone as drawn: on the
    // headset UI Toolkit sent no pointer events for slow approaches from below at the zone's middle, over its lower half (#276).
    bool pointerInside, rayInside;
    NearFarInteractor[] rays = new NearFarInteractor[0];
    float raysAt = -10;

    /// <summary>Whether <paramref name="ray"/> points at the zone: where it meets the panel's plane is inside the zone's rectangle.</summary>
    public bool PointsAtZone(Ray ray)
    {
        if (root == null || !new Plane(-transform.forward, transform.position).Raycast(ray, out var distance))
            return false;
        var size = GetComponent<UIDocument>().worldSpaceSize;
        var p = ray.GetPoint(distance) - transform.position;
        var pixel = new Vector2(Vector3.Dot(p, transform.right) / UiKit.MetersPerPixel + size.x / 2, -Vector3.Dot(p, transform.up) / UiKit.MetersPerPixel);
        return ZoneBounds.Contains(pixel);
    }

    void UpdateRays()
    {
        if (Time.unscaledTime - raysAt > 1)
        {
            raysAt = Time.unscaledTime;
            rays = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }
        var inside = false;
        foreach (var ray in rays)
        {
            var origin = ray.curveOrigin != null ? ray.curveOrigin : ray.transform;
            inside |= PointsAtZone(new Ray(origin.position, origin.forward));
        }
        if (inside == rayInside)
            return;
        rayInside = inside;
        FollowPointer();
    }

    // The panel is as high as the zone and the room around it need, so at rest its collider is centered on the line; the hint of the close
    // button gets its room below only while it shows.
    void Resize()
    {
        var document = GetComponent<UIDocument>();
        var height = Above + PillHeight + (Hint != null ? HintRoom : Above);
        if (document.worldSpaceSize.y != height)
            document.worldSpaceSize = new Vector2(PanelWidth, height);
    }

    void FollowPointer()
    {
        if (pointerInside || rayInside)
            Hover.Enter();
        else
            Hover.Exit();
    }

    void Update()
    {
        if (root == null)
            Bind(GetComponent<UIDocument>().rootVisualElement);
        Hover.Advance(Time.unscaledDeltaTime);
        UpdateRays();
        Resize();
    }

    // A deactivated bar gets no exit event.
    void OnDisable()
    {
        pointerInside = rayInside = false;
        Hover.Reset();
    }

    void Bind(VisualElement rootElement)
    {
        if (rootElement?.Q(className: ZoneClass) == null)
            return;
        root = rootElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        pill = root.Q(PillName);
        pillContent = root.Q(PillContentName);
        version = root.Q<Label>(VersionName);
        version.text = Title;
        var zone = Zone;
        PanelWiring.TrackPointer(zone,
            id => { pointerInside = true; FollowPointer(); PointerEntered?.Invoke(id); },
            id => { pointerInside = false; FollowPointer(); PointerLeft?.Invoke(id); });
        // A button of the pill works only while the pill is fully shown; a status window's bar has no Resize and Pin.
        PanelWiring.OnClick(root, CloseName, () => Hover.Progress >= 1, () => CloseClicked?.Invoke());
        PanelWiring.OnClick(root, ResizeName, () => Hover.Progress >= 1, () => ResizeClicked?.Invoke());
        PanelWiring.OnClick(root, PinName, () => Hover.Progress >= 1, () => PinClicked?.Invoke());
        Pinned = pinned;
        hints = new PanelHint(root, zone) { StateOf = element => element.name == PinName && !pinned ? UnpinnedState : null };
        Hover.ProgressChanged = Widen;
        Widen(Hover.Progress);
    }

    // Widens the pill from the line's size to its full size, and hides it at rest. Its contents keep their full width behind the
    // pill's edge, so they are uncovered, not squeezed.
    void Widen(float progress)
    {
        expanded = progress > 0;
        if (!expanded)
            hints.Hide();   // the close button is hidden with the pill: it gets no pointer leave event
        pill.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
        var width = Mathf.Lerp(LineWidth, PillWidth, progress);
        var height = Mathf.Lerp(LineHeight, PillHeight, progress);
        pill.style.width = width;
        pill.style.height = height;
        pill.style.left = (PillWidth - width) / 2;
        pill.style.top = (PillHeight - height) / 2;
        pillContent.style.left = -(PillWidth - width) / 2;
        pillContent.style.top = -(PillHeight - height) / 2;
    }
}
