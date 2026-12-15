using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

// The PAD cube of the Affect tab (#268): the dots of T, M and C at the engine's points, the values, the view controls; the
// trails and predictions (#269); Emotional reaction Off. The cube is 3D geometry in front of the tab's plot (#281).
public partial class AffectTabTests
{
    PadCube Cube => tab.Cube;
    const string CubeHeader = "Top/Cube/CubeHeader/";

    // Where a label of the cube is, in the plot's space (panel pixels from its middle, y up, z away from the viewer).
    Vector3 InPlot(Transform t) => Cube.Plot.InverseTransformPoint(t.position);
    Vector3 AxisLabel(string name) => InPlot(Cube.Label("Axes/" + name).transform);

    // The cube is placed once the panel has laid its plot out.
    async Task CreateCube()
    {
        CreateTab();
        await LaidOut();
    }

    void Settle()
    {
        for (var i = 0; i < 200; i++)
            tab.Refresh();
    }

    void Press(string button)
    {
        Click(CubeHeader + button);
        Settle();
    }

    static readonly Vector3 Anger = new Vector3(-0.625f, 0.2325f, 0.035f);
    static readonly Vector3 Sadness = new Vector3(-0.65f, -0.5475f, -0.29f);

    // The lines of a layer of the cube in the colour of a key, in the order drawn.
    static List<(Vector3 From, Vector3 To, Color Color, float Dash)> LinesOf(PadLines lines, Color key)
    {
        var of = new List<(Vector3, Vector3, Color, float)>();
        for (var i = 0; i < lines.Count; i++)
            if (Mathf.Approximately(lines[i].Color.r, key.r) && Mathf.Approximately(lines[i].Color.g, key.g) && Mathf.Approximately(lines[i].Color.b, key.b))
                of.Add(lines[i]);
        return of;
    }

    static bool Touches(List<(Vector3 From, Vector3 To, Color Color, float Dash)> lines, Vector3 point) =>
        lines.Any(l => Vector3.Distance(l.From, point) < 1e-3f || Vector3.Distance(l.To, point) < 1e-3f);

    // The cube's back half is behind the panel, whose depth (PanelDepth) must not hide it.
    [Test]
    public async Task TheWindowsDepth_HidesNothingOfTheCube_AndIsBackAtThePanelOnceTheTabIsLeft()
    {
        sphere.transform.position = new Vector3(0, 100, 0);   // it stands before the window
        await CreateCube();
        var depth = view.GetComponent<PanelDepth>();
        var camera = new GameObject("CubeCamera").AddComponent<Camera>();
        var texture = new RenderTexture(512, 512, 24);
        try
        {
            camera.transform.position = view.transform.position - view.transform.forward * 0.8f + view.transform.right * 0.3f;
            camera.transform.LookAt(Cube.transform.position, view.transform.up);
            camera.fieldOfView = 25;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.targetTexture = texture;
            // The Editor compiles a shader when it is first drawn, and draws a placeholder meanwhile.
            camera.Render();
            await Awaitable.WaitForSecondsAsync(2);

            // T, M and C are at the same point, where any of them may be drawn last: only C stays.
            Cube.Label("T").gameObject.SetActive(false);
            Cube.Label("M").gameObject.SetActive(false);

            var with = Render(camera);
            depth.enabled = false;
            depth.Quad(0).gameObject.SetActive(false);
            var without = Render(camera);
            var different = with.Zip(without, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b)).Count(d => d > 6);
            Assert.That(without.Select(p => (p.r, p.g, p.b)).Distinct().Count(), Is.GreaterThan(10), "the window is in the picture");
            // Labels that overlap at about the same depth may be drawn in another order (about 100 pixels); a hidden back half is some 4000.
            Assert.That(different, Is.LessThan(500), "pixels the depth changes");
        }
        finally
        {
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(texture);
        }

