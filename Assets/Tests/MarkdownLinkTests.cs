using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

/// <summary>Links, bare addresses, images and raw HTML in a markdown workspace item (#336), tested through <see cref="WorkspaceItem"/>.</summary>
[TestFixture]
public class MarkdownLinkTests : MarkdownTestBase
{
    [Test]
    public async Task Link_ShowsItsTextAsABlueUnderlinedLinkTagWithTheUrl()
    {
        await Show("see [the docs](https://example.com/a?b=1) now");

        Assert.That(Blocks().Single().text, Is.EqualTo("see " + MarkdownRenderer.LinkOpen + "https://example.com/a?b=1\">the docs" + MarkdownRenderer.LinkClose + " now"));
    }

    [Test]
    public async Task BareAddress_IsALink()
    {
        await Show("go to https://example.com/x today");

        Assert.That(Blocks().Single().text, Is.EqualTo("go to " + MarkdownRenderer.LinkOpen + "https://example.com/x\">https://example.com/x" + MarkdownRenderer.LinkClose + " today"));
    }

    [Test]
    public async Task LinkInATableCellAListAndAQuote_IsALink()
    {
        await Show("| h |\n|---|\n| [t](https://a.b) |\n\n- [l](https://c.d)\n\n> [q](https://e.f)");

        var texts = Root().Query<Label>().ToList().Select(l => l.text).Where(t => t.Contains("<link=")).ToList();
        Assert.That(texts, Is.EqualTo(new[]
        {
            MarkdownRenderer.LinkOpen + "https://a.b\">t" + MarkdownRenderer.LinkClose, MarkdownRenderer.LinkOpen + "https://c.d\">l" + MarkdownRenderer.LinkClose, MarkdownRenderer.LinkOpen + "https://e.f\">q" + MarkdownRenderer.LinkClose,
        }));
    }

    [Test]
    public async Task Image_ShowsItsAltText()
    {
        await Show("a ![a cat](cat.png) here");

        Assert.That(Blocks().Single().text, Is.EqualTo("a a cat here"));
    }

    [Test]
    public async Task RawHtml_BlockAndInline_ShowsAsPlainText()
    {
        await Show("<div>block</div>\n\nsome <b>inline</b> html");

        Assert.That(Blocks().Select(b => b.text.Replace("​", "")), Is.EqualTo(new[] { "<div>block</div>", "some <b>inline</b> html" }));
    }

    [Test]
    public async Task LinkWithATextOrUrlOver256Characters_ShowsPlainText()
    {
        var longText = new string('t', 257);
        var longUrl = "https://example.com/" + new string('u', 240);
        await Show("[" + longText + "](https://a.b)\n\n[short](" + longUrl + ")");

        Assert.That(Blocks().Select(b => b.text), Is.EqualTo(new[] { longText, "short" }));
    }

    [Test]
    public async Task LinkWhoseVisibleTextFitsTheCap_StaysALink_EvenWithFormattingTags()
    {
        var text = new string('t', 250);
        await Show("[**" + text + "**](https://a.b)");

        Assert.That(Blocks().Single().text, Is.EqualTo(MarkdownRenderer.LinkOpen + "https://a.b\"><b>" + text + "</b>" + MarkdownRenderer.LinkClose));
    }

    [Test]
    public async Task LinkWithInlineHtmlExceedingTheCap_ShowsPlainText()
    {
        var tag = "<span class=\"wide\">"; // 19 characters
        var text = new string('t', 240);    // 240 + 19 = 259 > 256
        await Show("[" + tag + text + "](https://a.b)");

        Assert.That(Blocks().Single().text, Does.Not.Contain("<link="));
        Assert.That(Blocks().Single().text.Replace("\u200B", ""), Is.EqualTo(tag + text));
    }

    [Test]
    public async Task PointingAtALink_ShowsItsUrlInTheHint_AndLeavingHidesIt()
    {
        await Show("[the docs](https://example.com/a)");
        var label = Blocks().Single();

        Send(label, PointerOverLinkTagEvent.GetPooled(null, "https://example.com/a", "the docs"));
        Assert.That(item.View.Hint, Is.EqualTo("https://example.com/a"));
        Assert.That(item.View.Find(PanelHint.HintName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

        Send(label, PointerOutLinkTagEvent.GetPooled(null, "https://example.com/a"));
        Assert.That(item.View.Hint, Is.Null);
        Assert.That(item.View.Find(PanelHint.HintName).resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
    }

    [Test]
    public async Task ClickingAnHttpsLink_RaisesLinkClickedWithItsUrl()
    {
        await Show("[the docs](https://example.com/a)");
        var clicked = new System.Collections.Generic.List<string>();
        item.LinkClicked += (_, url) => clicked.Add(url);

        Send(Blocks().Single(), PointerDownLinkTagEvent.GetPooled(null, "https://example.com/a", "the docs"));

        Assert.That(clicked, Is.EqualTo(new[] { "https://example.com/a" }));
    }

    [Test]
    public async Task ClickingAMailtoLink_DoesNothing_AndTheHintStillShowsItsUrlOnHover()
    {
        await Show("[mail me](mailto:a@b.c)");
        var label = Blocks().Single();
        var clicked = 0;
        item.LinkClicked += (_, _) => clicked++;

        Send(label, PointerDownLinkTagEvent.GetPooled(null, "mailto:a@b.c", "mail me"));
        Send(label, PointerOverLinkTagEvent.GetPooled(null, "mailto:a@b.c", "mail me"));

        Assert.That(clicked, Is.Zero);
        Assert.That(item.View.Hint, Is.EqualTo("mailto:a@b.c"));
    }

    static void Send(VisualElement target, EventBase e)
    {
        using (e)
        {
            e.target = target;
            target.SendEvent(e);
        }
    }
}
