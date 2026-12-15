using System;
using System.Linq;
using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

/// <summary>
/// Builds the formatted blocks of a markdown note as UI Toolkit elements (#332, ADR 0027, #226). Markdig parses with an explicit pipeline
/// (pipe tables, task lists, all emphasis extras, autolinks; not <c>UseAdvancedExtensions</c>); each block of the syntax tree becomes
/// one element in the returned container, styled by the <c>md-*</c> classes of <c>WorkspaceItem.uss</c>. It uses nothing that only the
/// headset has.
/// <para>A paragraph or heading is one rich-text <see cref="Label"/>: bold, italic, strikethrough, underline (inserted), highlight, superscript,
/// subscript and inline code map to rich-text tags (<see cref="InlineText"/>). A block kind that has no builder shows its raw text as a
/// paragraph (<see cref="BuildBlock"/>). A link is a colored, underlined run whose hover and click report the URL (<see cref="WireLinks"/>). An image shows its alt text and raw HTML shows as plain text, so neither throws. A pipe table (#335) is rows of cell labels of equal width that wrap their text (<see cref="BuildTable"/>).</para>
/// </summary>
public static class MarkdownRenderer
{
    public const string BlockClass = "md-block", ParagraphClass = "md-p", HeadingClassPrefix = "md-h",
        RuleClass = "md-rule", QuoteClass = "md-quote", ListClass = "md-list", ListItemClass = "md-li", ListItemBodyClass = "md-li-body", MarkerClass = "md-marker", CodeClass = "md-code", TaskClass = "md-task", TaskDoneClass = "md-task--done", TaskMarkClass = "md-task__mark",
        TableClass = "md-table", TableRowClass = "md-tr", TableHeaderClass = "md-tr--header", CellClass = "md-td";
    /// <summary>The monospace font asset (JetBrains Mono, font file in <c>Assets/Resources/Fonts</c>, font asset in <c>Assets/Resources/Fonts &amp; Materials</c>, which is the UI Toolkit text settings' font path) for inline code.</summary>
    public const string MonoFont = "JetBrainsMono-Regular SDF";
    /// <summary>The class of a label that holds at least one link; <see cref="WireLinks"/> listens on these.</summary>
    public const string LinkLabelClass = "md-has-link";
    /// <summary>The text of a <c>&lt;link&gt;</c> tag and its ID are capped at 256 characters by the text engine; a link beyond it shows as plain text.</summary>
    const int LinkCap = 256;
    /// <summary>
    /// The rich-text colours for links, highlights and inline code. Inline code is translucent black because the text engine draws a
    /// <c>&lt;mark&gt;</c> over the glyphs of a second font asset (#340), so an opaque tone hides them on the headset; 8% black on the card gives about rgb(223, 226, 232).
    /// </summary>
    public const string LinkColor = "#285AC8", MarkColor = "#FFE27899", CodeColor = "#00000014";
    /// <summary>The rich-text open and close tags for highlights (<c>==</c>), inline code, and links (#344).</summary>
    public const string HighlightOpen = "<mark=" + MarkColor + ">", HighlightClose = "</mark>",
        InlineCodeOpen = "<font=\"" + MonoFont + "\"><mark=" + CodeColor + ">", InlineCodeClose = "</mark></font>",
        LinkOpen = "<color=" + LinkColor + "><u><link=\"", LinkClose = "</link></u></color>";
    const char ZeroWidthSpace = '​';

    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseEmphasisExtras().UseAutoLinks().Build();

    /// <summary>The blocks of <paramref name="markdown"/>, one element each, in a container that is empty for empty text. Throws when parsing or building fails.</summary>
    public static VisualElement Build(string markdown)
    {
        var container = new VisualElement { name = WorkspaceItemView.MarkdownName };
        foreach (var block in Markdown.Parse(markdown ?? "", Pipeline))
            BuildBlock(block, container);
        return container;
    }