        Assert.That(depth.Behind, Is.GreaterThan(PanelDepth.DefaultBehind));
        tab.Hide();
        Assert.That(depth.Behind, Is.EqualTo(PanelDepth.DefaultBehind));
    }

    static Color32[] Render(Camera camera)
    {
        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = camera.targetTexture;
        var image = new Texture2D(camera.targetTexture.width, camera.targetTexture.height, TextureFormat.RGBA32, false);
        image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
        RenderTexture.active = previous;
        var pixels = image.GetPixels32();
        Object.DestroyImmediate(image);
        return pixels;
    }

    [Test]
    public void TheTrails_OfTMAndC_ReachBack60SecondsTimesTheSpeed_FadingWithAge()
    {
        CreateTab();
        var affect = turns.Affect;
        turns.Impulse(Anger, 1, "test");   // at 0 s
        for (var i = 0; i < 60; i++)
            affect.Tick(1);
        turns.Impulse(Sadness, 1, "test");   // at 60 s
        for (var i = 0; i < 30; i++)
            affect.Tick(1);   // now 90 s
        tab.Refresh();

        var current = LinesOf(Cube.Trails, PadCube.CurrentColor);
        Assert.That(Touches(current, Sadness), "the impulse 30 s ago");
        Assert.That(Touches(current, Anger), Is.False, "not the impulse 90 s ago");
        Assert.That(current.Last().To, Is.EqualTo(affect.Current), "up to C");
        Assert.That(LinesOf(Cube.Trails, PadCube.MoodColor), Is.Not.Empty);
        Assert.That(LinesOf(Cube.Trails, PadCube.TemperamentColor), Is.Not.Empty);
        Assert.That(current.Max(l => l.Color.a), Is.EqualTo(0.48f).Within(1e-4f), "about half as opaque as the dots");
        Assert.That(current.Min(l => l.Color.a), Is.LessThan(0.1f), "the oldest faded");
        Assert.That(current.All(l => l.Dash == 0), "solid");

        affect.Speed = 2;
        tab.Refresh();
        Assert.That(Touches(LinesOf(Cube.Trails, PadCube.CurrentColor), Anger), "at 2× the last 120 s");
    }

    [Test]
    public void ThePredictions_OfMAndC_AreDashed_AndReach30SecondsTimesTheSpeedAhead()
    {
        CreateTab();
        var affect = turns.Affect;
        turns.Impulse(Sadness, 1, "test");
        affect.Speed = 2;
        tab.Refresh();

        var (mood, current) = affect.Predict(60);
        foreach (var (key, color, now, then) in new[] { ("M", PadCube.MoodColor, affect.Mood, mood), ("C", PadCube.CurrentColor, affect.Current, current) })
        {
            var lines = LinesOf(Cube.Predictions, color);
            Assert.That(lines, Is.Not.Empty, key);
            Assert.That(Vector3.Distance(lines.First().From, now), Is.LessThan(1e-4f), key + " from now");
            Assert.That(Vector3.Distance(lines.Last().To, then), Is.LessThan(1e-4f), key + " to 30 s × 2 ahead");
            Assert.That(lines.All(l => l.Dash > 0), key + " dashed");
            Assert.That(lines.All(l => l.Color.a < 0.5f), key + " about half as opaque as the dots");
        }
    }

    [Test]
    public void Off_TheCubeHasNoMoodAndNoPrediction_AndOnlyTheLabelOfC()
    {
        CreateTab();
        var affect = turns.Affect;
        turns.Impulse(Sadness, 1, "test");
        for (var i = 0; i < 10; i++)
            affect.Tick(1);

        turns.EmotionalReaction = false;
        affect.Current = Anger;
        affect.Tick(1);
        tab.Refresh();

        Assert.That(Cube.Label("M").Shown, Is.False, "no M");
        Assert.That(Cube.Label("T").Shown, "T's dot stays");
        Assert.That(Cube.Label("T").TextShown, Is.False, "no T label");
        Assert.That(Cube.Label("C").TextShown, "the C label");
        Assert.That(Cube.Predictions.Count, Is.Zero, "no prediction");
        Assert.That(LinesOf(Cube.Trails, PadCube.MoodColor), Is.Empty, "no M trail");
        Assert.That(Touches(LinesOf(Cube.Trails, PadCube.CurrentColor), Anger), "C's trail");
        var values = Text(AffectTab.CubePlotPath + "/Values");
        StringAssert.Contains("T P ", values);
        StringAssert.Contains("C P ", values);
        StringAssert.DoesNotContain("M P ", values);
        Assert.That(HintOf(AffectTab.CubePlotPath), Is.EqualTo(Variant(AffectTab.CubePlotPath, AffectTab.OffState)).And.Contains("C current emotion. Drag"));

        turns.EmotionalReaction = true;
        tab.Refresh();
        Assert.That(Cube.Label("M").Shown, "M again");
        Assert.That(Cube.Label("T").TextShown, "the T label again");
        Assert.That(Cube.Predictions.Count, Is.GreaterThan(0), "the prediction again");
        StringAssert.Contains("M P ", Text(AffectTab.CubePlotPath + "/Values"));
    }

    [Test]
    public async Task TheCube_HasTheDotsOfTMAndC_AtTheEnginesPoints_InItsSpace_AndTheyFollow()
    {
        await CreateCube();
        var affect = turns.Affect;

        foreach (var (key, point) in new[] { ("T", affect.Temperament), ("M", affect.Mood), ("C", affect.Current) })
        {
            var dot = Cube.Label(key);
            Assert.That(Vector3.Distance(Cube.Space.InverseTransformPoint(dot.transform.position), point), Is.LessThan(1e-3f), key);
            Assert.That(dot.Text, Is.EqualTo(key));
        }

        turns.Impulse(Sadness, 1, "test");
        tab.Refresh();

        Assert.That(Vector3.Distance(Cube.Space.InverseTransformPoint(Cube.Label("C").transform.position), affect.Current), Is.LessThan(1e-3f), "follows C");
        Assert.That(Vector3.Distance(Cube.Space.InverseTransformPoint(Cube.Label("M").transform.position), affect.Mood), Is.LessThan(1e-3f), "follows M");
    }

    [Test]
    public void TheCube_ShowsTheValuesOfTMAndC_InThePrototypesFormat()
    {
        CreateTab();
        turns.Impulse(Sadness, 1, "test");
        tab.Refresh();

        var values = Text(AffectTab.CubePlotPath + "/Values");

        StringAssert.Contains("T P +0.56  A −0.18  D +0.49", values);   // trust
        StringAssert.Contains("C P −0.65  A −0.55  D −0.29", values);
        StringAssert.Contains("M P ", values);
        Assert.That(values.IndexOf("T P"), Is.LessThan(values.IndexOf("M P")));
        Assert.That(values.IndexOf("M P"), Is.LessThan(values.IndexOf("C P")));
    }

    [Test]
    public async Task TheCube_HasEdgesAxesWithLabels_AndTheCategoriesOfPlutchik()
    {
        await CreateCube();

        foreach (var name in new[] { "P+", "P−", "A+", "A−", "D+", "D−" })
            Assert.That(Cube.Label("Axes/" + name).Text, Is.EqualTo(name));
        foreach (var category in new[] { "joy", "trust", "fear", "surprise", "sadness", "disgust", "anger", "anticipation", "neutral" })
        {
            var point = Cube.Label("Categories/" + category);
            Assert.That(point, Is.Not.Null, category);
            Assert.That(point.Text, Is.EqualTo(category));
        }
        var sadness = Cube.Label("Categories/sadness").transform;
        Assert.That(Vector3.Distance(Cube.Space.InverseTransformPoint(sadness.position), Sadness), Is.LessThan(1e-3f));
        Assert.That(Cube.Frame.Count, Is.EqualTo(12 + 3), "12 edges and 3 axes");
        Assert.That(Text("Top/Cube/CubeHeader/Title"), Is.EqualTo("PAD space"));
    }

    // The cube is drawn in front of the middle of its plot, the window's panel behind it (#281).
    [Test]
    public async Task TheCube_StandsInFrontOfTheMiddleOfItsPlot()
    {
        await CreateCube();

        var plot = view.Bounds(AffectTab.PageName + "/" + AffectTab.CubePlotPath);
        Assert.That(Vector3.Distance(Cube.Plot.position, view.WorldPoint(plot.center)), Is.LessThan(1e-5f));
        Assert.That(Cube.Plot.rotation, Is.EqualTo(view.transform.rotation));
        Assert.That(Cube.Plot.lossyScale.x, Is.EqualTo(UiKit.MetersPerPixel).Within(1e-6f), "a unit of the plot is a pixel of the panel");
        var window = view.GetComponent<UnityEngine.UIElements.UIRenderer>().sortingOrder;
        Assert.That(Cube.Frame.GetComponent<MeshRenderer>().sortingOrder, Is.GreaterThan(window), "drawn over the window");
        Assert.That(Cube.Label("Axes/A+").GetComponent<UnityEngine.UIElements.UIRenderer>().sortingOrder, Is.GreaterThan(window),
            "the labels too, also behind the window's plane");
    }

    [Test]
    public async Task TheHeader_HasReset_FartherCloser_ThenAGap_ThenPAD()
    {
        await CreateCube();

        var names = AffectTab.CubeButtons;
        var x = names.Select(n => Bounds(CubeHeader + n).xMin).ToArray();
        for (var i = 1; i < names.Length; i++)
            Assert.That(x[i], Is.GreaterThan(x[i - 1]), names[i] + " right of " + names[i - 1]);
        Assert.That(x[3] - x[2], Is.GreaterThan(x[2] - x[1]), "a bigger gap before P");
        Assert.That(names.Select(n => Text(CubeHeader + n)), Is.EqualTo(new[] { "↺", "−", "+", "P", "A", "D" }));
    }

    [Test]
    public async Task AtTheStartingView_DPlusIsLowerLeftAndInFront_PPlusLowerRight()
    {
        await CreateCube();

        Assert.That(AxisLabel("D+").x, Is.LessThan(0), "D+ left");
        Assert.That(AxisLabel("D+").y, Is.LessThan(0), "D+ below the centre");
        Assert.That(AxisLabel("D+").z, Is.LessThan(0), "D+ towards the viewer");
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(0), "P+ right");
        Assert.That(AxisLabel("P+").y, Is.LessThan(0), "P+ below the centre");
        Assert.That(AxisLabel("A+").y, Is.GreaterThan(0), "A+ up");
    }

    [Test]
    public async Task PAD_LookAlongTheirAxis()
    {
        await CreateCube();

        Press("D");
        Assert.That(AxisLabel("D+").x, Is.EqualTo(0).Within(0.5f), "D points at the viewer");
        Assert.That(AxisLabel("D+").z, Is.LessThan(0), "towards the viewer");
        Assert.That(AxisLabel("P+").y, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("A+").x, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(0), "P to the right");
        Assert.That(AxisLabel("A+").y, Is.GreaterThan(0), "A up");

        Press("P");
        Assert.That(AxisLabel("P+").x, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("P+").y, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("D+").x, Is.GreaterThan(0), "D to the right");

        Press("A");
        Assert.That(AxisLabel("A+").x, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("A+").y, Is.EqualTo(0).Within(0.5f));
        Assert.That(AxisLabel("D+").y, Is.LessThan(0), "D down");
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(0), "P to the right");
    }

    [Test]
    public async Task MinusAndPlus_ChangeTheDistance_AndStopAtItsLimits()
    {
        await CreateCube();
        Press("D");
        var atStart = AxisLabel("P+").x;

        Click(CubeHeader + "Closer");
        tab.Refresh();
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(atStart), "+ moves closer");
        for (var i = 0; i < 30; i++)
            Click(CubeHeader + "Closer");
        tab.Refresh();
        Assert.That(AxisLabel("P+").x / atStart, Is.EqualTo(6 / 1.9f).Within(1e-3f), "stops at 1.9");

        for (var i = 0; i < 60; i++)
            Click(CubeHeader + "Farther");
        tab.Refresh();
        Assert.That(AxisLabel("P+").x / atStart, Is.EqualTo(6 / 20f).Within(1e-3f), "stops at 20");

        Press("Reset");
        Assert.That(AxisLabel("P+").x, Is.Not.EqualTo(atStart).Within(0.5f), "back to the starting angle, not D");
        Press("D");
        Assert.That(AxisLabel("P+").x, Is.EqualTo(atStart).Within(0.01f), "back to the starting distance");
    }

    [Test]
    public async Task Dragging_RotatesTheCube()
    {
        await CreateCube();
        Press("D");

        Cube.Drag(new Vector2(Mathf.PI / 2 / 0.01f, 0));   // 0.01 rad per pixel: a quarter turn to the right
        tab.Refresh();

        Assert.That(AxisLabel("P+").x, Is.EqualTo(0).Within(0.5f), "now looking along P");
        Assert.That(AxisLabel("D+").x, Is.GreaterThan(0));

        Cube.Drag(new Vector2(0, 30));   // up
        tab.Refresh();
        Assert.That(AxisLabel("A+").z, Is.GreaterThan(0), "the top tilts away");
    }

    [Test]
    public async Task Scrolling_ChangesTheDistance()
    {
        await CreateCube();
        Press("D");
        var atStart = AxisLabel("P+").x;

        Cube.Scroll(6);   // the wheel up a notch
        tab.Refresh();
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(atStart), "up moves closer");

        Cube.Scroll(-6);
        Cube.Scroll(-6);
        tab.Refresh();
        Assert.That(AxisLabel("P+").x, Is.LessThan(atStart), "down moves away");

        var before = AxisLabel("P+").x;
        Cube.Scroll(5, thumbstick: true);   // the thumbstick up, for one frame
        tab.Refresh();
        Assert.That(AxisLabel("P+").x, Is.GreaterThan(before), "the thumbstick up moves closer");
        Assert.That(AxisLabel("P+").x / before, Is.LessThan(1.2f), "by a little per frame");
    }

    [Test]
    public void TheCubeAndItsButtons_HaveThePrototypesHints()
    {
        CreateTab();

        Assert.That(HintOf(AffectTab.CubePlotPath), Is.EqualTo(Tooltip(AffectTab.CubePlotPath)).And.Contains("M mood"));
        foreach (var button in AffectTab.CubeButtons)
            Assert.That(HintOf(CubeHeader + button), Is.EqualTo(Tooltip(CubeHeader + button)).And.Not.Empty, button);
    }

    [Test]
    public void ThePredictionOfAPath_IsDashedAsAWhole_NotRestartedInEveryStep()
    {
        var go = new GameObject("lines");
        var lines = go.AddComponent<PadLines>();
        // 60 lines of 1 px: restarted in each, every one would be drawn (a dash of 4 px is longer than a step); run on, 4 of
        // every 7 px are, 34 or 35 of them.
        for (var i = 0; i < 60; i++)
            lines.Add(new Vector3(i, 0, 0), new Vector3(i + 1, 0, 0), Color.white, 1, 4, 3, i > 0);

        var mesh = lines.Rebuild();
        Assert.That(mesh.vertexCount / 4, Is.InRange(33, 36), "4 of 7 px drawn, not all 60");
        Object.Destroy(go);
    }
}
