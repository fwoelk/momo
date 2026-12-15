using System.Linq;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using System.Threading.Tasks;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using XRWebview;

// A website Workspace item: the Panel inside the Look C frame (#214).
public class WebWorkspaceItemTests
{
    WorkspaceItem item;
    RemoteBrowserHost remoteBrowser;

    [OneTimeSetUp]
    public void StartRemoteBrowser() => remoteBrowser = RemoteBrowserHost.Start();

    [OneTimeTearDown]
    public void StopRemoteBrowser() => remoteBrowser?.Dispose();

    [SetUp]
    public void SetUp()
    {
        item = WorkspaceItem.Spawn("Fahrplan", "https://example.com/fahrplan", Vector3.zero, Quaternion.identity, "WEB");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(item.gameObject);
    }

    [Test]
    public void WebsiteItem_HostsAPanelInsteadOfTheScrollingBody()
    {
        Assert.That(item.Web, Is.Not.Null);
        Assert.That(item.Web.Panel, Is.Not.Null);
        Assert.That(item.View.Find(WorkspaceItemView.ContentName), Is.Null, "the website item's template has no scrolling body");
    }

    // #288: XRI warns when a collider is registered with two interactables; the grab interactable must not take the page's.
    [Test]
    public void Spawn_RegistersNoColliderWithTwoInteractables()
    {
        var warnings = new System.Collections.Generic.List<string>();
        void Collect(string message, string stack, LogType type)
        {
            if (message.Contains("already registered with another Interactable"))
                warnings.Add(message);
        }
        Application.logMessageReceived += Collect;
        WorkspaceItem second = null;
        try
        {
            second = WorkspaceItem.Spawn("Fahrplan", "https://example.com/fahrplan", Vector3.zero, Quaternion.identity, "WEB");
            Application.logMessageReceived -= Collect;

            Assert.That(warnings, Is.Empty);
            Assert.That(second.GrabInteractable.colliders, Is.EqualTo(new[] { second.HandleCollider }), "the grab interactable has the handle's collider only");
            var page = second.Web.Panel.GetComponentInChildren<PageInteractable>(true);
            Assert.That(page.interactionManager.TryGetInteractableForCollider(page.colliders[0], out var owner), Is.True);
            Assert.That(owner, Is.SameAs(page), "a ray at the page resolves to the page");
        }
        finally
        {
            Application.logMessageReceived -= Collect;
            if (second != null)
                Object.DestroyImmediate(second.gameObject);
        }
    }

    [Test]
    public void TextItem_HasNoPanel()
    {
        var text = WorkspaceItem.Spawn("Notes", "hello", Vector3.zero, Quaternion.identity, "MARKDOWN");
        try { Assert.That(text.Web, Is.Null); }
        finally { Object.DestroyImmediate(text.gameObject); }
    }

    [TestCase(WorkspaceItem.WindowSize.Small)]
    [TestCase(WorkspaceItem.WindowSize.Medium)]
    [TestCase(WorkspaceItem.WindowSize.Large)]
    public async Task PanelSize_IsTheContentCardInMeters_ForEveryWindowSize(WorkspaceItem.WindowSize size)
    {
        item.SetWindowSize(size);
        await Laid();

        var hole = Hole().size * UiKit.MetersPerPixel;
        Assert.That(item.Web.PanelSizeMeters.x, Is.EqualTo(hole.x).Within(1e-4f));
        Assert.That(item.Web.PanelSizeMeters.y, Is.EqualTo(hole.y).Within(1e-4f));
    }

