using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A markdown workspace item shows its text as formatted blocks in the content card (#332), tested through <see cref="WorkspaceItem"/>.</summary>
[TestFixture]
public class MarkdownNoteTests : MarkdownTestBase
{
    // inline code keeps its glyphs readable (#340): the tone is translucent, wherever the span stands
    [TestCase("`code` first", MarkdownRenderer.InlineCodeOpen + "code" + MarkdownRenderer.InlineCodeClose + " first")]
    [TestCase("- `code` first", MarkdownRenderer.InlineCodeOpen + "code" + MarkdownRenderer.InlineCodeClose + " first")]
    [TestCase("| a |\n|---|\n| `code` first |", MarkdownRenderer.InlineCodeOpen + "code" + MarkdownRenderer.InlineCodeClose + " first")]
    public async Task InlineCode_AtTheStart_HasATranslucentTone(string markdown, string expected)
    {
        await Show(markdown);

        var text = item.View.Find(WorkspaceItemView.MarkdownName).Query<Label>().ToList().Select(l => l.text);
        Assert.That(text, Does.Contain(expected));
        StringAssert.DoesNotContain("#DFE2E8", string.Concat(text));
    }

    // headings and paragraphs

    [Test]
    public async Task Heading_EachLevel_IsABoldBlockOfItsOwnSize()
    {
        await Show("# One\n\n## Two\n\n### Three\n\n#### Four");

        var blocks = Blocks();
        Assert.That(blocks.Select(b => b.text), Is.EqualTo(new[] { "One", "Two", "Three", "Four" }));
        Assert.That(blocks.Select(b => b.resolvedStyle.fontSize), Is.EqualTo(new[] { 20f, 17f, 15f, 13f }));
        Assert.That(blocks.Select(b => b.resolvedStyle.unityFontStyleAndWeight), Has.All.EqualTo(FontStyle.Bold));
    }

    [Test]
    public async Task Paragraphs_AreSeparateBlocks_AndASoftBreakIsASpace()
    {
        await Show("first line\nsecond line\n\nnext paragraph");

        Assert.That(Blocks().Select(b => b.text), Is.EqualTo(new[] { "first line second line", "next paragraph" }));
        Assert.That(Blocks().Select(b => b.resolvedStyle.fontSize), Has.All.EqualTo(13f));
    }

    // inline styles

    [TestCase("**bold**", "<b>bold</b>")]
    [TestCase("*italic*", "<i>italic</i>")]
    [TestCase("***both***", "<i><b>both</b></i>")]
    [TestCase("~~gone~~", "<s>gone</s>")]
    [TestCase("++new++", "<u>new</u>")]
    [TestCase("==key==", MarkdownRenderer.HighlightOpen + "key" + MarkdownRenderer.HighlightClose)]
    [TestCase("x^2^", "x<sup>2</sup>")]
    [TestCase("H~2~O", "H<sub>2</sub>O")]
    [TestCase("`code`", MarkdownRenderer.InlineCodeOpen + "code" + MarkdownRenderer.InlineCodeClose)]
    public async Task InlineStyle_BecomesItsRichTextTag(string markdown, string expected)
    {
        await Show(markdown);

        Assert.That(Blocks().Single().text, Is.EqualTo(expected));
    }

    [Test]
    public async Task LessThanInText_IsNotReadAsATag()
    {
        await Show("a <b> c");

        Assert.That(Blocks().Single().text, Does.Not.Contain("<b>"));
        Assert.That(Blocks().Single().text.Replace("\u200B", ""), Is.EqualTo("a <b> c"));
    }

    [Test]
    public async Task ImageAndRawHtml_ShowAsPlainText()
    {
        await Show("![a cat](cat.png)\n\n<div>raw</div>");

        Assert.That(Blocks().Select(b => b.text.Replace("\u200B", "")), Is.EqualTo(new[] { "a cat", "<div>raw</div>" }));
    }

    // content changes and fallbacks

    [Test]
    public async Task EmptyText_ShowsNoBlocks()
    {
        await Show("");

        Assert.That(Blocks(), Is.Empty);
    }

    [Test]
    public async Task Update_ReplacesTheBlocks()
    {
        await Show("# Old");

        item.SetContent("note.md", "new text");
        await Awaitable.NextFrameAsync();

        Assert.That(Blocks().Select(b => b.text), Is.EqualTo(new[] { "new text" }));
        Assert.That(item.View.Find(WorkspaceItemView.ContentName).Query(WorkspaceItemView.MarkdownName).ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task CodeItem_KeepsItsRawTextLabel()
    {
        item = WorkspaceItem.Spawn("a.py", "# not a heading", Vector3.zero, Quaternion.identity, "CODE");
        await TestUtil.WaitUntil(() => item.View.Ready);
        await Awaitable.NextFrameAsync();

        var body = (Label)item.View.Find(WorkspaceItemView.BodyName);
        Assert.That(item.View.Find(WorkspaceItemView.MarkdownName), Is.Null);
        Assert.That(body.text, Is.EqualTo("# not a heading"));
        Assert.That(body.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
    }

    // lists, task lists, quotes and rules (#333)

    [Test]
    public async Task BulletList_NestedList_IsIndentedBy16Px()
    {
        await Show("- one\n  - inner\n- two");

        var list = Root().Q(className: "md-list");
        var items = list.Children().ToList();
        Assert.That(items.Select(i => ItemText(i)), Is.EqualTo(new[] { "one", "two" }));
        Assert.That(items.Select(i => Marker(i).text), Is.EqualTo(new[] { "\u2022", "\u2022" }));
        var inner = items[0].Q(className: "md-list");
        Assert.That(ItemText(inner.Children().Single()), Is.EqualTo("inner"));
        Assert.That(inner.resolvedStyle.marginLeft, Is.EqualTo(16f));
    }

    [Test]
    public async Task NumberedList_StartsAtItsOwnNumber()
    {
        await Show("3. three\n4. four\n\n1) restart");

        var lists = Root().Query(className: "md-list").ToList();
        Assert.That(lists[0].Query<Label>(className: "md-marker").ToList().Select(m => m.text), Is.EqualTo(new[] { "3.", "4." }));
        Assert.That(lists[1].Query<Label>(className: "md-marker").ToList().Select(m => m.text), Is.EqualTo(new[] { "1." }));
    }

    [Test]
    public async Task TaskItems_ShowADrawnBox_TickedOrEmpty()
    {
        await Show("- [x] done\n- [ ] todo\n- plain");

        var items = Root().Q(className: "md-list").Children().ToList();
        Assert.That(items.Select(ItemText), Is.EqualTo(new[] { "done", "todo", "plain" }));
        var boxes = items.Select(i => i.Q(className: "md-task")).ToList();
        Assert.That(boxes[0].ClassListContains("md-task--done"), Is.True);
        Assert.That(boxes[1].ClassListContains("md-task--done"), Is.False);
        Assert.That(boxes[2], Is.Null);
        Assert.That(boxes[0].Q(className: MarkdownRenderer.TaskMarkClass).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(boxes[1].Q(className: MarkdownRenderer.TaskMarkClass).resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        Assert.That(boxes[0].resolvedStyle.width, Is.EqualTo(11f));
        Assert.That(boxes[0].resolvedStyle.height, Is.EqualTo(11f));
        Assert.That(items[0].Q<Label>(className: "md-marker"), Is.Null);
    }

    [Test]
    public async Task Quote_HasA3PxLeftBar_AndMutedText()
    {
        await Show("> quoted *text*\n>\n> second\n\nafter");

        var quote = Root().Q(className: "md-quote");
        Assert.That(quote.Children().Cast<Label>().Select(b => b.text), Is.EqualTo(new[] { "quoted <i>text</i>", "second" }));
        Assert.That(quote.resolvedStyle.borderLeftWidth, Is.EqualTo(3f));
        Assert.That(quote.resolvedStyle.borderLeftColor, Is.EqualTo(new Color(29 / 255f, 28 / 255f, 34 / 255f, 0.35f)).Using(ColorComparer));
        var after = (Label)Root().Children().Last();
        Assert.That(after.text, Is.EqualTo("after"));
        Assert.That(quote.Q<Label>().resolvedStyle.color, Is.Not.EqualTo(after.resolvedStyle.color));
    }

    [Test]
    public async Task Rule_IsOneLine_BetweenBlocks()
    {
        await Show("above\n\n---\n\nbelow");

        var children = Root().Children().ToList();
        Assert.That(children.Count, Is.EqualTo(3));
        Assert.That(children[1].ClassListContains("md-rule"), Is.True);
        Assert.That(children[1].resolvedStyle.height, Is.EqualTo(1f));
        Assert.That(children[1].childCount, Is.EqualTo(0));
    }

    // code blocks (#334, #344)

    [TestCase("```\nvar a = 1;\nb();\n```")]
    [TestCase("```csharp\nvar a = 1;\nb();\n```")]
    [TestCase("    var a = 1;\n    b();")]
    public async Task CodeBlock_WithOrWithoutLanguage_ShowsItsLinesInMonospace(string markdown)
    {
        await Show("before\n\n" + markdown + "\n\nafter");

        var children = Root().Children().Cast<Label>().ToList();
        Assert.That(children.Select(c => c.text), Is.EqualTo(new[] { "before", "var a = 1;\nb();", "after" }));
        var code = children[1];
        Assert.That(code.ClassListContains("md-code"), Is.True);
        Assert.That(code.enableRichText, Is.False);
        Assert.That(code.style.unityFontDefinition.value, Is.EqualTo(PanelFont.Mono));
        Assert.That(code.resolvedStyle.fontSize, Is.EqualTo(12f));
        Assert.That(code.resolvedStyle.backgroundColor, Is.EqualTo(new Color(223 / 255f, 226 / 255f, 232 / 255f)).Using(ColorComparer));
        Assert.That(code.resolvedStyle.borderTopLeftRadius, Is.EqualTo(6f));
        Assert.That(code.resolvedStyle.paddingLeft, Is.EqualTo(8f));
        Assert.That(code.resolvedStyle.marginTop, Is.EqualTo(children[2].resolvedStyle.marginTop));
    }

    [Test]
    public async Task CodeBlock_LongLine_WrapsAndKeepsIndentation()
    {
        await Show("```\n    " + new string('x', 400) + "\n```");

        var code = (Label)Root().Children().Single();
        Assert.That(code.resolvedStyle.whiteSpace, Is.EqualTo(WhiteSpace.PreWrap));
        Assert.That(code.text, Is.EqualTo("    " + new string('x', 400)));
        Assert.That(code.resolvedStyle.width, Is.LessThanOrEqualTo(Root().resolvedStyle.width + 0.5f));
    }

    [Test]
    public async Task CodeBlock_Empty_IsAnEmptyCard_AndMarkupIsNotReadOrEscaped()
    {
        await Show("```\n```\n\n```\n<b>x</b> &amp;\n```");

        var blocks = Blocks();
        Assert.That(blocks.Count, Is.EqualTo(2));
        Assert.That(blocks[0].text, Is.EqualTo(""));
        Assert.That(blocks[0].ClassListContains("md-code"), Is.True);
        Assert.That(blocks[1].enableRichText, Is.False);
        Assert.That(blocks[1].text, Is.EqualTo("<b>x</b> &amp;"));
        Assert.That(blocks[1].text, Does.Not.Contain("\u200B"));
    }

    [Test]
    public async Task CodeBlock_InAListAndInAQuote_IsBuiltThere()
    {
        await Show("- item\n\n  ```\n  code\n  ```\n\n> ```\n> quoted\n> ```");

        var inList = Body(Root().Q(className: "md-li")).Q<Label>(className: "md-code");
        Assert.That(inList.text, Is.EqualTo("code"));
        var inQuote = Root().Q(className: "md-quote").Q<Label>(className: "md-code");
        Assert.That(inQuote.text, Is.EqualTo("quoted"));
        Assert.That(inQuote.resolvedStyle.color, Is.EqualTo(new Color(29 / 255f, 28 / 255f, 34 / 255f)).Using(ColorComparer));
    }

    // the offset survives an update: ShowBody rebuilds the #Markdown container inside the Content scroll view (#310)
    [Test]
    public async Task Update_OfALongNoteScrolledDown_KeepsTheScrollOffset()
    {
        string Long(int lines) => string.Join("\n\n", Enumerable.Range(1, lines).Select(i => $"Paragraph {i}: long note content for scrolling"));
        await Show(Long(60));
        var scroll = (ScrollView)item.View.Find(WorkspaceItemView.ContentName);
        scroll.scrollOffset = new Vector2(0f, 120f);
        Assert.That(scroll.scrollOffset.y, Is.EqualTo(120f).Within(1f), "the item has to be able to scroll");

        item.SetContent("note.md", Long(61) + "\n\nappended");
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        Assert.That(scroll.scrollOffset.y, Is.EqualTo(120f).Within(1f));
    }

    static VisualElement Body(VisualElement listItem) => listItem.Q(className: "md-li-body");
    static Label Marker(VisualElement listItem) => listItem.Q<Label>(className: "md-marker");
    static string ItemText(VisualElement listItem) => ((Label)Body(listItem).Children().First()).text;
}
