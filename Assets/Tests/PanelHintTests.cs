using NUnit.Framework;
using UnityEngine.UIElements;

/// <summary>
/// The hint of a UI Toolkit panel (#276): its text is the element's tooltip in the UXML, or, for a state, the text of the hidden
/// label named "element.state" below the element.
/// </summary>
public class PanelHintTests
{
    VisualElement root, button;
    PanelHint hints;
    string state;

    [SetUp]
    public void SetUp()
    {
        root = new VisualElement();
        var area = new VisualElement { name = "Area" };
        button = new VisualElement { name = "Mic", tooltip = "Listening." };
        button.Add(Variant("Mic.muted", "Muted.", false));
        button.Add(Variant("Mic.busy", "Busy:", true));
        area.Add(button);
        root.Add(area);
        root.Add(new Label { name = PanelHint.HintName });
        state = null;
        hints = new PanelHint(root, area) { StateOf = _ => state };
    }

    static Label Variant(string name, string text, bool prefix)
    {
        var label = new Label(text) { name = name };
        label.AddToClassList(PanelHint.VariantClass);
        if (prefix)
            label.AddToClassList(PanelHint.PrefixClass);
        return label;
    }

    [Test]
    public void WithoutAState_TheHintIsTheTooltip()
    {
        hints.Show(button);

        Assert.That(hints.Text, Is.EqualTo("Listening."));
    }

    [Test]
    public void AState_ShowsTheTextOfItsVariantLabel()
    {
        state = "muted";

        hints.Show(button);

        Assert.That(hints.Text, Is.EqualTo("Muted."));
    }

    [Test]
    public void APrefixVariant_StandsInFrontOfTheTooltip()
    {
        state = "busy";

        hints.Show(button);

        Assert.That(hints.Text, Is.EqualTo("Busy: Listening."));
    }

    [Test]
    public void AStateWithoutAVariant_FallsBackToTheTooltip()
    {
        state = "unknown";

        hints.Show(button);

        Assert.That(hints.Text, Is.EqualTo("Listening."));
    }

    [Test]
    public void Hide_HidesTheHintOfTheElementShown_AndNoOther()
    {
        hints.Show(button);

        hints.Hide(new VisualElement());
        Assert.That(hints.Text, Is.Not.Null, "another element's exit does not hide it");

        hints.Hide(button);
        Assert.That(hints.Text, Is.Null);
    }
}
