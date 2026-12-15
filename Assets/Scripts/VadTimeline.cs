using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The timeline of the VAD tab (#196): the last <see cref="VadHistory.TimelineSeconds"/> of a <see cref="VadHistory"/>, drawn as
/// one mesh. Per column of the graphic: the level (red where a frame counted as speech), the speech threshold, frames of
/// digital silence; across the last frames the background noise detection window, marked, with the background noise level, and
/// its fill as a bar below; the utterances shaded (reddish when the transcript was empty), a line where each was sent, and its
/// number at its start. <see cref="Draw"/> redraws it; nothing else changes it.
/// It is an element of the settings window's panel (#280), drawing its rectangles with <c>generateVisualContent</c> and the numbers as
/// labels; the rectangles are worked out with y upwards from its bottom, as on the uGUI canvas before, and turned over when drawn.
/// </summary>
[UxmlElement]
public partial class VadTimeline : VisualElement
{
    public const float MinDb = -80;
    const float FillBarHeight = 6;   // the bar of the window fill below the plot, with a gap above it
    /// <summary>How far above the bottom of the graphic the plot starts; the meter of the VAD tab starts at the same height.</summary>
    public const float PlotBottom = FillBarHeight + 2;

    static readonly Color Background = UiKit.Colors.Neutral;
    static readonly Color LevelColor = UiKit.Colors.Fade(UiKit.Colors.Text, 0.4f);
    static readonly Color WindowColor = UiKit.Colors.Fade(UiKit.Colors.BackgroundLine, 0.10f);
    static readonly Color MarkColor = new Color(0.94f, 0.63f, 0.19f);   // orange: nothing else on the timeline uses it
    static readonly Color UtteranceColor = UiKit.Colors.Fade(UiKit.Colors.Accent, 0.12f);
    static readonly Color EmptyUtteranceColor = UiKit.Colors.Fade(UiKit.Colors.Failed, 0.20f);

    readonly List<(Rect rect, Color color)> quads = new List<(Rect, Color)>();
    readonly List<Label> labels = new List<Label>();
    float[] columnDb = new float[0];   // the loudest frame of each column, in dBFS; NaN: none
    float[] columnThreshold = new float[0];
    bool[] columnLoud = new bool[0];
    bool[] columnZero = new bool[0];

    public VadTimeline() => generateVisualContent += Generate;

    /// <summary>The rectangles drawn now, from the bottom left corner, with their colours.</summary>
    public IReadOnlyList<(Rect rect, Color color)> Quads => quads;

    /// <summary>The y of <paramref name="db"/> in a plot of height <paramref name="height"/>, from its bottom; clamped to the scale.</summary>
    public static float YOf(float db, float height) => Mathf.InverseLerp(MinDb, 0, db) * height;

    /// <summary>Redraws the timeline from <paramref name="history"/>.</summary>
    public void Draw(VadHistory history)
    {
        quads.Clear();
        var size = contentRect.size;
        if (size.x >= 1 && size.y > FillBarHeight * 2)
            Build(history, size);
        else
            ShowLabels(0);
        MarkDirtyRepaint();
    }

    void Build(VadHistory history, Vector2 size)
    {
        var frames = history.Frames;
        var total = history.FramesProcessed;
        var timelineFrames = VadHistory.TimelineFrames;
        var windowFrames = VadHistory.WindowFrames;
        var first = total - timelineFrames;   // the frame at the left edge, which may not exist yet
        var plotBottom = PlotBottom;
        var plotHeight = size.y - plotBottom;
        float XOf(int frame) => size.x * (frame - first) / timelineFrames;
        float YPlot(float db) => plotBottom + YOf(db, plotHeight);
        void Add(float x0, float x1, float y0, float y1, Color color)
        {
            if (x1 > x0 && y1 > y0)
                quads.Add((Rect.MinMaxRect(x0, y0, x1, y1), color));
        }

        Add(0, size.x, 0, size.y, Background);

        // The background noise detection window, and how much of it is filled.
        var windowX = XOf(total - windowFrames);
        Add(Mathf.Max(0, windowX), size.x, plotBottom, size.y, WindowColor);
        var stats = history.Stats;
        var windowWidth = size.x - windowX;
        Add(windowX, size.x, 0, FillBarHeight, UiKit.Colors.Fade(UiKit.Colors.Text, 0.12f));
        Add(size.x - windowWidth * stats.FillSeconds / UtteranceDetector.BackgroundNoiseDetectionWindowSeconds, size.x, 0, FillBarHeight, UiKit.Colors.BackgroundLine);

        // The utterances: shaded from where their audio starts to where they were sent, then the one in progress.
        var labelCount = 0;
        foreach (var utterance in history.Utterances)
        {
            var x0 = XOf(utterance.StartFrame);
            var x1 = XOf(utterance.EndFrame);
            if (x1 <= 0)
                continue;
            Add(Mathf.Max(0, x0), x1, plotBottom, size.y, utterance.IsEmpty ? EmptyUtteranceColor : UtteranceColor);
            Add(x1 - 1, x1 + 1, plotBottom, size.y, UiKit.Colors.Accent);
            ShowLabel(labelCount++, "u" + utterance.Number, Mathf.Max(0, x0), size, null);
        }
        if (history.UtteranceRunning)
        {
            var i = frames.Count;
            while (i > 0 && frames[i - 1].InUtterance)
                i--;
            Add(Mathf.Max(0, XOf(total - frames.Count + i)), size.x, plotBottom, size.y, UtteranceColor);
        }
        // The microphone events: a line where it was closed, tagged R, X or A.
        foreach (var mark in history.Marks)
        {
            var x = XOf(mark.Frame);
            if (x < 0)
                continue;
            Add(x - 1, x + 1, plotBottom, size.y, MarkColor);
            ShowLabel(labelCount++, MicrophoneMark.TagOf(mark.Event), Mathf.Max(0, x), size, MarkColor);
        }
        ShowLabels(labelCount);

        // One column per pixel: the loudest frame, whether it counted as speech, the speech threshold, digital silence.
        var columns = (int)size.x;
        if (columnDb.Length < columns)
        {
            columnDb = new float[columns];
            columnThreshold = new float[columns];
            columnLoud = new bool[columns];
            columnZero = new bool[columns];
        }
        for (var c = 0; c < columns; c++)
        {
            columnDb[c] = float.NaN;
            columnThreshold[c] = float.NaN;
            columnLoud[c] = columnZero[c] = false;
        }
        for (var i = 0; i < frames.Count; i++)
        {
            var c = (int)XOf(total - frames.Count + i);
            if (c < 0 || c >= columns)
                continue;
            var frame = frames[i];
            var db = VadHistory.Decibels(frame.Level);
            if (float.IsNaN(columnDb[c]) || db > columnDb[c])
                columnDb[c] = db;
            columnLoud[c] |= frame.Loud;
            columnZero[c] |= frame.DigitalSilence;
            if (!float.IsInfinity(frame.SpeechThreshold))
                columnThreshold[c] = VadHistory.Decibels(frame.SpeechThreshold);
        }
        for (var c = 0; c < columns; c++)
        {
            if (float.IsNaN(columnDb[c]))
                continue;
            Add(c, c + 1, plotBottom, YPlot(columnDb[c]), columnLoud[c] ? UiKit.Colors.LevelHot : LevelColor);
            if (columnZero[c])
                Add(c, c + 1, plotBottom, plotBottom + 5, UiKit.Colors.DigitalSilence);
            if (!float.IsNaN(columnThreshold[c]))
                Add(c, c + 1, YPlot(columnThreshold[c]) - 1, YPlot(columnThreshold[c]) + 1, UiKit.Colors.ThresholdLine);
        }

        // The background noise level now, across the window.
        if (stats.HasValue)
        {
            var y = YPlot(VadHistory.Decibels(stats.BackgroundNoiseLevel));
            Add(Mathf.Max(0, windowX), size.x, y - 1, y + 1, UiKit.Colors.BackgroundLine);
        }
    }

    // The numbers of the utterances and the tags of the microphone events: a pool of texts, as many as are shown.
    void ShowLabel(int index, string text, float x, Vector2 size, Color? color)
    {
        while (labels.Count <= index)
        {
            var label = new Label { name = "Label", pickingMode = PickingMode.Ignore };
            label.AddToClassList("timeline__label");
            Add(label);
            labels.Add(label);
        }
        var shown = labels[index];
        shown.text = text;
        shown.style.color = color ?? UiKit.Colors.Text;
        shown.style.display = DisplayStyle.Flex;
        // Its upper left corner 2 right of x and 1 below the top.
        shown.style.left = x + 2;
        shown.style.top = 1;
    }

    void ShowLabels(int count)
    {
        for (var i = count; i < labels.Count; i++)
            labels[i].style.display = DisplayStyle.None;
    }

    /// <summary>The labels shown now: the numbers of the utterances and the tags of the microphone events.</summary>
    public IEnumerable<Label> Labels => labels.FindAll(l => l.style.display != DisplayStyle.None);

    // The rectangles, turned over: the panel's y runs downwards.
    void Generate(MeshGenerationContext context)
    {
        if (quads.Count == 0)
            return;
        var height = contentRect.height;
        var mesh = context.Allocate(quads.Count * 4, quads.Count * 6);
        for (var q = 0; q < quads.Count; q++)
        {
            var (rect, color) = quads[q];
            float top = height - rect.yMax, bottom = height - rect.yMin;
            mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, top, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, top, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, bottom, Vertex.nearZ), tint = color });
            mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, bottom, Vertex.nearZ), tint = color });
            var i = (ushort)(q * 4);
            mesh.SetNextIndex(i);
            mesh.SetNextIndex((ushort)(i + 1));
            mesh.SetNextIndex((ushort)(i + 2));
            mesh.SetNextIndex(i);
            mesh.SetNextIndex((ushort)(i + 2));
            mesh.SetNextIndex((ushort)(i + 3));
        }
    }
}