    // Panel contract (#251, ADR 0023): the package prefab must not clamp the content card, and the Headset Browser is the default.
    [UnityTest]
    public IEnumerator Page_FillsTheContentCard_ForEveryWindowSize()
    {
        var document = item.Web.Panel.GetComponentInChildren<UIDocument>(true);
        // The document's world size is the page the Panel draws; the prefab's maxViewport is the only thing that can shrink it (ADR 0023).
        foreach (var size in new[] { WorkspaceItem.WindowSize.Small, WorkspaceItem.WindowSize.Medium, WorkspaceItem.WindowSize.Large })
        {
            item.SetWindowSize(size);
            yield return null;
            yield return null;   // ApplyLayout runs in the Panel's Update: the Viewport becomes the document's world size

            var page = new Vector2(document.worldSpaceSize.x, document.worldSpaceSize.y) / PanelGeometry.PixelsPerMeter;
            Assert.That(page.x, Is.EqualTo(item.Web.PanelSizeMeters.x).Within(1e-3f), $"{size}: page width");
            Assert.That(page.y, Is.EqualTo(item.Web.PanelSizeMeters.y).Within(1e-3f), $"{size}: page height");
        }
    }

    [Test]
    public void WebPanel_UsesTheHeadsetBrowserByDefault()
    {
        var panel = Resources.Load<GameObject>("WebPanel").GetComponent<BrowserPanel>();

        Assert.That(panel.RemoteBrowser, Is.False, "the default build runs the Headset Browser; cable debugging opts in (#251)");
    }

