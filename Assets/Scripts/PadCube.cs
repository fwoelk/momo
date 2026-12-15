using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The PAD cube of the <see cref="AffectTab"/> (#268): Momo's temperament (T), mood (M) and current emotion (C) as dots in PAD
/// space, as real 3D geometry in front of the settings window. It holds the edges of the cube, its three axes dashed with
/// "P+"/"P−" etc., Plutchik's categories as labelled points, the dots of T, M and C, and the trails of T, M and C over the last
/// 60 s × the engine's speed, solid and fading with age, and the prediction of M and C over the next 30 s × speed, dashed (#269).
/// <see cref="Values"/> is the text of the P/A/D values of T, M and C. With Emotional reaction Off it shows neither M nor the
/// prediction, and of the labels only C's.
/// <para>It is a plain 3D object (#281), with no element of the window's panel: the tab places it in front of the plot of its card
/// (<see cref="Place"/>), passes on the pointer (<see cref="Drag"/>, <see cref="Scroll"/>) and the header's buttons
/// (<see cref="ResetView"/>, <see cref="Farther"/>, <see cref="Closer"/>, <see cref="View"/>), and shows <see cref="Values"/>. Its lines are
/// a mesh (<see cref="PadLines"/>), its labels and dots small panels of their own (<see cref="CubeLabel"/>), drawn over the window.
/// "Plot" is the plot's space, in panel pixels from its middle, y up and z away from the viewer; "Space" is the cube's: a PAD point
/// there is where the plot shows it.</para>
/// <para>The view: drag to rotate around the centre (yaw and pitch); the header's P, A and D turn it to look along that axis;
/// the distance from the cube (1.9 to 20 PAD units, 6 at first) changes with the mouse wheel or the thumbstick, and the header's −
/// and +; ↺ resets distance and angle. The perspective comes from the 3D geometry itself, half as deep as wide ("Depth").</para>
/// </summary>
public class PadCube : MonoBehaviour
{
    public const float DefaultDistance = 6, MinDistance = 1.9f, MaxDistance = 20;
    const float StartYaw = -0.6f, StartPitch = 0.45f;
    const float RadiansPerPixel = 0.01f;
    const float ButtonStep = 1.25f;   // − and + change the distance by this factor
    const float WheelPerScroll = 0.025f;   // a wheel notch (6 here) changes the distance by e^0.15
    const float TrackedScrollAtFullStick = 5;   // XRUIInputModule's tracked scroll delta multiplier in XRScene
    const float ThumbstickPerSecond = 1.5f;   // at full stick the distance changes by e^1.5 a second
    const float Scale = 0.36f;   // the cube's half edge at the default distance, of the plot's smaller side
    // How deep the cube is, of its width: flatter than a cube, so that it does not stick far out of the window (or into it),
    // and no deeper when coming closer, so that it does not reach for the user's face.
    const float Depth = 0.5f;
    const float TrailWidth = 2, PredictionWidth = 1.5f, PredictionDash = 4, PredictionGap = 3;
    const int PredictionSteps = 48;
    // The sorting order of the lines and of the labels: drawn over the window's panel (0), the labels over the lines.
    const int LinesSortingOrder = 1, LabelsSortingOrder = 2;

    public static readonly Color TemperamentColor = UiKit.Colors.Done;
    public static readonly Color MoodColor = UiKit.Colors.DigitalSilence;
    public static readonly Color CurrentColor = UiKit.Colors.BackgroundLine;
    static readonly Color EdgeColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.22f);
    static readonly Color AxisColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.35f);
    static readonly Color PlusColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.7f);
    static readonly Color MinusColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.4f);
    static readonly Color CategoryColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.35f);
    static readonly Color CategoryNameColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.55f);

    // The views along an axis, as (yaw, pitch).
    static readonly Dictionary<string, Vector2> Views = new Dictionary<string, Vector2>
    {
        { "P", new Vector2(Mathf.PI / 2, 0) },
        { "A", new Vector2(0, Mathf.PI / 2) },
        { "D", new Vector2(0, 0) },
    };

    AffectEngine affect;
    PanelSettings panelSettings;
    Transform plot, depth, space;
    Material material;
    PadLines frame, trails, predictions;
    readonly List<(Transform label, Vector3 point)> placed = new List<(Transform, Vector3)>();
    readonly List<(CubeLabel dot, Func<Vector3> point)> dots = new List<(CubeLabel, Func<Vector3>)>();
    CubeLabel moodDot, temperamentDot;   // hidden while Emotional reaction is Off, and T's label
    Vector2 size;   // of the plot, in panel pixels

    float yaw = StartYaw, pitch = StartPitch, distance = DefaultDistance;
    Vector2? target;   // the view the cube turns to
    Matrix4x4 shown;   // the projection the plot was drawn with

    /// <summary>
    /// Builds the cube in <paramref name="parent"/> (the window, beside its panel); its labels are panels on the window's <paramref name="panelSettings"/>.
    /// </summary>
    public static PadCube Create(Transform parent, AffectEngine affect, PanelSettings panelSettings)
    {
        var go = new GameObject("PadCube");
        go.transform.SetParent(parent, false);
        var cube = go.AddComponent<PadCube>();
        cube.Build(affect, panelSettings);
        return cube;
    }

    void Build(AffectEngine affect, PanelSettings panelSettings)
    {
        this.affect = affect;
        this.panelSettings = panelSettings;
        plot = Child("Plot", transform);
        plot.localScale = Vector3.one * UiKit.MetersPerPixel;
        depth = Child("Depth", plot);
        space = Child("Space", depth);
        material = PadLines.CreateMaterial();
        // The trails and predictions (#269) lie over the frame and under the dots; Refresh draws them anew each time.
        frame = CreateLines("Lines");
        trails = CreateLines("Trails");
        predictions = CreateLines("Predictions");
        CreateFrame();
        CreateCategories();
        temperamentDot = CreateDot("T", TemperamentColor, () => affect.Temperament);
        moodDot = CreateDot("M", MoodColor, () => affect.Mood);
        CreateDot("C", CurrentColor, () => affect.Current);
        Refresh();
    }

    void OnDestroy() => Destroy(material);

    static Transform Child(string name, Transform parent)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    /// <summary>The cube's space: a PAD point there is where the plot shows it.</summary>
    public Transform Space => space;

    /// <summary>How far the cube reaches behind the middle of its plot at most, in meters, however it is turned: half its diagonal.</summary>
    public float ReachBehind => Mathf.Sqrt(3) * Scale * Depth * Mathf.Min(size.x, size.y) * UiKit.MetersPerPixel;

    /// <summary>The plot's space, in panel pixels from the middle of the plot, y up.</summary>
    public Transform Plot => plot;

    /// <summary>The lines of the frame (edges and axes), the trails, and the predictions.</summary>
    public PadLines Frame => frame;
    public PadLines Trails => trails;
    public PadLines Predictions => predictions;

    /// <summary>The label named <paramref name="path"/>: "Axes/P+", "Categories/joy", "T", "M", "C".</summary>
    public CubeLabel Label(string path)
    {
        var label = transform.Find(path);
        return label != null ? label.GetComponent<CubeLabel>() : null;
    }

    PadLines CreateLines(string name)
    {
        var lines = Child(name, plot).gameObject.AddComponent<PadLines>();
        var renderer = lines.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingOrder = LinesSortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        lines.ToPlot = ToPlot;
        return lines;
    }

    // The 12 edges of the cube and the three axes, dashed, with their labels.
    void CreateFrame()
    {
        for (var x = -1; x <= 1; x += 2)
        for (var y = -1; y <= 1; y += 2)
        {
            frame.Add(new Vector3(x, y, -1), new Vector3(x, y, 1), EdgeColor, 1);
            frame.Add(new Vector3(x, -1, y), new Vector3(x, 1, y), EdgeColor, 1);
            frame.Add(new Vector3(-1, x, y), new Vector3(1, x, y), EdgeColor, 1);
        }
        var axes = Child("Axes", transform);
        foreach (var (name, axis) in new[] { ("P", Vector3.right), ("A", Vector3.up), ("D", Vector3.forward) })
        {
            frame.Add(-axis, axis, AxisColor, 1, 3, 3);
            Place(CreateLabel(axes, name + "+", 11, true, PlusColor, CubeLabel.Place.Centre), axis * 1.12f);
            Place(CreateLabel(axes, name + "−", 11, true, MinusColor, CubeLabel.Place.Centre), -axis * 1.12f);
        }
    }

    // Plutchik's categories and neutral: a small dot with the name beside it.
    void CreateCategories()
    {
        var layer = Child("Categories", transform);
        var plutchik = affect.Plutchik;
        foreach (var category in plutchik.Categories)
        {
            plutchik.TryToPad(category, out var point);
            Place(CreateLabel(layer, category, 10, false, CategoryNameColor, CubeLabel.Place.Right, (5, CategoryColor)), point);
        }
    }

    // A dot of the key's colour with a white outline and the key beside it.
    CubeLabel CreateDot(string key, Color color, Func<Vector3> point)
    {
        var dot = CreateLabel(transform, key, 12, true, color, CubeLabel.Place.AboveRight, (14, Color.white), (10, color));
        dots.Add((dot, point));
        return dot;
    }

    CubeLabel CreateLabel(Transform parent, string text, float size, bool bold, Color color, CubeLabel.Place where, params (float, Color)[] dot) =>
        CubeLabel.Create(parent, text, panelSettings, LabelsSortingOrder, text, color, size, bold, where, dot);

    void Place(CubeLabel label, Vector3 point) => placed.Add((label.transform, point));

    /// <summary>Where the PAD point <paramref name="pad"/> is in the plot (and its layers), depth included.</summary>
    Vector3 ToPlot(Vector3 pad) => plot.InverseTransformPoint(space.TransformPoint(pad));

    // Where the PAD point pad is in the cube's own space, where the labels lie.
    Vector3 ToLabels(Vector3 pad) => transform.InverseTransformPoint(space.TransformPoint(pad));

    /// <summary>
    /// Puts the cube in front of the plot whose middle is at <paramref name="centre"/> and which faces as <paramref name="rotation"/>
    /// (both in the world) and is <paramref name="plotSize"/> panel pixels large.
    /// </summary>
    public void Place(Vector3 centre, Quaternion rotation, Vector2 plotSize)
    {
        transform.SetPositionAndRotation(centre, rotation);
        size = plotSize;
    }

    /// <summary>Turns towards a view picked in the header, and shows where T, M and C are now; call every frame while shown.</summary>
    public void Refresh()
    {
        if (target is Vector2 view)
        {
            // A fifth of the way each frame, the yaw the short way round.
            var dy = Mathf.Atan2(Mathf.Sin(view.x - yaw), Mathf.Cos(view.x - yaw));
            yaw += dy * 0.2f;
            pitch += (view.y - pitch) * 0.2f;
            if (Mathf.Abs(dy) < 1e-3f && Mathf.Abs(view.y - pitch) < 1e-3f)
            {
                yaw = view.x;
                pitch = view.y;
                target = null;
            }
        }
        var scale = Mathf.Max(Mathf.Min(size.x, size.y), 1e-3f) * Scale * DefaultDistance / distance;
        // PAD's D points at the viewer, the canvas's z away from it, hence the mirrored z.
        space.localRotation = Quaternion.AngleAxis(-pitch * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(-yaw * Mathf.Rad2Deg, Vector3.up);
        space.localScale = new Vector3(scale, scale, -scale);
        depth.localScale = new Vector3(1, 1, Depth * Mathf.Min(1, distance / DefaultDistance));
        var projection = Matrix4x4.Scale(depth.localScale) * Matrix4x4.TRS(Vector3.zero, space.localRotation, space.localScale);
        if (projection != shown)
        {
            shown = projection;
            frame.Redraw();
            foreach (var (label, point) in placed)
                label.localPosition = ToLabels(point);
        }
        if (moodDot.Shown != affect.Reacting)
        {
            moodDot.Shown = affect.Reacting;
            temperamentDot.TextShown = affect.Reacting;
        }
        // The panels of the dots are drawn back to front by their distance, the nearest last.
        foreach (var (dot, point) in dots)
            dot.transform.localPosition = ToLabels(point());
        DrawTrails();
        DrawPredictions();
    }

    // The trails: the path of the engine's past span from the history, fading with age, joined to the point now.
    // M's leaves out where Emotional reaction was Off; T moves only when it is set, so its trail ends at its last sample.
    void DrawTrails()
    {
        var history = affect.History;
        var span = affect.PastSpan;
        var first = history.Count;
        while (first > 0 && history[first - 1].Clock >= affect.Clock - span)
            first--;
        trails.Clear();
        if (affect.Reacting)
            Trail(first, MoodColor, s => s.Mood, affect.Mood, true);
        Trail(first, CurrentColor, s => s.Current, affect.Current, false);
        Trail(first, TemperamentColor, s => s.Temperament, null, false);
    }

    void Trail(int first, Color color, Func<AffectEngine.Sample, Vector3> point, Vector3? now, bool onlyReacting)
    {
        var history = affect.History;
        var span = affect.PastSpan;
        for (var i = first + 1; i < history.Count; i++)
        {
            if (onlyReacting && !(history[i - 1].Reacting && history[i].Reacting))
                continue;
            var age = (float)(affect.Clock - history[i].Clock) / span;
            trails.Add(point(history[i - 1]), point(history[i]), UiKit.Colors.Fade(color, 0.45f * (1 - age) + 0.03f), TrailWidth);
        }
        if (now is Vector3 to)
            trails.Add(first < history.Count ? point(history[history.Count - 1]) : to, to, UiKit.Colors.Fade(color, 0.48f), TrailWidth);
    }

    // The prediction: where M and C go in the engine's prediction span without further impulses, in 48 steps, dashed;
    // none while Off.
    void DrawPredictions()
    {
        predictions.Clear();
        if (!affect.Reacting)
            return;
        var span = affect.PredictionSpan;
        // M's path, then C's: each is dashed as a whole, the dashes running on from step to step.
        foreach (var (start, color, pick) in new (Vector3, Color, Func<(Vector3 m, Vector3 c), Vector3>)[]
            { (affect.Mood, MoodColor, p => p.m), (affect.Current, CurrentColor, p => p.c) })
        {
            var from = start;
            for (var i = 1; i <= PredictionSteps; i++)
            {
                var to = pick(affect.Predict(span * i / PredictionSteps));
                predictions.Add(from, to, UiKit.Colors.Fade(color, 0.4f), PredictionWidth, PredictionDash, PredictionGap, i > 1);
                from = to;
            }
        }
    }

    /// <summary>The P/A/D values of T, M (while Emotional reaction is On) and C, a line each in its colour.</summary>
    public string Values
    {
        get
        {
            var text = new StringBuilder();
            foreach (var (key, color, point) in new[] { ("T", TemperamentColor, affect.Temperament), ("M", MoodColor, affect.Mood), ("C", CurrentColor, affect.Current) })
                if (key != "M" || affect.Reacting)
                    text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{key} P {UiKit.Signed(point.x)}  A {UiKit.Signed(point.y)}  D {UiKit.Signed(point.z)}</color>\n");
            return text.ToString().TrimEnd('\n');
        }
    }

    /// <summary>Back to the starting distance and viewing angle (↺).</summary>
    public void ResetView()
    {
        distance = DefaultDistance;
        target = new Vector2(StartYaw, StartPitch);
    }

    /// <summary>Moves away from the cube (−).</summary>
    public void Farther() => SetDistance(distance * ButtonStep);

    /// <summary>Moves closer to the cube (+).</summary>
    public void Closer() => SetDistance(distance / ButtonStep);

    /// <summary>Turns to look along the axis "P", "A" or "D".</summary>
    public void View(string axis) => target = Views[axis];

    void SetDistance(float value) => distance = Mathf.Clamp(value, MinDistance, MaxDistance);

    /// <summary>The pointer moved by <paramref name="delta"/> panel pixels (y up) while dragging on the plot: the cube turns with it.</summary>
    public void Drag(Vector2 delta)
    {
        target = null;
        yaw += delta.x * RadiansPerPixel;
        pitch = Mathf.Clamp(pitch - delta.y * RadiansPerPixel, -Mathf.PI / 2, Mathf.PI / 2);
    }

    /// <summary>
    /// A scroll of <paramref name="up"/> (uGUI's scroll delta, up positive) on the plot: up moves closer. The thumbstick
    /// (<paramref name="thumbstick"/>) scrolls every frame while held, the wheel once per notch.
    /// </summary>
    public void Scroll(float up, bool thumbstick = false)
    {
        var amount = thumbstick
            ? up / TrackedScrollAtFullStick * ThumbstickPerSecond * Mathf.Min(Time.unscaledDeltaTime, 0.1f)
            : up * WheelPerScroll;
        SetDistance(distance * Mathf.Exp(-amount));
    }

}
