using System;
using UnityEngine.UIElements;

/// <summary>
/// Owns the rendered markdown element of a text workspace item alongside its raw-text fallback (#332, #344): skips rebuilding when the
/// body and parent are unchanged, swaps the container on updates, and falls back to the raw label with a single warning when building throws.
/// </summary>
public class MarkdownNoteBody
{
    readonly Func<string, VisualElement> build;
    readonly Action<string> warn;
    string builtFrom;
    VisualElement shown;

    /// <summary>Creates a body controller using <see cref="MarkdownRenderer.Build"/> and <see cref="AppLog.Warn"/> unless overridden.</summary>
    public MarkdownNoteBody(Func<string, VisualElement> build = null, Action<string> warn = null)
    {
        this.build = build ?? MarkdownRenderer.Build;
        this.warn = warn ?? AppLog.Warn;
    }

    /// <summary>The rendered markdown container currently shown, or null when showing raw text.</summary>
    public VisualElement Shown => shown;

    /// <summary>
    /// Updates <paramref name="rawLabel"/> and its parent so they show <paramref name="body"/> as formatted markdown when
    /// <paramref name="asMarkdown"/> is true, or as raw text when false or when building fails. Calls <paramref name="wire"/> on a newly built container.
    /// </summary>
    public void Update(Label rawLabel, string body, bool asMarkdown, Action<VisualElement> wire = null)
    {
        if (rawLabel.text != body)
            rawLabel.text = body;
        var wanted = asMarkdown ? body : null;
        if (wanted == builtFrom && (shown == null || shown.parent == rawLabel.parent))
            return;
        builtFrom = wanted;
        shown?.RemoveFromHierarchy();
        shown = null;
        if (asMarkdown)
        {
            try
            {
                var built = build(body);
                wire?.Invoke(built);
                rawLabel.parent.Add(built);
                shown = built;
            }
            catch (Exception e)
            {
                warn("Markdown note shown as raw text: " + e.Message);
            }
        }
        rawLabel.style.display = shown != null ? DisplayStyle.None : DisplayStyle.Flex;
    }
}
