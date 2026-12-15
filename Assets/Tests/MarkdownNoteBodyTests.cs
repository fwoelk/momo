using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;

/// <summary>The caching, rebuild, raw-text fallback and warning decisions of a markdown note's body (#344), tested without a UI Toolkit panel.</summary>
[TestFixture]
public class MarkdownNoteBodyTests
{
    VisualElement container;
    Label rawLabel;
    List<string> warnings;
    int builds;

    [SetUp]
    public void SetUp()
    {
        container = new VisualElement();
        rawLabel = new Label();
        container.Add(rawLabel);
        warnings = new List<string>();
        builds = 0;
    }

    // markdown build and caching

    [Test]
    public void Markdown_BuildsAndAddsContainer_AndHidesRawLabel()
    {
        var wired = false;
        var body = new MarkdownNoteBody(
            md => { builds++; return new VisualElement { name = WorkspaceItemView.MarkdownName }; },
            warnings.Add);

        body.Update(rawLabel, "# Title", asMarkdown: true, _ => wired = true);

        Assert.That(builds, Is.EqualTo(1));
        Assert.That(wired, Is.True);
        Assert.That(body.Shown, Is.Not.Null);
        Assert.That(body.Shown.parent, Is.SameAs(container));
        Assert.That(rawLabel.text, Is.EqualTo("# Title"));
        Assert.That(rawLabel.style.display.value, Is.EqualTo(DisplayStyle.None));
        Assert.That(warnings, Is.Empty);
    }

    [Test]
    public void SameMarkdownInSameParent_DoesNotRebuild()
    {
        var body = new MarkdownNoteBody(
            _ => { builds++; return new VisualElement(); },
            warnings.Add);

        body.Update(rawLabel, "# Title", asMarkdown: true);
        var first = body.Shown;
        body.Update(rawLabel, "# Title", asMarkdown: true);

        Assert.That(builds, Is.EqualTo(1));
        Assert.That(body.Shown, Is.SameAs(first));
    }

    [Test]
    public void ChangedMarkdown_ReplacesPreviousContainer()
    {
        var body = new MarkdownNoteBody(
            md => { builds++; return new VisualElement { name = md }; },
            warnings.Add);

        body.Update(rawLabel, "first", asMarkdown: true);
        var first = body.Shown;
        body.Update(rawLabel, "second", asMarkdown: true);

        Assert.That(builds, Is.EqualTo(2));
        Assert.That(first.parent, Is.Null);
        Assert.That(body.Shown.name, Is.EqualTo("second"));
        Assert.That(body.Shown.parent, Is.SameAs(container));
    }

    [Test]
    public void PlainText_RemovesMarkdownContainer_AndShowsRawLabel()
    {
        var body = new MarkdownNoteBody(
            _ => { builds++; return new VisualElement(); },
            warnings.Add);

        body.Update(rawLabel, "# Title", asMarkdown: true);
        body.Update(rawLabel, "# Title", asMarkdown: false);

        Assert.That(body.Shown, Is.Null);
        Assert.That(container.childCount, Is.EqualTo(1));
        Assert.That(rawLabel.style.display.value, Is.EqualTo(DisplayStyle.Flex));
    }

    [Test]
    public void NewParent_RebuildsEvenWhenBodyIsUnchanged()
    {
        var body = new MarkdownNoteBody(
            _ => { builds++; return new VisualElement(); },
            warnings.Add);

        body.Update(rawLabel, "# Title", asMarkdown: true);
        var nextContainer = new VisualElement();
        var nextLabel = new Label();
        nextContainer.Add(nextLabel);

        body.Update(nextLabel, "# Title", asMarkdown: true);

        Assert.That(builds, Is.EqualTo(2));
        Assert.That(body.Shown.parent, Is.SameAs(nextContainer));
    }

    // fallback on build failure

    [Test]
    public void BuildThatThrows_ShowsRawTextAndWarnsOnce()
    {
        var body = new MarkdownNoteBody(
            _ => { builds++; throw new InvalidOperationException("boom"); },
            warnings.Add);

        body.Update(rawLabel, "# Title", asMarkdown: true);
        body.Update(rawLabel, "# Title", asMarkdown: true);

        Assert.That(builds, Is.EqualTo(1));
        Assert.That(body.Shown, Is.Null);
        Assert.That(rawLabel.text, Is.EqualTo("# Title"));
        Assert.That(rawLabel.style.display.value, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(warnings, Has.Count.EqualTo(1));
        StringAssert.Contains("raw text", warnings[0]);
        StringAssert.Contains("boom", warnings[0]);
    }
}