    [TestCase(WorkspaceItem.WindowSize.Small)]
    [TestCase(WorkspaceItem.WindowSize.Large)]
    public async Task Panel_StaysCenteredOnTheContentCard_AndAtWorldScaleOne_WhenResized(WorkspaceItem.WindowSize size)
    {
        item.SetWindowSize(size);
        await Laid();
        var panel = item.Web.Panel.transform;

        var holeCenter = item.transform.InverseTransformPoint(item.View.WorldPoint(Hole().center));
        Assert.That(panel.lossyScale.x, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(panel.localPosition.x, Is.EqualTo(holeCenter.x).Within(1e-3f));
        Assert.That(panel.localPosition.y, Is.EqualTo(holeCenter.y).Within(1e-3f));
        Assert.That(panel.localPosition.z, Is.LessThan(holeCenter.z), "in front of the window, toward the user");
    }

    [TestCase(WorkspaceItem.WindowSize.Small)]
    [TestCase(WorkspaceItem.WindowSize.Large)]
    public void PanelCollider_IsThin_SoTheRayReachesTheTopBarButtonsAboveIt(WorkspaceItem.WindowSize size)
    {
        item.SetWindowSize(size);
        var box = item.Web.Panel.GetComponentInChildren<BoxCollider>(true);

        var depthMeters = box.size.z * box.transform.lossyScale.z;

        Assert.That(depthMeters, Is.LessThan(0.005f), "a deep collider catches rays aimed at the buttons and bends them onto the Panel");
    }

    [UnityTest]
    public IEnumerator NavButton_IsReachedByARayFromTheUser_BeforeAnyCollider([Values("Back", "Forward", "Reload")] string buttonName)
    {
        for (var frame = 0; frame < 5; frame++) yield return null;
        var target = ButtonPosition(buttonName);
        var origin = target - item.transform.forward * 1.0f + Vector3.down * 0.15f;
        Physics.SyncTransforms();

        // The window's own panel collider is where the button is; any other collider in front would take the ray.
        var hits = Physics.RaycastAll(origin, target - origin, 2f).Where(h => h.collider.transform != item.View.transform).OrderBy(h => h.distance).ToList();
        var report = string.Join(", ", hits.Select(h => h.collider.name + "@" + h.distance.ToString("F3") + " (" + h.collider.GetType().Name + ")"));

        var box = item.Web.Panel.GetComponentInChildren<BoxCollider>(true);
        report += " | box bounds " + box.bounds + " | button " + target.ToString("F3");
        Assert.That(hits.Count(h => h.distance < (target - origin).magnitude - 0.002f), Is.Zero, "colliders in front of " + buttonName + ": " + report);
    }

    [UnityTest]
    public IEnumerator NavButton_IsTheTopGraphicUnderAPointerAtItsCenter([Values("Back", "Forward", "Reload")] string buttonName)
    {
        for (var frame = 0; frame < 3; frame++) yield return null;
        var button = item.View.Find(buttonName);

        var picked = item.View.Root.panel.Pick(button.parent.LocalToWorld(button.layout.center));

        Assert.That(picked, Is.Not.Null, "nothing under the pointer");
        Assert.That(picked == button || button.Contains(picked), Is.True, picked?.name);
    }

    [Test]
    public async Task PageLiesInAHoleOfTheWindow_SoTheDrawOrderOfTheTwoPanelsDoesNotMatter()
    {
        await Laid();
        var frame = item.View.Root.Q(className: WorkspaceItemView.FrameClass).resolvedStyle;

        Assert.That(frame.backgroundColor.a, Is.Zero, "the window card is only a frame");
        Assert.That(item.View.Find(WorkspaceItemView.ContentName), Is.Null, "a content card would cover the page");
        Assert.That(frame.borderLeftWidth, Is.GreaterThanOrEqualTo(WorkspaceItem.OuterCornerRadius), "the page must not reach under the frame");
        Assert.That(frame.borderBottomWidth, Is.GreaterThanOrEqualTo(WorkspaceItem.OuterCornerRadius));
        Assert.That(frame.borderRightWidth, Is.GreaterThanOrEqualTo(WorkspaceItem.OuterCornerRadius));
    }

    [UnityTest]
    public IEnumerator PanelCollider_LiesBehindTheCanvas_SoTheTopBarButtonsWinTheRayOverThePage()
    {
        for (var frame = 0; frame < 5; frame++) yield return null;
        var box = item.Web.Panel.GetComponentInChildren<BoxCollider>(true);

        var frontFace = box.transform.TransformPoint(box.center - new Vector3(0, 0, box.size.z / 2));

        Assert.That(item.transform.InverseTransformPoint(frontFace).z, Is.GreaterThan(0.002f),
            "a collider in front of the window beats the buttons in the ray's hit comparison and bends the ray onto the page");
    }

    [Test]
    public async Task Cards_DoNotTakeRays_SoThePageCollider_IsTheOnlyHitOverThePage()
    {
        await Laid();
        Assert.That(item.View.Root.Q(className: WorkspaceItemView.FrameClass).pickingMode, Is.EqualTo(PickingMode.Ignore));
        Assert.That(item.View.Find(WorkspaceItemView.PageHintName).pickingMode, Is.EqualTo(PickingMode.Ignore));
    }

    [Test]
    public async Task StripBetweenTopBarAndPage_IsFilledWithTheFrameColor()
    {
        await Laid();
        var frame = item.View.Root.Q(className: WorkspaceItemView.FrameClass).resolvedStyle;
        Assert.That(frame.borderTopColor, Is.EqualTo(UiKit.Colors.Surface));
        Assert.That(frame.borderTopWidth, Is.EqualTo(38f), "reaches down to the top edge of the page");
    }

    [Test]
    public async Task RayIsPrecise_WhereItMeetsTheWholeWindow_AlsoInTheGapBetweenPageAndTopBar_ButNotFarAway()
    {
        await Laid();
        var window = item.transform;
        var halfHeight = item.SizeMeters.y / 2;
        var user = window.position - window.forward * 1f;

        bool Points(Vector3 target) => WindowRayPrecision.RayPointsAtWindow(user, target - user, window, item.SizePixels);

        Assert.That(Points(window.position), Is.True, "the middle of the page");
        Assert.That(Points(window.position + window.up * (halfHeight - 0.05f)), Is.True, "the gap between page and top bar");
        Assert.That(Points(ButtonPosition(WorkspaceItemView.ReloadName)), Is.True, "a button");
        Assert.That(Points(window.position + window.up * (halfHeight + 0.02f)), Is.True, "just above the window, inside the margin");
        Assert.That(Points(window.position + window.up * (halfHeight + 0.3f)), Is.False, "far above the window");
        Assert.That(Points(window.position + window.right * 2f), Is.False, "far beside the window");
        Assert.That(WindowRayPrecision.RayPointsAtWindow(user, -window.forward, window, item.SizePixels), Is.False, "pointing away");
        Assert.That(item.GetComponent<WindowRayPrecision>(), Is.Not.Null);
    }

    [Test]
    public void PageTitle_GoesToTheTitleBar_AndTheTopBarShowsTheAddress()
    {
        item.Web.OnPageTitle("Hafen Kiel - Fahrplan");
        item.Web.OnPageUrl("https://hafen-kiel.example/fahrplan");

        Assert.That(item.TitleBar.Title, Is.EqualTo("Hafen Kiel - Fahrplan"));
        Assert.That(Address.text, Is.EqualTo("https://hafen-kiel.example/fahrplan"));
    }

    [Test]
    public void TopBar_ShowsTheStartUrl_AndSetContentNavigatesToTheNewUrl()
    {
        Assert.That(Address.text, Is.EqualTo("https://example.com/fahrplan"));

        item.SetContent("Other", "https://example.com/other", "WEB");

        Assert.That(Address.text, Is.EqualTo("https://example.com/other"));
        Assert.That(item.TitleBar.Title, Is.EqualTo("Other"), "until the page reports its own title");
    }

    // Updates from the manifest

    [Test]
    public void FirstBuild_NavigatesOnce()
    {
        Assert.That(item.Web.NavigationsRequested, Is.EqualTo(1));
    }

    [Test]
    public void SetContent_WithTheSameUrl_DoesNotNavigateAgain_AndKeepsTheAddressTheTopBarShows()
    {
        item.Web.OnPageUrl("https://example.com/fahrplan/heute");

        item.SetContent("Fahrplan 2", "https://example.com/fahrplan", "WEB");

        Assert.That(item.Web.NavigationsRequested, Is.EqualTo(1));
        Assert.That(Address.text, Is.EqualTo("https://example.com/fahrplan/heute"));
    }

    [Test]
    public void SetContent_WithAnotherUrl_Navigates()
    {
        item.SetContent("Other", "https://example.com/other", "WEB");

        Assert.That(item.Web.NavigationsRequested, Is.EqualTo(2));
    }

    [Test]
    public void ManifestTitle_DoesNotReplaceTheTitleThePageReported()
    {
        item.Web.OnPageTitle("Hafen Kiel - Fahrplan");

        item.SetContent("Fahrplan 2", "https://example.com/fahrplan", "WEB");

        Assert.That(item.TitleBar.Title, Is.EqualTo("Hafen Kiel - Fahrplan"));
    }

    [Test]
    public void ManifestTitle_ShowsUntilTheNewPageReportsItsOwn_AfterNavigating()
    {
        item.Web.OnPageTitle("Hafen Kiel - Fahrplan");

        item.SetContent("Other", "https://example.com/other", "WEB");
        Assert.That(item.TitleBar.Title, Is.EqualTo("Other"));

        item.Web.OnPageTitle("Other page");
        Assert.That(item.TitleBar.Title, Is.EqualTo("Other page"));
    }

    [Test]
    public void RemoteBrowserLost_InWifiMode_ShowsTheCableModeHint()
    {
        var previous = XrClawConfig.Current;
        XrClawConfig.Current = XrClawConfig.Parse("{\"serviceHost\":\"192.168.1.20\"}", out _);
        try
        {
            item.Web.OnConnectionState(ConnectionState.Lost);
            Assert.That(item.Web.HintText, Is.EqualTo(WebContentView.HintWifi));
        }
        finally { XrClawConfig.Current = previous; }
    }

    [Test]
    public void Panel_ReturnsToItsPlace_AfterALostConnectionIsRestoredEvenAfterAResize()
    {
        var before = item.Web.Panel.transform.localPosition;
        item.Web.OnConnectionState(ConnectionState.Lost);
        item.Web.Resize(new Vector2(640, 520));
        item.Web.OnConnectionState(ConnectionState.Lost);
        item.Web.OnConnectionState(ConnectionState.Connected);
        Assert.That(item.Web.Panel.transform.localPosition, Is.EqualTo(before));
    }

    [Test]
    public void Panel_DoesNotPlaceItself_TheItemOwnsThePose()
    {
        Assert.That(item.Web.Panel.GetComponent<PanelPlacement>(), Is.Null, "the item moves and sizes the Panel, not its own placement");
    }

    [Test]
    public void RemoteBrowserLost_ShowsTheCableModeHint_AndConnectedHidesIt()
    {
        item.Web.OnConnectionState(ConnectionState.Lost);
        Assert.That(item.Web.HintVisible, Is.True);
        Assert.That(item.Web.HintText, Is.EqualTo(WebContentView.HintCable), "no service host: Cable mode");

        item.Web.OnConnectionState(ConnectionState.Connected);
        Assert.That(item.Web.HintVisible, Is.False);
    }

    [Test]
    public async Task NavigationButtons_AreGreyedUntilThePanelCanGoBackOrForward()
    {
        await Laid();
        Assert.That(item.View.NavEnabled(WorkspaceItemView.BackName), Is.False);
        Assert.That(item.View.NavEnabled(WorkspaceItemView.ForwardName), Is.False);
        Assert.That(item.View.NavEnabled(WorkspaceItemView.ReloadName), Is.True);
        Assert.That(item.View.Find(WorkspaceItemView.BackName).ClassListContains(WorkspaceItemView.NavDisabledClass), Is.True, "dimmed");
        Assert.That(item.View.Find(WorkspaceItemView.ReloadName).ClassListContains(WorkspaceItemView.NavDisabledClass), Is.False);
    }

    [Test]
    public async Task WebsiteItem_ScrollByAndGetScrollStateAsync_DelegatesToScrollDriver_AndReturnsNullWithoutDriver()
    {
        item.SetManifestMetadata("fahrplan", "web", "https://example.com/fahrplan", 1);

        Assert.That(item.Web.ScrollDriver, Is.Not.Null, "default scroll driver is wired to BrowserPanel");
        item.Web.ScrollDriver = null;
        Assert.That(await item.GetScrollStateAsync(), Is.Null, "without a scroll driver, state is unavailable");
        Assert.DoesNotThrow(() => item.ScrollBy("down", 0.8f));

        var driver = new FakeWebScrollDriver();
        item.Web.ScrollDriver = driver;

        item.ScrollBy("down", 0.8f);
        item.ScrollBy("up", 0.3f);
        item.ScrollBy("top");
        item.ScrollBy("bottom");

        Assert.That(driver.Calls, Is.EqualTo(new[] { "by:0.8", "by:-0.3", "top", "bottom" }));

        var state = await item.GetScrollStateAsync();
        Assert.That(state.HasValue, Is.True);
        Assert.That(state.Value.Id, Is.EqualTo("fahrplan"));
        Assert.That(state.Value.Progress, Is.EqualTo(0.5f).Within(1e-3f));
    }

    sealed class FakeWebScrollDriver : IWebScrollDriver
    {
        public readonly System.Collections.Generic.List<string> Calls = new System.Collections.Generic.List<string>();

        public void ScrollByVisibleHeight(float fraction) =>
            Calls.Add("by:" + fraction.ToString(System.Globalization.CultureInfo.InvariantCulture));
        public void ScrollToTop() => Calls.Add("top");
        public void ScrollToBottom() => Calls.Add("bottom");
        public Task<WorkspaceScrollState?> GetScrollStateAsync(string itemId) =>
            Task.FromResult<WorkspaceScrollState?>(WorkspaceScrollState.FromMetrics(itemId, 250f, 500f, 1000f));
    }

    // The panels load their trees in the frame after they are made; the styles and the layout are there a frame later.
    async Task Laid()
    {
        await TestUtil.WaitUntil(() => item.View.Ready);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
    }

    // The hole of the window, in which the page lies: inside the frame's borders, in panel pixels.
    Rect Hole()
    {
        var frame = item.View.Root.Q(className: WorkspaceItemView.FrameClass);
        var bounds = PanelHint.BoundsIn(item.View.Root, frame);
        var style = frame.resolvedStyle;
        return Rect.MinMaxRect(bounds.xMin + style.borderLeftWidth, bounds.yMin + style.borderTopWidth,
            bounds.xMax - style.borderRightWidth, bounds.yMax - style.borderBottomWidth);
    }

    Label Address => (Label)item.View.Find(WorkspaceItemView.TitleName);

    Vector3 ButtonPosition(string name) => item.View.WorldPoint(item.View.Bounds(name).center);
}
