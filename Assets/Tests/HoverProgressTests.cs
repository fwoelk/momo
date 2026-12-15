using NUnit.Framework;

/// <summary>The timing of the title bar's pill (#125, #276): it widens while the pointer is over the bar and lingers a moment after it left.</summary>
public class HoverProgressTests
{
    [Test]
    public void Enter_WidensTheProgressLinearly_InWidenSeconds()
    {
        var hover = new HoverProgress();
        hover.Enter();

        hover.Advance(HoverProgress.Widen / 2);
        Assert.That(hover.Progress, Is.EqualTo(0.5f).Within(1e-4f));

        hover.Advance(HoverProgress.Widen);
        Assert.That(hover.Progress, Is.EqualTo(1));
    }

    [Test]
    public void AfterExit_TheBarStaysHoveredForLingerSeconds_AndCollapsesThen()
    {
        var hover = new HoverProgress();
        hover.Enter();
        hover.Advance(HoverProgress.Widen);

        hover.Exit();
        hover.Advance(0.2f);
        Assert.That(hover.Hovered, Is.True, "still shown shortly after the pointer left");

        hover.Enter();
        hover.Advance(0.2f);
        Assert.That(hover.Hovered, Is.True, "back before it collapsed");

        hover.Exit();
        hover.Advance(0.2f);
        hover.Advance(0.2f);
        Assert.That(hover.Hovered, Is.False);
        hover.Advance(HoverProgress.Widen);
        Assert.That(hover.Progress, Is.EqualTo(0));
    }

    [Test]
    public void ProgressChanged_ReportsEveryChange()
    {
        var hover = new HoverProgress();
        var seen = new System.Collections.Generic.List<float>();
        hover.ProgressChanged = seen.Add;

        hover.Advance(0.1f);
        Assert.That(seen, Is.Empty, "nothing changed");
        hover.Enter();
        hover.Advance(HoverProgress.Widen);

        Assert.That(seen, Is.EqualTo(new[] { 1f }));
    }

    [Test]
    public void Disabling_CollapsesAtOnce_ForADeactivatedBarGetsNoExitEvent()
    {
        var hover = new HoverProgress();
        hover.Enter();
        hover.Advance(HoverProgress.Widen);

        hover.Reset();

        Assert.That(hover.Progress, Is.EqualTo(0));
        Assert.That(hover.Hovered, Is.False);
    }
}
