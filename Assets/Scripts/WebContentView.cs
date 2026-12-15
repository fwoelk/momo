using System.Threading.Tasks;
using UnityEngine;
using XRWebview;

/// <summary>
/// The content of a website item (#214): the xrwebview <see cref="BrowserPanel"/> fills the hole in the item's window
/// (<c>Assets/UI/WebsiteItem.uxml</c>, #283), the top bar shows Back, Forward, Reload and the page address, and the page title goes to the
/// item's <see cref="TitleBarView"/>. A hint covers the page
/// while the Remote Browser is not reachable. The item owns the pose: the WebPanel prefab sets the Panel's <c>hostOwnsPose</c> and hides its
/// own toolbar and status bar, so the Panel only follows the item's size.
/// </summary>
public sealed class WebContentView : MonoBehaviour
{
    /// <summary>The item type shown in the top bar of a website item: its manifest kind <c>web</c>, upper-cased by <see cref="WorkspaceSync"/>.</summary>
    public const string ItemType = "WEB";

    // Insets of the hole inside the window, in panel pixels: left, right and bottom as wide as the frame, top 38 (the top bar is above it).
    // The window card is only a frame (WebsiteItem.uxml): the page lies in a hole of the item's panel, so the order in which Unity draws the
    // transparent panel and the transparent Panel (by the distance of their centers, which flips with the viewing angle) does not matter.
    const float CardInsetX = WorkspaceItem.OuterCornerRadius, CardInsetBottom = WorkspaceItem.OuterCornerRadius, CardInsetTop = 38;
    const float PanelZ = -0.003f;   // meters in front of the window, toward the user
    /// <summary>The hint in Wi-Fi mode (ADR 0017): the Remote Browser needs the cable, so it cannot work there.</summary>
    public const string HintWifi = "Remote Browser not reachable\nneeds Cable mode";
    /// <summary>The hint in Cable mode: start-xr-claw-services.sh starts the Remote Browser only when asked (#251).</summary>
    public const string HintCable = "Remote Browser not running\nstart ./start-xr-claw-services.sh --remote-browser";

    WorkspaceItem item;
    WorkspaceItemView view;

    /// <summary>The Panel instance (prefab <c>WebPanel</c>, a variant of the package Panel without Toolbar and Status Bar).</summary>
    public BrowserPanel Panel { get; private set; }
    /// <summary>Whether the hint covers the page, which is the case while the Remote Browser is not reachable.</summary>
    public bool HintVisible => view.PageHint != null;
    /// <summary>The text of the hint.</summary>
    public string HintText => view.PageHint ?? "";

    /// <summary>The URL last passed to the Panel, which is not necessarily the page's current address after redirects and links.</summary>
    public string RequestedUrl { get; private set; }
    /// <summary>How often the view has asked the Panel to navigate; a manifest update with the same URL does not.</summary>
    public int NavigationsRequested { get; private set; }
    /// <summary>Whether the current page has reported its own title, which then stays in the title bar instead of the manifest title.</summary>
    public bool HasPageTitle { get; private set; }

    /// <summary>The Panel's size in meters: the hole of the window at its current size.</summary>
    public Vector2 PanelSizeMeters { get; private set; }

    /// <summary>
    /// Programmatic scroll driver for this website item (#310). Defaults to <see cref="Panel"/> (<c>de.haw-kiel.de.xrwebview</c> v0.4.0);
    /// injectable in tests.
    /// </summary>
    public IWebScrollDriver ScrollDriver { get; set; }

    /// <summary>Puts a Panel opened on <paramref name="url"/> into the hole of <paramref name="item"/>'s window.</summary>
    public static WebContentView Attach(WorkspaceItem item, string url)
    {
        var content = item.gameObject.AddComponent<WebContentView>();
        content.Build(item, url);
        return content;
    }

    void Build(WorkspaceItem owner, string url)
    {
        item = owner;
        view = item.View;
        view.BackClicked += item.GoBack;
        view.ForwardClicked += item.GoForward;
        view.ReloadClicked += item.ReloadPage;
        view.Title = url;

        var prefab = Resources.Load<GameObject>("WebPanel");
        var go = Instantiate(prefab, item.transform, false);
        go.name = "BrowserPanel";
        Panel = go.GetComponent<BrowserPanel>();
        ScrollDriver = new BrowserPanelScrollDriver(Panel);
        Panel.TitleChanged += OnPageTitle;
        Panel.UrlChanged += OnPageUrl;
        Panel.StateChanged += OnConnectionState;
        Panel.NavigationChanged += RefreshNavigation;

        // The item is at world scale 1, as the Panel is.
        var panelTransform = Panel.transform;
        panelTransform.localScale = Vector3.one;
        panelTransform.localRotation = Quaternion.identity;
        PlacePanel(false);

        gameObject.AddComponent<WindowRayPrecision>().Attach(ray => WindowRayPrecision.RayPointsAtWindow(ray.origin, ray.direction, item.transform, item.SizePixels));
        Resize(item.SizePixels);
        RefreshNavigation();
        Show(url);
    }

