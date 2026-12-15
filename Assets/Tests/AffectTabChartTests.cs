using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

// The trajectory chart of the Affect tab (#267): its axis, line-end and time labels, its chips and hints, On and Off.
public partial class AffectTabTests
{
    TrajectoryChart Chart => (TrajectoryChart)Find(AffectTab.ChartPath);
    const string Chips = "Top/Side/Chart/ChartHeader/";
    VisualElement ChartChip(string name) => Find(Chips + name);
    bool Selected(string chip) => ChartChip(chip).ClassListContains(AffectTab.ChipSelectedClass);
    string ChartLabel(string name) => Chart.LabelNamed(name).text;
    bool ChartLabelShown(string name) => Chart.LabelNamed(name) is Label label && Shown(label);
    string[] Ticks() => new[] { ChartLabel("Tick0"), ChartLabel("Tick1"), ChartLabel("Tick2") };

    // The chart draws once the panel has laid it out.
    async Task CreateChart()
    {
        CreateTab();
        await LaidOut();
    }

    [Test]
    public async Task TheChartsDistanceAxis_GoesFrom0To0_50AtLeast_AndGrowsWithTheDistance()
    {
        await CreateChart();
        Assert.That(Ticks(), Is.EqualTo(new[] { "0", "0.25", "0.50" }), "M and C at T");

        turns.Impulse(Sadness, 1, "test");   // C at sadness: 1.49 from trust
        tab.Refresh();

        Assert.That(Ticks(), Is.EqualTo(new[] { "0", "0.75", "1.50" }));
    }

    [Test]
    public async Task TheChartShowsTheValuesOfTheLineEnds_AtTheEndOfThePrediction()
    {
        await CreateChart();
        Assert.That(ChartLabel("M"), Is.EqualTo("M 0.00"));
        Assert.That(ChartLabel("C"), Is.EqualTo("C 0.00"));
        Assert.That(ChartLabelShown("T"), Is.False, "Distance has no T");

        turns.Impulse(Sadness, 1, "test");
        tab.Refresh();
        // 30 s later (half-lives 20 s and 10 min): C 1.486 · 2^-1.5 + M's 0.223 · 0.633 = 0.666 from T.
        Assert.That(ChartLabel("C"), Is.EqualTo("C 0.67"));

        TestUtil.Send<ClickEvent>(ChartChip("Pleasure"));
        tab.Refresh();
        Assert.That(ChartLabel("T"), Is.EqualTo("T +0.56"), "trust's pleasure");
        Assert.That(ChartLabel("C"), Is.EqualTo("C +0.02"), "0.56 − 1.21 · 2^-1.5 − 0.18 · 0.633");
        Assert.That(Ticks(), Is.EqualTo(new[] { "-1", "0", "1" }));
    }

    [Test]
    public async Task TheSpanLabel_FollowsTheSpeed()
    {
        await CreateChart();
        Assert.That(ChartLabel("Span"), Is.EqualTo("−60 s"));
        Assert.That(ChartLabel("Now"), Is.EqualTo(TrajectoryChart.NowLabel));

        turns.Affect.Speed = 5;
        tab.Refresh();
        Assert.That(ChartLabel("Span"), Is.EqualTo("−300 s"));

        turns.Affect.Speed = 10;
        tab.Refresh();
        Assert.That(ChartLabel("Span"), Is.EqualTo("−10 min"));

        turns.Affect.Speed = 60;
        tab.Refresh();
        Assert.That(ChartLabel("Span"), Is.EqualTo("−60 min"));
    }

    [Test]
    public async Task TheNowLine_IsAtTwoThirds_AndTheLabelsAreInsideTheGraph()
    {
        await CreateChart();
        await Awaitable.NextFrameAsync();   // the labels placed by the last refresh are laid out
        var graph = Bounds(AffectTab.ChartPath);
        // Labels are snapped to whole pixels.
        Rect Of(string name) => Bounds(AffectTab.ChartPath + "/" + name);
        var nowX = graph.xMin + graph.width * 2 / 3;

        Assert.That(Of("Span").xMax, Is.EqualTo(nowX - 3).Within(0.5f), "left of the now line");
        Assert.That(Of("Now").xMin, Is.EqualTo(nowX + 3).Within(0.5f), "right of it");
        foreach (var name in new[] { "Tick0", "Tick1", "Tick2", "M", "C", "Span", "Now" })
        {
            Assert.That(Of(name).yMin, Is.GreaterThanOrEqualTo(graph.yMin - 0.01f), name);
            Assert.That(Of(name).yMax, Is.LessThanOrEqualTo(graph.yMax + 0.01f), name);
        }
        Assert.That(Of("C").xMax, Is.EqualTo(graph.xMax - 3).Within(0.5f), "in the right corner");
    }