    /// <summary>The one place that maps a block kind to elements, added to <paramref name="parent"/>; a new block kind gets its case here.</summary>
    static void BuildBlock(Block block, VisualElement parent)
    {
        switch (block)
        {
            case HeadingBlock heading:
                parent.Add(TextBlock(InlineText(heading.Inline), HeadingClassPrefix + Math.Min(Math.Max(heading.Level, 1), 4)));
                break;
            case ParagraphBlock paragraph:
                parent.Add(TextBlock(InlineText(paragraph.Inline), ParagraphClass));
                break;
            case ThematicBreakBlock:
                var rule = Block(RuleClass);
                rule.pickingMode = PickingMode.Ignore;
                parent.Add(rule);
                break;
            case QuoteBlock quote:
                var bar = Block(QuoteClass);
                foreach (var child in quote)
                    BuildBlock(child, bar);
                parent.Add(bar);
                break;
            case CodeBlock code:   // fenced (a language after the fence is ignored) and indented
                parent.Add(CodeBlockElement(code.Lines.ToString()));
                break;
            case Table table:
                parent.Add(BuildTable(table));
                break;
            case ListBlock list:
                parent.Add(BuildList(list));
                break;
            case ContainerBlock container:
                foreach (var child in container)
                    BuildBlock(child, parent);
                break;
            case LeafBlock leaf:
                parent.Add(TextBlock(Escape(leaf.Lines.ToString()), ParagraphClass));
                break;
        }
    }

    /// <summary>A list (#333): one row per item, a marker (bullet or number) at the left and the item's blocks (paragraphs, nested lists) beside it.</summary>
    static VisualElement BuildList(ListBlock list)
    {
        var element = Block(ListClass);
        int number = list.IsOrdered && int.TryParse(list.OrderedStart, out var start) ? start : 1;
        foreach (var child in list)
        {
            var row = new VisualElement();
            row.AddToClassList(ListItemClass);
            var blocks = (ContainerBlock)child;
            var task = blocks.FirstOrDefault() is ParagraphBlock { Inline: { FirstChild: TaskList taskItem } } ? taskItem : null;
            if (task != null)
            {
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.AddToClassList(TaskClass);
                box.EnableInClassList(TaskDoneClass, task.Checked);
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList(TaskMarkClass);
                box.Add(mark);
                row.Add(box);
            }
            else
            {
                var marker = new Label(list.IsOrdered ? number + "." : "\u2022") { pickingMode = PickingMode.Ignore };
                marker.AddToClassList(MarkerClass);
                row.Add(marker);
            }
            number++;
            var body = new VisualElement();
            body.AddToClassList(ListItemBodyClass);
            foreach (var block in blocks)
                BuildBlock(block, body);
            if (task != null && body.childCount > 0 && body[0] is Label first)
                first.text = first.text.TrimStart();
            row.Add(body);
            element.Add(row);
        }
        return element;
    }

    /// <summary>A pipe table (#335): a column of rows, each a row of cell labels that share the width equally and wrap their text, so the table is never wider than the text width.</summary>
    static VisualElement BuildTable(Table table)
    {
        var element = Block(TableClass);
        foreach (var child in table)
        {
            var row = new VisualElement();
            row.AddToClassList(TableRowClass);
            var tableRow = (TableRow)child;
            row.EnableInClassList(TableHeaderClass, tableRow.IsHeader);
            for (int column = 0; column < tableRow.Count; column++)
            {
                var cell = (TableCell)tableRow[column];
                var label = new Label(CellText(cell)) { enableRichText = true, pickingMode = PickingMode.Ignore };
                MarkLinks(label);
                label.AddToClassList(CellClass);
                label.style.unityTextAlign = CellAlignment(table, column);
                row.Add(label);
            }
            element.Add(row);
        }
        return element;
    }

    /// <summary>The text anchor of a column from the delimiter row (<c>:--</c> left, <c>:-:</c> center, <c>--:</c> right; none is left).</summary>
    static TextAnchor CellAlignment(Table table, int column)
    {
        var alignment = column >= 0 && column < table.ColumnDefinitions.Count ? table.ColumnDefinitions[column].Alignment : null;
        return alignment == TableColumnAlign.Center ? TextAnchor.UpperCenter : alignment == TableColumnAlign.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
    }

