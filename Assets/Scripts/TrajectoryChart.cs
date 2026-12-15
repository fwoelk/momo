using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The trajectory chart of the <see cref="AffectTab"/> (#267): over time, how far the mood (M) and the current emotion (C)
/// are from the temperament (T) each sample had (Distance), or the pleasure of T, M and C (Pleasure), picked with the
/// header's chips, which the tab wires (<see cref="Pick"/>). The past, 60 s × the engine's <see cref="AffectEngine.Speed"/> from its <see cref="AffectEngine.History"/>,
/// fills the left 2/3 up to the "now" line; the <see cref="AffectEngine.Predict"/>ion of the next 30 s × speed, dashed, the
/// right 1/3. All labels lie inside the graph: the axis values at the left edge, the values of the line ends stacked in the
/// right corner away from the lines, "now" and the span of the past beside the now line. While Emotional reaction is Off
/// (<see cref="AffectEngine.Reacting"/>) the chart shows the pleasure of T and C without prediction and only C's value; the
/// Distance chip is hidden, and comes back selected when On again if Off had taken it away. An element of the settings window's
/// panel (#281) drawn with <c>generateVisualContent</c>, like <see cref="VadTimeline"/>: the lines are worked out with y upwards from
/// its bottom, as on the uGUI canvas before, and turned over when drawn; the labels are <see cref="Label"/>s, named as before.
/// </summary>
[UxmlElement]
public partial class TrajectoryChart : VisualElement
{
    /// <summary>The label of the now line.</summary>
    public const string NowLabel = "now";

    // The graph: 3 px inside at the top and bottom, labels 3 px from what they belong to, 11 px a line of them.
    const float Inset = 3, Pad = 3, LineHeight = 11, FontSize = 10;
    const int PredictionSteps = 60;

    static readonly Color GridColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.12f);
    static readonly Color LabelColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.5f);
    static readonly Color NowColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.55f);

    struct Polyline
    {
        public List<Vector2> points;
        public Color color;
        public float width, dash, gap;
    }

    /// <summary>What the chart shows: how far M and C are from T, or the pleasure of T, M and C.</summary>
    public enum Mode { Distance, Pleasure }

    Mode mode = Mode.Distance;
    bool modeForced;   // Off took Distance away; On brings it back
    readonly List<Polyline> lines = new List<Polyline>();
    readonly Dictionary<string, Label> labels = new Dictionary<string, Label>();

    public TrajectoryChart() => generateVisualContent += Generate;

    /// <summary>The engine whose state the chart draws; nothing is drawn without one.</summary>
    public AffectEngine Affect { get; set; }

    /// <summary>What the chart shows now: Off shows Pleasure, whatever was picked.</summary>
    public Mode Shown => mode;

    /// <summary>The label named <paramref name="name"/> ("Tick0", "M", "Span", "Now" …), if it was ever shown.</summary>
    public Label LabelNamed(string name) => labels.TryGetValue(name, out var label) ? label : null;

    /// <summary>Shows <paramref name="picked"/>, a chip's click.</summary>
    public void Pick(Mode picked)
    {
        mode = picked;
        modeForced = false;
        Refresh();
    }

    /// <summary>Draws the chart for the engine's state now; call every frame while shown.</summary>
    public void Refresh()
    {
        if (Affect == null)
            return;
        var on = Affect.Reacting;
        if (!on && mode == Mode.Distance)
        {
            mode = Mode.Pleasure;
            modeForced = true;
        }
        else if (on && modeForced)
        {
            mode = Mode.Distance;
            modeForced = false;
        }
        lines.Clear();
        var size = contentRect.size;
        if (size.x >= 1 && size.y > 2 * Inset)
            Draw(on);
        MarkDirtyRepaint();
    }

    void Draw(bool on)
    {
        var affect = Affect;
        var rect = new Rect(Vector2.zero, contentRect.size);
        float left = rect.xMin, right = rect.xMax, top = rect.yMax - Inset, bottom = rect.yMin + Inset;
        var distance = mode == Mode.Distance;
        double span = affect.PastSpan;
        var now = affect.Clock;
        float X(double t) => left + (float)((t - (now - span)) / (span + affect.PredictionSpan)) * (right - left);
        var keys = distance ? (on ? new[] { "M", "C" } : new[] { "C" }) : (on ? new[] { "T", "M", "C" } : new[] { "T", "C" });

        float ValueOf(string key, Vector3 t, Vector3 m, Vector3 c)
        {
            var point = key == "T" ? t : key == "M" ? m : c;
            return distance ? (point - t).magnitude : point.x;
        }

        var past = affect.History.Where(h => h.Clock >= now - span).ToList();
        var prediction = new List<(double clock, Vector3 m, Vector3 c)>();
        if (on)
            for (var i = 0; i <= PredictionSteps; i++)
            {
                var dt = (double)affect.PredictionSpan * i / PredictionSteps;
                var (m, c) = affect.Predict((float)dt);
                prediction.Add((now + dt, m, c));
            }

        float yMin = -1, yMax = 1;
        if (distance)
        {
            yMin = 0;
            yMax = 0.5f;
            foreach (var key in keys)
            {
                foreach (var h in past)
                    yMax = Mathf.Max(yMax, ValueOf(key, h.Temperament, h.Mood, h.Current));
                foreach (var p in prediction)
                    yMax = Mathf.Max(yMax, ValueOf(key, affect.Temperament, p.m, p.c));
            }
            yMax = Mathf.Ceil(yMax * 10 - 1e-4f) / 10;   // up to 0.1, without a float's tail adding a step
        }
        float Y(float v) => bottom + (v - yMin) / (yMax - yMin) * (top - bottom);

        // The grid and the axis values: the top one below its line, the others above.
        var ticks = distance ? new[] { 0, yMax / 2, yMax } : new[] { -1f, 0, 1 };
        for (var i = 0; i < ticks.Length; i++)
        {
            Line(GridColor, 1, 0, 0, new Vector2(left, Y(ticks[i])), new Vector2(right, Y(ticks[i])));
            var tick = ticks[i];
            var text = Mathf.Abs(tick - Mathf.Round(tick)) < 1e-4f
                ? Mathf.Round(tick).ToString("0", CultureInfo.InvariantCulture)
                : tick.ToString("0.00", CultureInfo.InvariantCulture);
            Label("Tick" + i, text, false, LabelColor, left + Pad, i == 2 ? Y(tick) - LineHeight + Pad : Y(tick) + Pad, 0);
        }

        var nowX = X(now);
        Line(NowColor, 1, 0, 0, new Vector2(nowX, bottom), new Vector2(nowX, top));

        // The lines: the past solid (M broken where Emotional reaction was Off) up to the value now, the prediction dashed.
        var ends = new List<(string key, float value, float y)>();
        foreach (var key in keys)
        {
            var color = ColorOf(key);
            var segment = new List<Vector2>();
            foreach (var h in past)
            {
                if (key == "M" && !h.Reacting)
                {
                    AddPolyline(segment, color, PastWidth(key), 0, 0);
                    segment = new List<Vector2>();
                    continue;
                }
                segment.Add(new Vector2(X(h.Clock), Y(ValueOf(key, h.Temperament, h.Mood, h.Current))));
            }
            var end = ValueOf(key, affect.Temperament, affect.Mood, affect.Current);
            segment.Add(new Vector2(nowX, Y(end)));
            AddPolyline(segment, color, PastWidth(key), 0, 0);
            if (prediction.Count > 0)
            {
                AddPolyline(prediction.Select(p => new Vector2(X(p.clock), Y(ValueOf(key, affect.Temperament, p.m, p.c)))).ToList(),
                    color, PastWidth(key), 4, 3);
                var last = prediction[prediction.Count - 1];
                end = ValueOf(key, affect.Temperament, last.m, last.c);
            }
            ends.Add((key, end, Y(end)));
        }

        // The values of the line ends, top first, stacked in the right corner away from where the lines end; the time on the
        // other side.
        var shown = ends.Where(e => on || e.key == "C").OrderByDescending(e => e.y).ToList();
        var linesLow = shown.Count > 0 && shown.Average(e => e.y) < (top + bottom) / 2;
        foreach (var key in new[] { "T", "M", "C" })
        {
            var index = shown.FindIndex(e => e.key == key);
            if (index < 0)
            {
                Hide(key);
                continue;
            }
            var value = shown[index].value;
            var text = key + " " + (distance ? value.ToString("0.00", CultureInfo.InvariantCulture) : UiKit.Signed(value));
            var y = linesLow ? top - LineHeight * (index + 1) + Pad : bottom + LineHeight * (shown.Count - 1 - index) + Pad;
            Label(key, text, true, ColorOf(key), right - Pad, y, 1);
        }
        var timeY = linesLow ? bottom + Pad : top - LineHeight + Pad;
        var unit = span >= 600 ? (span / 60).ToString("0.#", CultureInfo.InvariantCulture) + " min"
            : span.ToString("0.#", CultureInfo.InvariantCulture) + " s";
        Label("Span", "−" + unit, false, LabelColor, nowX - Pad, timeY, 1);
        Label("Now", NowLabel, false, LabelColor, nowX + Pad, timeY, 0);
    }

    /// <summary>The width of a past line in pixels: the temperament's is 1 px thicker than the mood's, which is 1 px thicker than the current emotion's.</summary>
    public static float PastWidth(string key) => key == "T" ? 3 : key == "M" ? 2 : 1;

    /// <summary>The lines drawn now: colour, width in pixels and dash (0 for solid).</summary>
    public IEnumerable<(Color Color, float Width, float Dash)> Lines => lines.Select(l => (l.color, l.width, l.dash));

    static Color ColorOf(string key) => key == "T" ? PadCube.TemperamentColor : key == "M" ? PadCube.MoodColor : PadCube.CurrentColor;

    void Line(Color color, float width, float dash, float gap, Vector2 from, Vector2 to) =>
        AddPolyline(new List<Vector2> { from, to }, color, width, dash, gap);

    void AddPolyline(List<Vector2> points, Color color, float width, float dash, float gap)
    {
        if (points.Count > 1)
            lines.Add(new Polyline { points = points, color = color, width = width, dash = dash, gap = gap });
    }

    // A label of the graph, named name, with its baseline at y (from the bottom); x is its left (pivot 0) or right (pivot 1) end.
    void Label(string name, string text, bool bold, Color color, float x, float y, float pivot)
    {
        if (!labels.TryGetValue(name, out var label))
        {
            label = new Label { name = name, pickingMode = PickingMode.Ignore };
            label.AddToClassList("chart__label");
            Add(label);
            labels[name] = label;
        }
        label.style.display = DisplayStyle.Flex;
        if (label.text != text)
            label.text = text;
        label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
        label.style.color = color;
        label.style.unityTextAlign = pivot > 0 ? TextAnchor.LowerRight : TextAnchor.LowerLeft;
        // The text's bottom is its descender, about a fifth of the font size below the baseline.
        label.style.bottom = y - FontSize * 0.2f;
        if (pivot > 0)
        {
            label.style.left = StyleKeyword.Auto;
            label.style.right = contentRect.width - x;
        }
        else
        {
            label.style.right = StyleKeyword.Auto;
            label.style.left = x;
        }
    }

    void Hide(string name)
    {
        if (labels.TryGetValue(name, out var label))
            label.style.display = DisplayStyle.None;
    }

    // The lines as quads, turned over: the panel's y runs downwards.
    void Generate(MeshGenerationContext context)
    {
        var quads = new List<(Vector2 a, Vector2 b, Vector2 along, float width, Color color)>();
        foreach (var line in lines)
        {
            var start = 0f;   // how far along the whole line this segment starts, so that the dashes run on from point to point
            for (var i = 1; i < line.points.Count; i++)
            {
                var a = line.points[i - 1];
                var b = line.points[i];
                var length = (b - a).magnitude;
                if (length < 1e-4f)
                    continue;
                var along = (b - a) / length;
                if (line.dash <= 0)
                {
                    // Half the width further at both ends, so that the segments of a line join without a notch.
                    quads.Add((a - along * line.width / 2, b + along * line.width / 2, along, line.width, line.color));
                    continue;
                }
                // Dash k covers k · period to k · period + dash along the whole line; draw the part of each in this segment.
                var period = line.dash + line.gap;
                var end = start + length;
                for (var k = Mathf.FloorToInt(start / period); k * period < end; k++)
                {
                    var from = Mathf.Max(k * period, start) - start;
                    var to = Mathf.Min(k * period + line.dash, end) - start;
                    if (to > from)
                        quads.Add((a + along * from, a + along * to, along, line.width, line.color));
                }
                start = end;
            }
        }
        if (quads.Count == 0 || quads.Count * 4 > ushort.MaxValue)
            return;
        var height = contentRect.height;
        var mesh = context.Allocate(quads.Count * 4, quads.Count * 6);
        for (var q = 0; q < quads.Count; q++)
        {
            var (a, b, along, width, color) = quads[q];
            var side = new Vector2(-along.y, along.x) * width / 2;
            foreach (var corner in new[] { a - side, a + side, b + side, b - side })
                mesh.SetNextVertex(new Vertex { position = new Vector3(corner.x, height - corner.y, Vertex.nearZ), tint = color });
            var i = (ushort)(q * 4);
            mesh.SetNextIndex(i);
            mesh.SetNextIndex((ushort)(i + 2));
            mesh.SetNextIndex((ushort)(i + 1));
            mesh.SetNextIndex(i);
            mesh.SetNextIndex((ushort)(i + 3));
            mesh.SetNextIndex((ushort)(i + 2));
        }
    }
}
