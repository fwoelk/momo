using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Vertical scroll state of a scrollable workspace item, returned to the gateway plugin for
/// <c>get_workspace_item_scroll</c> (#310, ADR 0021).
/// </summary>
public readonly struct WorkspaceScrollState
{
    const float EdgeTolerance = 1f;

    public string Id { get; }
    public bool Scrollable { get; }
    public bool AtTop { get; }
    public bool AtBottom { get; }
    public float Progress { get; }
    public float ScrollOffset { get; }
    public float ViewportHeight { get; }
    public float ContentHeight { get; }

    public WorkspaceScrollState(
        string id,
        bool scrollable,
        bool atTop,
        bool atBottom,
        float progress,
        float scrollOffset,
        float viewportHeight,
        float contentHeight)
    {
        Id = id ?? "";
        Scrollable = scrollable;
        AtTop = atTop;
        AtBottom = atBottom;
        Progress = progress;
        ScrollOffset = scrollOffset;
        ViewportHeight = viewportHeight;
        ContentHeight = contentHeight;
    }

    /// <summary>Computes normalized scroll flags and progress (0..1) from vertical offset and layout heights (1 px edge tolerance).</summary>
    public static WorkspaceScrollState FromMetrics(string id, float scrollOffset, float viewportHeight, float contentHeight)
    {
        var safeViewport = float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) ? 0f : Mathf.Max(0f, viewportHeight);
        var safeContent = float.IsNaN(contentHeight) || float.IsInfinity(contentHeight) ? 0f : Mathf.Max(0f, contentHeight);
        var safeOffset = float.IsNaN(scrollOffset) || float.IsInfinity(scrollOffset) ? 0f : scrollOffset;
        var maxScroll = Mathf.Max(0f, safeContent - safeViewport);
        var scrollable = maxScroll > EdgeTolerance;
        var clamped = scrollable ? Mathf.Clamp(safeOffset, 0f, maxScroll) : 0f;
        var atTop = !scrollable || clamped <= EdgeTolerance;
        var atBottom = !scrollable || clamped >= maxScroll - EdgeTolerance;
        var progress = scrollable ? Mathf.Clamp01(clamped / maxScroll) : 0f;
        return new WorkspaceScrollState(id, scrollable, atTop, atBottom, progress, clamped, safeViewport, safeContent);
    }

    /// <summary>Serializes the scroll state to the JSON object expected by <c>POST /xrclaw/workspace/scroll/&lt;toolCallId&gt;</c>.</summary>
    public JObject ToJson() => new JObject
    {
        ["id"] = Id,
        ["scrollable"] = Scrollable,
        ["atTop"] = AtTop,
        ["atBottom"] = AtBottom,
        ["progress"] = Progress,
        ["scrollOffset"] = ScrollOffset,
        ["viewportHeight"] = ViewportHeight,
        ["contentHeight"] = ContentHeight,
    };
}

/// <summary>
/// Programmatic scrolling seam for <see cref="WebContentView"/>, matching the settled <c>BrowserPanel</c> v0.4.0 API
/// in <c>ai/xrwebview#57</c> (<c>ScrollByVisibleHeight</c>, <c>ScrollToTop</c>, <c>ScrollToBottom</c>, <c>GetScrollStateAsync</c>).
/// </summary>
public interface IWebScrollDriver
{
    void ScrollByVisibleHeight(float fraction);
    void ScrollToTop();
    void ScrollToBottom();
    Task<WorkspaceScrollState?> GetScrollStateAsync(string itemId);
}