    // Pipe tables produce at most one ParagraphBlock per cell; any other leaf block falls back to escaped raw text rather than being dropped (#344).
    static string CellText(TableCell cell)
    {
        if (cell.Count == 1 && cell[0] is ParagraphBlock single)
            return InlineText(single.Inline);
        var text = new StringBuilder();
        foreach (var block in cell)
        {
            string part = block is ParagraphBlock paragraph ? InlineText(paragraph.Inline)
                : block is LeafBlock leaf ? Escape(leaf.Lines.ToString())
                : null;
            if (part == null)
                continue;
            if (text.Length > 0)
                text.Append('\n');
            text.Append(part);
        }
        return text.ToString();
    }

    static VisualElement Block(string styleClass)
    {
        var element = new VisualElement();
        element.AddToClassList(BlockClass);
        element.AddToClassList(styleClass);
        return element;
    }

    static Label CodeBlockElement(string text)
    {
        var label = new Label(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
        label.style.unityFontDefinition = PanelFont.Mono;
        label.AddToClassList(BlockClass);
        label.AddToClassList(CodeClass);
        return label;
    }

    static Label TextBlock(string richText, string styleClass)
    {
        var label = new Label(richText) { enableRichText = true, pickingMode = PickingMode.Ignore };
        MarkLinks(label);
        label.AddToClassList(BlockClass);
        label.AddToClassList(styleClass);
        return label;
    }

    // A label with a link takes the pointer, so that the text engine can tell which link it is over; the others stay transparent to it.
    static void MarkLinks(Label label)
    {
        if (!label.text.Contains("<link=\""))
            return;
        label.AddToClassList(LinkLabelClass);
        label.pickingMode = PickingMode.Position;
    }

    /// <summary>
    /// Calls <paramref name="over"/> with the label and the URL when the pointer is over a link in <paramref name="markdown"/> (a built note),
    /// <paramref name="out"/> when it leaves it, and <paramref name="click"/> with the URL when it is pressed. This is the one place that uses the experimental
    /// <c>PointerOverLinkTagEvent</c>, <c>PointerOutLinkTagEvent</c> and <c>PointerDownLinkTagEvent</c>, which the XRI pointer raises on the headset (#322).
    /// </summary>
    public static void WireLinks(VisualElement markdown, Action<Label, string> over, Action<Label> @out, Action<string> click)
    {
        foreach (var label in markdown.Query<Label>(className: LinkLabelClass).ToList())
        {
            label.RegisterCallback<PointerOverLinkTagEvent>(e => over(label, e.linkID));
            label.RegisterCallback<PointerOutLinkTagEvent>(e => @out(label));
            label.RegisterCallback<PointerDownLinkTagEvent>(e => click(e.linkID));
        }
    }

    /// <summary>
    /// Makes the task items of a note built by <see cref="Build"/> clickable (#342): a click on the box or on the first line of text of an item calls
    /// <paramref name="onToggle"/> with the item's zero-based index among the note's task items in document order (the number the gateway plugin counts
    /// by), the state the click asks for, and the box. Flipping the box is up to the caller, so that it can put it back. A click on a nested item or
    /// on anything else in the item's body is not a click on this item.
    /// </summary>
    public static void WireTasks(VisualElement markdown, Action<int, bool, VisualElement> onToggle)
    {
        var index = 0;
        foreach (var box in markdown.Query(className: TaskClass).ToList())
        {
            var taskIndex = index++;
            EventCallback<ClickEvent> click = e =>
            {
                e.StopPropagation();
                onToggle(taskIndex, !box.ClassListContains(TaskDoneClass), box);
            };
            var text = box.parent.Q(className: ListItemBodyClass)?.Children().OfType<Label>().FirstOrDefault();
            foreach (var target in new VisualElement[] { box, text })
            {
                if (target == null)
                    continue;
                target.pickingMode = PickingMode.Position;
                target.RegisterCallback(click);
            }
        }
    }

    /// <summary>
    /// <paramref name="markdown"/> with the <paramref name="index"/>th task item (counted like <see cref="WireTasks"/>) ticked or unticked, changing only the character
    /// between its brackets; the note itself when there is no such item (#342).
    /// </summary>
    public static string WithTask(string markdown, int index, bool isChecked)
    {
        var task = Markdown.Parse(markdown ?? "", Pipeline).Descendants<TaskList>().ElementAtOrDefault(index);
        if (task == null)
            return markdown;
        var box = task.Span.Start + 1;
        return markdown.Substring(0, box) + (isChecked ? "x" : " ") + markdown.Substring(box + 1);
    }

    /// <summary>The rich text of the inlines of a paragraph or heading.</summary>
    static string InlineText(ContainerInline inlines)
    {
        var text = new StringBuilder();
        if (inlines != null)
            foreach (var inline in inlines)
                AppendInline(inline, text);
        return text.ToString();
    }

    static void AppendInline(Inline inline, StringBuilder text)
    {
        switch (inline)
        {
            case LiteralInline literal:
                text.Append(Escape(literal.Content.ToString()));
                break;
            case TaskList:   // drawn as a box by BuildList
                break;
            case LineBreakInline lineBreak:
                text.Append(lineBreak.IsHard ? "\n" : " ");
                break;
            case CodeInline code:
                text.Append(InlineCodeOpen).Append(Escape(code.Content)).Append(InlineCodeClose);
                break;
            case EmphasisInline emphasis:
                var (open, close) = EmphasisTags(emphasis);
                text.Append(open);
                foreach (var child in emphasis)
                    AppendInline(child, text);
                text.Append(close);
                break;
            case AutolinkInline autolink:
                AppendLink(autolink.Url, Escape(autolink.Url), autolink.Url.Length, text);
                break;
            case LinkInline { IsImage: true } image:   // not drawn yet (#320): its alt text
                foreach (var child in image)
                    AppendInline(child, text);
                break;
            case LinkInline link:
                var inner = new StringBuilder();
                foreach (var child in link)
                    AppendInline(child, inner);
                AppendLink(link.Url, inner.ToString(), VisibleLength(link), text);
                break;
            case HtmlInline html:
                text.Append(Escape(html.Tag));
                break;
            case HtmlEntityInline entity:
                text.Append(Escape(entity.Transcoded.ToString()));
                break;
            case ContainerInline container:
                foreach (var child in container)
                    AppendInline(child, text);
                break;
        }
    }

    /// <summary>A link as blue underlined text in a link tag whose ID is the URL; plain text when the URL or the text is beyond the cap, or there is no URL.</summary>
    static void AppendLink(string url, string richText, int visibleLength, StringBuilder text)
    {
        if (string.IsNullOrEmpty(url) || url.Length > LinkCap || visibleLength > LinkCap)
            text.Append(richText);
        else
            text.Append(LinkOpen).Append(url.Replace("\"", "%22").Replace("<", "%3C")).Append("\">")
                .Append(richText).Append(LinkClose);
    }

    /// <summary>The number of characters a reader sees in <paramref name="inlines"/>, without the formatting tags.</summary>
    static int VisibleLength(ContainerInline inlines)
    {
        int length = 0;
        foreach (var inline in inlines)
            length += inline switch
            {
                LiteralInline literal => literal.Content.Length,
                CodeInline code => code.Content.Length,
                AutolinkInline autolink => autolink.Url.Length,
                HtmlInline html => html.Tag.Length,
                HtmlEntityInline entity => entity.Transcoded.Length,
                LineBreakInline => 1,
                TaskList => 0,
                ContainerInline container => VisibleLength(container),
                _ => 0,
            };
        return length;
    }

    static (string open, string close) EmphasisTags(EmphasisInline emphasis)
    {
        switch (emphasis.DelimiterChar)
        {
            case '*':
            case '_':
                return emphasis.DelimiterCount == 2 ? ("<b>", "</b>") : ("<i>", "</i>");
            case '~':
                return emphasis.DelimiterCount >= 2 ? ("<s>", "</s>") : ("<sub>", "</sub>");
            case '^':
                return ("<sup>", "</sup>");
            case '+':
                return ("<u>", "</u>");
            case '=':
                return (HighlightOpen, HighlightClose);
            default:
                return ("", "");
        }
    }

    /// <summary>Keeps note text from being read as a rich-text tag: a zero-width space after each <c>&lt;</c> ends the tag.</summary>
    static string Escape(string text) => text.Replace("<", "<" + ZeroWidthSpace);
}
