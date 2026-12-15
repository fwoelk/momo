using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>A pipe table in a markdown workspace item shows as a table with a header row, alignment, borders and wrapped cells (#335), tested through <see cref="WorkspaceItem"/>.</summary>
[TestFixture]
public class MarkdownTableTests : MarkdownTestBase
{
    [Test]
    public async Task Table_HasAHeaderRowAndBodyRows_WithBorderedCells()
    {
        await Show("| Name | Qty |\n|---|---|\n| apple | 3 |\n| pear | 12 |");

        var table = Root().Q(className: MarkdownRenderer.TableClass);
        var rows = table.Children().ToList();
        Assert.That(rows.Select(r => r.Children().Cast<Label>().Select(c => c.text)),
            Is.EqualTo(new[] { new[] { "Name", "Qty" }, new[] { "apple", "3" }, new[] { "pear", "12" } }));
        var header = rows[0].Children().Cast<Label>().ToList();
        Assert.That(header.Select(c => c.resolvedStyle.unityFontStyleAndWeight), Has.All.EqualTo(FontStyle.Bold));
        Assert.That(header[0].resolvedStyle.backgroundColor, Is.EqualTo(new Color(223 / 255f, 226 / 255f, 232 / 255f)).Using(ColorComparer));
        var cell = rows[1].Children().First();
        Assert.That(cell.resolvedStyle.backgroundColor.a, Is.EqualTo(0f).Within(0.01f));
        Assert.That(cell.resolvedStyle.borderBottomWidth, Is.EqualTo(1f));
        Assert.That(cell.resolvedStyle.paddingTop, Is.EqualTo(4f));
        Assert.That(cell.resolvedStyle.paddingLeft, Is.EqualTo(6f));
        Assert.That(cell.resolvedStyle.fontSize, Is.EqualTo(12f));
    }

    [Test]
    public async Task Alignment_FromTheDelimiterRow_AppliesToHeaderAndBodyCells()
    {
        await Show("| a | b | c | d |\n|:--|:-:|--:|---|\n| 1 | 2 | 3 | 4 |");

        foreach (var row in Root().Q(className: MarkdownRenderer.TableClass).Children())
            Assert.That(row.Children().Select(c => c.style.unityTextAlign.value),
                Is.EqualTo(new[] { TextAnchor.UpperLeft, TextAnchor.UpperCenter, TextAnchor.UpperRight, TextAnchor.UpperLeft }));
    }

    [Test]
    public async Task RowWithFewerCellsThanTheHeader_GetsEmptyCells()
    {
        await Show("| a | b | c |\n|---|---|---|\n| 1 |\n| 1 | 2 | 3 |");

        var rows = Root().Q(className: MarkdownRenderer.TableClass).Children().ToList();
        Assert.That(rows[1].Children().Cast<Label>().Select(c => c.text), Is.EqualTo(new[] { "1", "", "" }));
        Assert.That(rows[1].Children().Select(c => c.resolvedStyle.width), Is.EqualTo(rows[2].Children().Select(c => c.resolvedStyle.width)));
    }

    [Test]
    public async Task Cell_WithInlineStyles_ShowsTheirRichTextTags()
    {
        await Show("| h |\n|---|\n| **bold** `code` |");

        var cell = (Label)Root().Q(className: MarkdownRenderer.TableClass).Children().Last().Children().Single();
        Assert.That(cell.text, Is.EqualTo("<b>bold</b> " + MarkdownRenderer.InlineCodeOpen + "code" + MarkdownRenderer.InlineCodeClose));
    }

    [Test]
    public async Task LongCell_WrapsWithinItsColumn_SoTheTableStaysInsideTheTextWidth()
    {
        await Show("| short | long |\n|---|---|\n| x | " + string.Join(" ", Enumerable.Repeat("wrapping words in a cell", 20)) + " |");

        var table = Root().Q(className: MarkdownRenderer.TableClass);
        var rows = table.Children().ToList();
        var cells = rows[1].Children().ToList();
        Assert.That(cells[1].resolvedStyle.width, Is.EqualTo(cells[0].resolvedStyle.width).Within(1f));
        Assert.That(cells[1].resolvedStyle.height, Is.GreaterThan(60f));
        Assert.That(table.resolvedStyle.width, Is.LessThanOrEqualTo(Root().resolvedStyle.width + 0.5f));
        Assert.That(rows[1].resolvedStyle.width, Is.LessThanOrEqualTo(table.resolvedStyle.width + 0.5f));
    }

    [Test]
    public async Task LongUnbrokenWord_DoesNotWidenTheTable()
    {
        await Show("| a | b |\n|---|---|\n| " + new string('x', 200) + " | y |");

        var table = Root().Q(className: MarkdownRenderer.TableClass);
        Assert.That(table.resolvedStyle.width, Is.LessThanOrEqualTo(Root().resolvedStyle.width + 0.5f));
    }

    [Test]
    public async Task Table_InAListAndInAQuote_IsBuiltThere()
    {
        await Show("- item\n\n  | a | b |\n  |---|---|\n  | 1 | 2 |\n\n> | q |\n> |---|\n> | 9 |");

        Assert.That(Root().Q(className: "md-li-body").Q(className: MarkdownRenderer.TableClass).Query<Label>(className: MarkdownRenderer.CellClass).ToList().Select(c => c.text), Is.EqualTo(new[] { "a", "b", "1", "2" }));
        Assert.That(Root().Q(className: "md-quote").Q(className: MarkdownRenderer.TableClass).Query<Label>(className: MarkdownRenderer.CellClass).ToList().Select(c => c.text), Is.EqualTo(new[] { "q", "9" }));
    }
}