    [Test]
    public async Task Off_HidesDistance_SelectsAndDisablesPleasure_AndShowsOnlyTheValueOfC()
    {
        await CreateChart();
        Assert.That(Selected("Distance"), Is.True, "Distance at start");

        turns.EmotionalReaction = false;
        turns.Affect.Current = new Vector3(-0.42f, 0, 0);
        tab.Refresh();

        Assert.That(Shown(ChartChip("Distance")), Is.False);
        Assert.That(SettingsWindowView.Usable(ChartChip("Pleasure")), Is.False);
        Assert.That(Selected("Pleasure"), Is.True);
        Assert.That(ChartLabel("C"), Is.EqualTo("C −0.42"), "no prediction: the value now");
        Assert.That(ChartLabelShown("T"), Is.False);
        Assert.That(ChartLabelShown("M"), Is.False);
        Assert.That(Ticks(), Is.EqualTo(new[] { "-1", "0", "1" }));

        turns.EmotionalReaction = true;
        tab.Refresh();

        Assert.That(Shown(ChartChip("Distance")), Is.True);
        Assert.That(SettingsWindowView.Usable(ChartChip("Pleasure")), Is.True);
        Assert.That(Selected("Distance"), Is.True, "Off had forced Pleasure");
        Assert.That(ChartLabel("M"), Is.EqualTo("M 0.00"));
    }

    [Test]
    public async Task OnAgain_KeepsPleasure_IfItWasPickedBeforeOff()
    {
        await CreateChart();
        TestUtil.Send<ClickEvent>(ChartChip("Pleasure"));

        turns.EmotionalReaction = false;
        tab.Refresh();
        turns.EmotionalReaction = true;
        tab.Refresh();

        Assert.That(Selected("Pleasure"), Is.True);
        Assert.That(Selected("Distance"), Is.False);
    }

    [Test]
    public void TheChipsAndTheChart_HaveThePrototypesHints_OnAndOff()
    {
        CreateTab();

        Assert.That(HintOf(Chips + "Distance"), Is.EqualTo(Tooltip(Chips + "Distance")).And.StartWith("How far mood and current emotion"));
        Assert.That(HintOf(Chips + "Pleasure"), Is.EqualTo(Tooltip(Chips + "Pleasure")).And.Contains("mood"));
        Assert.That(HintOf(AffectTab.ChartPath), Is.EqualTo(Tooltip(AffectTab.ChartPath)).And.Contains("prediction"));

        turns.EmotionalReaction = false;
        tab.Refresh();

        Assert.That(HintOf(Chips + "Pleasure"), Is.EqualTo(Variant(Chips + "Pleasure", AffectTab.OffState)).And.Not.Contains("mood"));
        Assert.That(HintOf(AffectTab.ChartPath), Is.EqualTo(Variant(AffectTab.ChartPath, AffectTab.OffState)).And.Not.Contains("prediction"));
    }

    [Test]
    public async Task TheLines_OfTemperamentMoodAndCurrentEmotion_AreOnePixelApartInWidth_InThePastAndInThePrediction()
    {
        await CreateChart();
        turns.Impulse(Sadness, 1, "test");
        TestUtil.Send<ClickEvent>(ChartChip("Pleasure"));   // draws T too
        tab.Refresh();

        var lines = Chart.Lines.Where(l => l.Width > 0.9f && l.Color.a > 0.7f).ToList();
        float Of(Color color, bool dashed) => lines.Where(l => l.Color == color && (l.Dash > 0) == dashed).Select(l => l.Width).Distinct().Single();
        Assert.That(new[] { Of(PadCube.TemperamentColor, false), Of(PadCube.MoodColor, false), Of(PadCube.CurrentColor, false) }, Is.EqualTo(new[] { 3f, 2f, 1f }), "past: T = M + 1 = C + 2");
        Assert.That(new[] { Of(PadCube.TemperamentColor, true), Of(PadCube.MoodColor, true), Of(PadCube.CurrentColor, true) }, Is.EqualTo(new[] { 3f, 2f, 1f }), "prediction: the same widths, dashed");
    }
}