    /// <summary>Opens <paramref name="url"/> in the Panel and shows it in the top bar. The URL the Panel already shows is not opened again.</summary>
    public void Show(string url)
    {
        if (string.IsNullOrEmpty(url) || url == RequestedUrl)
            return;
        RequestedUrl = url;
        HasPageTitle = false;
        NavigationsRequested++;
        view.Title = url;
        Panel.Navigate(url);
    }

    /// <summary>Follows the item's window size: the Panel is the content card; the package renders its page at 1280 pixels per meter (ADR 0023).</summary>
    public void Resize(Vector2 windowPixels)
    {
        PanelSizeMeters = new Vector2(windowPixels.x - 2 * CardInsetX, windowPixels.y - CardInsetBottom - CardInsetTop) * UiKit.MetersPerPixel;
        if (Panel != null)
            Panel.SetSize(PanelSizeMeters);
    }

    /// <summary>Scrolls the website item via <see cref="ScrollDriver"/>; no-op if no driver is attached (#310).</summary>
    public void ScrollBy(string direction, float pages = 0.8f)
    {
        if (ScrollDriver == null)
            return;
        switch (direction)
        {
            case "down":
                if (pages > 0f)
                    ScrollDriver.ScrollByVisibleHeight(pages);
                break;
            case "up":
                if (pages > 0f)
                    ScrollDriver.ScrollByVisibleHeight(-pages);
                break;
            case "top":
                ScrollDriver.ScrollToTop();
                break;
            case "bottom":
                ScrollDriver.ScrollToBottom();
                break;
        }
    }

    /// <summary>Queries the website item's scroll state via <see cref="ScrollDriver"/>; returns null when unavailable (#310).</summary>
    public Task<WorkspaceScrollState?> GetScrollStateAsync(string itemId) =>
        ScrollDriver != null ? ScrollDriver.GetScrollStateAsync(itemId) : Task.FromResult<WorkspaceScrollState?>(null);

    /// <summary>The page reported its title: it goes to the item's title bar.</summary>
    public void OnPageTitle(string title)
    {
        if (string.IsNullOrEmpty(title))
            return;
        HasPageTitle = true;
        if (item.TitleBar != null)
            item.TitleBar.Title = title;
    }

    /// <summary>The page's address changed (a navigation or redirect): the top bar shows it.</summary>
    public void OnPageUrl(string url)
    {
        if (!string.IsNullOrEmpty(url))
            view.Title = url;
    }

    /// <summary>A lost connection covers the page with the hint, and moves the Panel behind the window; connecting again uncovers it.
    /// Only the Remote Browser reports Lost; the Headset Browser shows its own page error, so the hint stays on that opt-in path (#251).</summary>
    public void OnConnectionState(ConnectionState state)
    {
        var lost = state == ConnectionState.Lost;
        view.PageHint = lost ? (XrClawConfig.Current.ServiceHost != null ? HintWifi : HintCable) : null;
        PlacePanel(lost);
    }

    // The page lies in front of the window; while the hint covers it, behind the window. Always set from the constants, so it cannot drift.
    void PlacePanel(bool behindWindow) =>
        Panel.transform.localPosition = new Vector3(0, (CardInsetBottom - CardInsetTop) / 2f * UiKit.MetersPerPixel, behindWindow ? -PanelZ : PanelZ);

    void RefreshNavigation()
    {
        view.SetNavEnabled(WorkspaceItemView.BackName, Panel != null && Panel.CanGoBack);
        view.SetNavEnabled(WorkspaceItemView.ForwardName, Panel != null && Panel.CanGoForward);
    }

    sealed class BrowserPanelScrollDriver : IWebScrollDriver
    {
        readonly BrowserPanel panel;

        public BrowserPanelScrollDriver(BrowserPanel panel) => this.panel = panel;

        public void ScrollByVisibleHeight(float fraction)
        {
            if (panel != null)
                panel.ScrollByVisibleHeight(fraction);
        }

        public void ScrollToTop()
        {
            if (panel != null)
                panel.ScrollToTop();
        }

        public void ScrollToBottom()
        {
            if (panel != null)
                panel.ScrollToBottom();
        }

        public async Task<WorkspaceScrollState?> GetScrollStateAsync(string itemId)
        {
            if (panel == null)
                return null;
            var state = await panel.GetScrollStateAsync();
            if (!state.HasValue)
                return null;
            var s = state.Value;
            return new WorkspaceScrollState(itemId, s.Scrollable, s.AtTop, s.AtBottom, s.Progress, s.ScrollOffset, s.VisibleHeight, s.ContentHeight);
        }
    }
}
