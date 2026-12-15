using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

// Shared workspace sync over the gateway's WebSocket and plugin HTTP routes (#219, ADR 0021).
public class WorkspaceSyncTests
{
    const string Key = "agent:xrclaw:openai-user:xrclaw";

    FakeGateway gateway;
    OpenClawAgentSession session;
    WorkspaceHttpClient http;
    WorkspaceSync sync;
    RemoteBrowserHost remoteBrowser;

    [OneTimeSetUp]
    public void StartRemoteBrowser() => remoteBrowser = RemoteBrowserHost.Start();

    [OneTimeTearDown]
    public void StopRemoteBrowser() => remoteBrowser?.Dispose();

    [SetUp]
    public void SetUp()
    {
        gateway = new FakeGateway { ExpectedToken = "test-token" };
        session = new OpenClawAgentSession(() => gateway.Url, Key, () => "test-token");
        http = new WorkspaceHttpClient(() => gateway.HttpUrl, () => "test-token");
    }

    [TearDown]
    public void TearDown()
    {
        sync?.Dispose();
        sync = null;
        session?.Stop();
        gateway?.Dispose();
        foreach (var item in Object.FindObjectsByType<WorkspaceItem>())
            Object.DestroyImmediate(item.gameObject);
    }

    async Task StartSyncAndConnect()
    {
        sync = new WorkspaceSync(session, http);
        session.Start();
        await TestUtil.WaitUntil(() => session.IsConnected);
    }

    // HTTP client

    [Test]
    public async Task WorkspaceHttpClient_GetManifest_GetFile_DeleteItem_UsesBearerTokenAndRoutes()
    {
        gateway.SetWorkspaceItem("project-notes", "Project Notes", "markdown", "notes/plan 1.md", 2, "# Plan\nStep 1");

        var manifest = await http.GetManifestAsync();
        Assert.That(manifest.Count, Is.EqualTo(1));
        Assert.That(manifest[0].Id, Is.EqualTo("project-notes"));
        Assert.That(manifest[0].Title, Is.EqualTo("Project Notes"));
        Assert.That(manifest[0].Kind, Is.EqualTo("markdown"));
        Assert.That(manifest[0].Source, Is.EqualTo("notes/plan 1.md"));
        Assert.That(manifest[0].Revision, Is.EqualTo(2));

        var content = await http.GetContentAsync("notes/plan 1.md");
        Assert.That(content, Is.EqualTo("# Plan\nStep 1"));

        await http.DeleteItemAsync("project-notes");
        Assert.That(gateway.DeletedWorkspaceIds, Is.EqualTo(new[] { "project-notes" }));
        Assert.That(gateway.WorkspaceManifest, Is.Empty);

        Assert.That(gateway.HttpRequests, Is.EqualTo(new[]
        {
            ("GET", "/xrclaw/workspace", "Bearer test-token"),
            ("GET", "/xrclaw/workspace/files/notes/plan%201.md", "Bearer test-token"),
            ("DELETE", "/xrclaw/workspace/items/project-notes", "Bearer test-token")
        }));
    }

    [Test]
    public void WorkspaceHttpClient_ResolveContentRequest_RoutesWorkspacePathsWithToken_NormalizesWsScheme_AndRoutesHttpsDirectlyWithoutToken()
    {
        var (wsUrl, wsAuth) = WorkspaceHttpClient.ResolveContentRequest("http://127.0.0.1:18789/", "notes/my file.md");
        Assert.That(wsUrl, Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/files/notes/my%20file.md"));
        Assert.That(wsAuth, Is.True);

        var (fromWsScheme, fromWsAuth) = WorkspaceHttpClient.ResolveContentRequest("ws://127.0.0.1:18789/", "notes/my file.md");
        Assert.That(fromWsScheme, Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/files/notes/my%20file.md"));
        Assert.That(fromWsAuth, Is.True);

        var (httpsUrl, httpsAuth) = WorkspaceHttpClient.ResolveContentRequest("http://127.0.0.1:18789", "https://example.com/doc.md");
        Assert.That(httpsUrl, Is.EqualTo("https://example.com/doc.md"));
        Assert.That(httpsAuth, Is.False, "gateway bearer token must never be sent to external https:// hosts");
    }

    // Connect reconciliation

    [Test]
    public async Task Connect_ReconcilesManifest_SpawnsMissingItemsAtLeftFlank()
    {
        gateway.SetWorkspaceItem("project-notes", "Project Notes", "markdown", "notes.md", 1, "# Project Notes");
        gateway.SetWorkspaceItem("main-py", "main.py", "code", "src/main.py", 3, "print('hi')");

        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.Items.Count == 2);

        Assert.That(sync.TryGetItem("project-notes", out var notes), Is.True);
        Assert.That(notes.Id, Is.EqualTo("project-notes"));
        Assert.That(notes.Title, Is.EqualTo("Project Notes"));
        Assert.That(notes.Kind, Is.EqualTo("markdown"));
        Assert.That(notes.Source, Is.EqualTo("notes.md"));
        Assert.That(notes.Revision, Is.EqualTo(1));
        Assert.That(((Label)notes.View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("# Project Notes"));
        Assert.That(((Label)notes.View.Find(WorkspaceItemView.TypeName)).text, Is.EqualTo("MARKDOWN"));

        Assert.That(sync.TryGetItem("main-py", out var code), Is.True);
        Assert.That(code.Id, Is.EqualTo("main-py"));
        Assert.That(code.Title, Is.EqualTo("main.py"));
        Assert.That(code.Kind, Is.EqualTo("code"));
        Assert.That(code.Source, Is.EqualTo("src/main.py"));
        Assert.That(code.Revision, Is.EqualTo(3));
        Assert.That(((Label)code.View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("print('hi')"));
        Assert.That(((Label)code.View.Find(WorkspaceItemView.TypeName)).text, Is.EqualTo("CODE"));
    }

    [Test]
    public async Task Reconciled_NamesEveryIdInTheManifest_AlsoWhenNothingChangedOrTheContentIsMissing()
    {
        gateway.SetWorkspaceItem("notes", "Notes", "markdown", "notes.md", 1, "# Notes");
        gateway.SetWorkspaceItem("missing", "Missing", "web", "https://example.com", 1, "");
        sync = new WorkspaceSync(session, new WithoutWebUrls(http));
        var reports = new List<string[]>();
        sync.Reconciled += ids => reports.Add(ids.ToArray());

        session.Start();
        await TestUtil.WaitUntil(() => reports.Count == 1);
        Assert.That(reports[0], Is.EquivalentTo(new[] { "notes", "missing" }));
        Assert.That(sync.Items.Keys, Is.EquivalentTo(new[] { "notes" }));

        session.Stop();
        await TestUtil.WaitUntil(() => !session.IsConnected);
        session.Start();
        await TestUtil.WaitUntil(() => reports.Count == 2);
        Assert.That(reports[1], Is.EquivalentTo(new[] { "notes", "missing" }));
    }

    // A gateway plugin without web keys: the content of a website item cannot be loaded.
    class WithoutWebUrls : IWorkspaceHttpClient
    {
        readonly IWorkspaceHttpClient inner;
        public WithoutWebUrls(IWorkspaceHttpClient inner) => this.inner = inner;
        public Task<IReadOnlyList<WorkspaceManifestEntry>> GetManifestAsync() => inner.GetManifestAsync();
        public Task<string> GetContentAsync(string source) => inner.GetContentAsync(source);
        public string GetWebUrl(WorkspaceManifestEntry entry) => null;
        public Task DeleteItemAsync(string id) => inner.DeleteItemAsync(id);
        public Task<TaskToggleResult> ToggleTaskAsync(string id, int index, bool isChecked, int revision) => inner.ToggleTaskAsync(id, index, isChecked, revision);
        public Task OpenWebItemAsync(string title, string url) => inner.OpenWebItemAsync(title, url);
        public Task PostScrollStateAsync(string toolCallId, WorkspaceScrollState state) => inner.PostScrollStateAsync(toolCallId, state);
    }

    // WebSocket agent item completion signals (trigger -> manifest reconcile)

    [Test]
    public async Task OpenSignal_DownloadsFileAndSpawnsWorkspaceItem_WhileFailedAndDuplicateSignalsAreIgnored()
    {
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => gateway.HttpRequests.Any(r => r.Path == "/xrclaw/workspace"));

        var manifestCallsBefore = gateway.HttpRequests.Count(r => r.Path == "/xrclaw/workspace");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_fail", status: "error"));
        await Awaitable.NextFrameAsync();
        Assert.That(gateway.HttpRequests.Count(r => r.Path == "/xrclaw/workspace"), Is.EqualTo(manifestCallsBefore),
            "failed tool calls must not trigger a manifest fetch");

        gateway.SetWorkspaceItem("draft", "Draft", "markdown", "draft.md", 1, "Hello workspace");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_ok"));
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_ok"));

        await TestUtil.WaitUntil(() => sync.Items.Count == 1);
        await Awaitable.NextFrameAsync();

        Assert.That(sync.Items.Count, Is.EqualTo(1));
        Assert.That(sync.TryGetItem("draft", out var item), Is.True);
        Assert.That(((Label)item.View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("Hello workspace"));
        Assert.That(item.Title, Is.EqualTo("Draft"));
        Assert.That(Object.FindObjectsByType<WorkspaceItem>().Length, Is.EqualTo(1));
        Assert.That(gateway.HttpRequests.Count(r => r.Path == "/xrclaw/workspace"), Is.EqualTo(manifestCallsBefore + 1),
            "duplicate toolCallId must be ignored idempotently");
    }

    [Test]
    public async Task UpdateSignal_ReloadsContentInPlace_PreservingSpatialPoseSizeAndPinState()
    {
        gateway.SetWorkspaceItem("notes", "Notes v1", "markdown", "notes.md", 1, "Version 1");
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));

        var item = sync.Items["notes"];
        var customPos = new Vector3(1.2f, 1.5f, 2.3f);
        var customRot = Quaternion.Euler(0f, 35f, 0f);
        item.transform.position = customPos;
        item.transform.rotation = customRot;
        item.SetWindowSize(WorkspaceItem.WindowSize.Large);
        item.IsPinned = false;

        // In-place edit on gateway bumps revision to 2
        gateway.SetWorkspaceItem("notes", "Notes v2", "markdown", "notes.md", 2, "Version 2 updated");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("update_workspace_item", "call_upd"));

        await TestUtil.WaitUntil(() => item.Revision == 2);

        Assert.That(sync.Items["notes"], Is.SameAs(item), "must update existing WorkspaceItem in place");
        Assert.That(item.Title, Is.EqualTo("Notes v2"));
        Assert.That(((Label)item.View.Find(WorkspaceItemView.TitleName)).text, Is.EqualTo("Notes v2"));
        Assert.That(((Label)item.View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("Version 2 updated"));
        Assert.That(item.transform.position, Is.EqualTo(customPos));
        Assert.That(Quaternion.Angle(item.transform.rotation, customRot), Is.EqualTo(0f).Within(1e-3f));
        Assert.That(item.CurrentWindowSize, Is.EqualTo(WorkspaceItem.WindowSize.Large));
        Assert.That(item.IsPinned, Is.False);
    }

    [Test]
    public async Task CloseSignal_DestroysWorkspaceItem_WithoutSendingDelete()
    {
        gateway.SetWorkspaceItem("notes", "Notes", "text", "notes.txt", 1, "Text");
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        var item = sync.Items["notes"];

        gateway.RemoveWorkspaceItem("notes");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("close_workspace_item", "call_close"));
        await TestUtil.WaitUntil(() => sync.Items.Count == 0);
        await Awaitable.NextFrameAsync();

        Assert.That(item == null, Is.True, "WorkspaceItem GameObject must be destroyed");
        Assert.That(gateway.DeletedWorkspaceIds, Is.Empty, "agent-initiated close must not send DELETE");
    }

    [Test]
    public async Task ExecCompleted_ClosesPrunedItemWhenItemsOpen_AndSkipsManifestFetchWhenEmpty()
    {
        gateway.SetWorkspaceItem("notes", "Notes", "markdown", "notes.md", 1, "Body");
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        var item = sync.Items["notes"];

        // Agent deletes the backing file via exec without calling close_workspace_item; gateway prunes on read
        gateway.RemoveWorkspaceItem("notes");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("exec", "call_exec_delete"));
        await TestUtil.WaitUntil(() => sync.Items.Count == 0);
        await Awaitable.NextFrameAsync();

        Assert.That(item == null, Is.True, "pruned item must close immediately after exec completes");
        Assert.That(gateway.DeletedWorkspaceIds, Is.Empty);

        // With no local items open, subsequent exec completions should not hit GET /xrclaw/workspace
        var manifestCalls = gateway.HttpRequests.Count(r => r.Path == "/xrclaw/workspace");
        gateway.Send(TestUtil.WorkspaceToolItemEvent("exec", "call_exec_idle"));
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        Assert.That(gateway.HttpRequests.Count(r => r.Path == "/xrclaw/workspace"), Is.EqualTo(manifestCalls));
    }

    // Reconnect reconciliation

    [Test]
    public async Task Reconnect_ReconcilesManifest_SpawnsMissing_ReloadsStale_ClosesRemoved()
    {
        gateway.SetWorkspaceItem("keep-and-update", "Keep", "markdown", "keep.md", 1, "Old text");
        gateway.SetWorkspaceItem("removed", "Removed", "text", "removed.txt", 1, "Gone soon");
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.Items.Count == 2);
        var keptItem = sync.Items["keep-and-update"];
        var removedItem = sync.Items["removed"];

        // Simulate disconnect and gateway-side manifest changes while offline
        gateway.Disconnect();
        await TestUtil.WaitUntil(() => !session.IsConnected);

        gateway.RemoveWorkspaceItem("removed");
        gateway.SetWorkspaceItem("keep-and-update", "Keep Updated", "markdown", "keep.md", 2, "New text");
        gateway.SetWorkspaceItem("added", "Added", "code", "added.cs", 1, "class Added {}");

        await TestUtil.WaitUntil(() => session.IsConnected, OpenClawAgentSession.ReconnectSeconds + 3);
        await TestUtil.WaitUntil(() =>
            !sync.TryGetItem("removed", out _) &&
            sync.TryGetItem("added", out _) &&
            keptItem.Revision == 2);
        await Awaitable.NextFrameAsync();

        Assert.That(removedItem == null, Is.True, "removed item must be destroyed on reconnect");
        Assert.That(sync.Items["keep-and-update"], Is.SameAs(keptItem));
        Assert.That(keptItem.Title, Is.EqualTo("Keep Updated"));
        Assert.That(((Label)keptItem.View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("New text"));
        Assert.That(((Label)sync.Items["added"].View.Find(WorkspaceItemView.BodyName)).text, Is.EqualTo("class Added {}"));
        Assert.That(gateway.DeletedWorkspaceIds, Is.Empty, "reconnect prune must not send DELETE");
    }

    // User-initiated close

    [Test]
    public async Task UserClosesItemViaTitleBar_SendsSilentDelete_WithoutChatMessage()
    {
        gateway.SetWorkspaceItem("user-closed", "User Closed", "markdown", "notes.md", 1, "Bye");
        await StartSyncAndConnect();
        await TestUtil.WaitUntil(() => sync.TryGetItem("user-closed", out _));
        var item = sync.Items["user-closed"];

        // Expand TitleBar and click its close button (simulating user interaction)
        await TestUtil.WaitUntil(() => item.TitleBar.Ready);
        item.TitleBar.Hover.Enter();
        item.TitleBar.Hover.Advance(HoverProgress.Widen);
        TestUtil.Send<ClickEvent>(item.TitleBar.Find(TitleBarView.CloseName));

        await TestUtil.WaitUntil(() => gateway.DeletedWorkspaceIds.Contains("user-closed"));
        await Awaitable.NextFrameAsync();

        Assert.That(sync.Items, Is.Empty);
        Assert.That(item == null, Is.True);
        Assert.That(gateway.DeletedWorkspaceIds, Is.EqualTo(new[] { "user-closed" }));
        Assert.That(gateway.Messages, Is.Empty, "closing an item must not send a chat message or trigger an agent run");
    }

    [Test]
    public async Task UserClosesItem_ImmediateReconnectReconciliation_DoesNotResurrectItem()
    {
        var fakeSession = new FakeAgentSession();
        var fakeHttp = new BlockingDeleteWorkspaceHttpClient();
        fakeHttp.AddItem("notes", "Notes", "markdown", "notes.md", 1, "Body");

        sync = new WorkspaceSync(fakeSession, fakeHttp);
        fakeSession.Connect(true);
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        var item = sync.Items["notes"];

        var releaseDelete = fakeHttp.BlockNextDelete();
        var manifestCallsBeforeClose = fakeHttp.ManifestRequests;

        await TestUtil.WaitUntil(() => item.TitleBar.Ready);
        item.TitleBar.Hover.Enter();
        item.TitleBar.Hover.Advance(HoverProgress.Widen);
        TestUtil.Send<ClickEvent>(item.TitleBar.Find(TitleBarView.CloseName));

        // Trigger reconnect reconciliation while DELETE is still in flight
        fakeSession.Connect(true);
        await Awaitable.NextFrameAsync();

        releaseDelete.TrySetResult(true);
        await TestUtil.WaitUntil(() => fakeHttp.ManifestRequests > manifestCallsBeforeClose);
        await Awaitable.NextFrameAsync();

        Assert.That(sync.Items, Is.Empty, "reconnect reconciliation must wait for in-flight user DELETE so the closed item is not resurrected");
        Assert.That(Object.FindObjectsByType<WorkspaceItem>(), Is.Empty);
    }

    // Cue projection (IWorkspaceCueSource)

    [Test]
    public async Task OpenItems_ReturnsIdAndTitleOfSynchronizedItems()
    {
        var fakeSession = new FakeAgentSession();
        var fakeHttp = new BlockingDeleteWorkspaceHttpClient();
        fakeHttp.AddItem("project-notes", "Project Notes", "markdown", "project-notes.md", 1, "Body");
        fakeHttp.AddItem("budget", "Q3 Budget", "markdown", "budget.md", 1, "Body");

        sync = new WorkspaceSync(fakeSession, fakeHttp);
        fakeSession.Connect(true);
        await TestUtil.WaitUntil(() => sync.Items.Count == 2);

        IWorkspaceCueSource cueSource = sync;
        var open = cueSource.OpenItems.Select(i => (i.Id, i.Title)).ToArray();
        Assert.That(open, Is.EqualTo(new[]
        {
            ("project-notes", "Project Notes"),
            ("budget", "Q3 Budget"),
        }));
    }

    [Test]
    public async Task PointingAt_TracksPointerEnterAndExit_AcrossMultiplePointers()
    {
        var fakeSession = new FakeAgentSession();
        var fakeHttp = new BlockingDeleteWorkspaceHttpClient();
        fakeHttp.AddItem("notes", "Notes", "markdown", "notes.md", 1, "Body");
        fakeHttp.AddItem("budget", "Budget", "markdown", "budget.md", 1, "Body");

        sync = new WorkspaceSync(fakeSession, fakeHttp);
        fakeSession.Connect(true);
        await TestUtil.WaitUntil(() => sync.Items.Count == 2);

        var notes = sync.Items["notes"];
        var budget = sync.Items["budget"];

        Assert.That(sync.PointingAt, Is.Null);

        const int leftHand = 1, rightHand = 2;

        // A pointer entering the window or its title bar (WorkspaceItemView, TitleBarView) is reported to the WorkspaceItem.
        notes.PointerEntered(leftHand);
        Assert.That(sync.PointingAt, Is.EqualTo("notes"));

        // Second pointer enters the same item; first pointer leaves -> still pointed at.
        notes.PointerEntered(rightHand);
        notes.PointerLeft(leftHand);
        Assert.That(sync.PointingAt, Is.EqualTo("notes"));

        // Left hand points at a second item -> most recently pointed item wins.
        budget.PointerEntered(leftHand);
        Assert.That(sync.PointingAt, Is.EqualTo("budget"));

        // Both pointers exit -> null.
        budget.PointerLeft(leftHand);
        Assert.That(sync.PointingAt, Is.EqualTo("notes"));
        notes.PointerLeft(rightHand);
        Assert.That(sync.PointingAt, Is.Null);
    }

    [Test]
    public async Task LookingAt_IntersectsGazeRayWithClosestItemRect_AndReturnsNullWhenLookingAway()
    {
        var fakeSession = new FakeAgentSession();
        var fakeHttp = new BlockingDeleteWorkspaceHttpClient();
        fakeHttp.AddItem("near", "Near", "markdown", "near.md", 1, "Body");
        fakeHttp.AddItem("far", "Far", "markdown", "far.md", 1, "Body");
        fakeHttp.AddItem("side", "Side", "markdown", "side.md", 1, "Body");

        Ray? gaze = new Ray(Vector3.zero, Vector3.forward);
        sync = new WorkspaceSync(fakeSession, fakeHttp, getGazeRay: () => gaze);
        fakeSession.Connect(true);
        await TestUtil.WaitUntil(() => sync.Items.Count == 3);

        sync.Items["near"].transform.SetPositionAndRotation(new Vector3(0, 0, 1.2f), Quaternion.identity);
        sync.Items["far"].transform.SetPositionAndRotation(new Vector3(0, 0, 2.2f), Quaternion.identity);
        sync.Items["side"].transform.SetPositionAndRotation(new Vector3(2.0f, 0, 1.5f), Quaternion.LookRotation(new Vector3(2.0f, 0, 1.5f)));

        Assert.That(sync.LookingAt, Is.EqualTo("near"));

        gaze = new Ray(Vector3.zero, new Vector3(2.0f, 0, 1.5f).normalized);
        Assert.That(sync.LookingAt, Is.EqualTo("side"));

        gaze = new Ray(Vector3.zero, Vector3.back);
        Assert.That(sync.LookingAt, Is.Null);
    }

    [Test]
    public async Task PointingAtAndLookingAt_CanTargetDifferentItemsSimultaneously()
    {
        var fakeSession = new FakeAgentSession();
        var fakeHttp = new BlockingDeleteWorkspaceHttpClient();
        fakeHttp.AddItem("notes", "Notes", "markdown", "notes.md", 1, "Body");
        fakeHttp.AddItem("budget", "Budget", "markdown", "budget.md", 1, "Body");

        sync = new WorkspaceSync(fakeSession, fakeHttp, getGazeRay: () => new Ray(Vector3.zero, Vector3.forward));
        fakeSession.Connect(true);
        await TestUtil.WaitUntil(() => sync.Items.Count == 2);

        var left = sync.Items["notes"];
        var center = sync.Items["budget"];
        left.transform.SetPositionAndRotation(new Vector3(-1.5f, 0, 1.5f), Quaternion.LookRotation(new Vector3(-1.5f, 0, 1.5f)));
        center.transform.SetPositionAndRotation(new Vector3(0, 0, 1.5f), Quaternion.identity);

        left.PointerEntered(7);

        Assert.That(sync.PointingAt, Is.EqualTo("notes"));
        Assert.That(sync.LookingAt, Is.EqualTo("budget"));
    }

    // Website items (#214): the item's content is the URL the Panel opens; nothing is downloaded.

    async Task StartWebSync(List<(string id, string content)> spawned, System.Func<bool> allowMultipleWebsites = null)
    {
        sync = new WorkspaceSync(session, http, (entry, content) =>
        {
            spawned.Add((entry.Id, content));
            return WorkspaceItem.Spawn(entry.Title, content, Vector3.zero, Quaternion.identity, "WEB");
        }, allowMultipleWebsites: allowMultipleWebsites);
        session.Start();
        await TestUtil.WaitUntil(() => session.IsConnected);
    }

    [Test]
    public async Task WebsiteItem_SpawnsWithItsUrlAsContent_WithoutDownloadingTheSource()
    {
        gateway.SetWorkspaceItem("fahrplan", "Fahrplan", "web", "https://example.com/fahrplan", 1);
        gateway.SetWorkspaceItem("plan", "Plan", "web", "pages/plan.html", 1, webKey: "0123abcd");
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned, allowMultipleWebsites: () => true);
        await TestUtil.WaitUntil(() => spawned.Count >= 1);

        Assert.That(spawned[0], Is.EqualTo(("fahrplan", "https://example.com/fahrplan")));
        Assert.That(gateway.HttpRequests.Any(r => r.Path.StartsWith("/xrclaw/workspace/files/")), Is.False);
    }

    [Test]
    public async Task WebsiteItem_WorkspaceHtmlFile_GetsTheWebRouteUrlUnderItsKey()
    {
        gateway.SetWorkspaceItem("plan", "Plan", "web", "pages/plan 1.html", 1, webKey: "0123abcd");
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned);
        await TestUtil.WaitUntil(() => spawned.Count == 1);

        Assert.That(spawned[0].content, Is.EqualTo(gateway.HttpUrl + "/xrclaw/workspace/web/0123abcd/plan%201.html"));
    }

    [Test]
    public async Task WebsiteItem_ReplacedByAnotherWebEntry_NavigatesTheExistingItemInPlace()
    {
        gateway.SetWorkspaceItem("first", "First", "web", "https://example.com/1", 1);
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned);
        await TestUtil.WaitUntil(() => sync.TryGetItem("first", out _));
        var item = sync.Items["first"];

        gateway.RemoveWorkspaceItem("first");
        gateway.SetWorkspaceItem("second", "Second", "web", "https://example.com/2", 1);
        gateway.Send(TestUtil.WorkspaceToolItemEvent("open_workspace_item", "call_web2"));
        await TestUtil.WaitUntil(() => sync.TryGetItem("second", out _));

        Assert.That(sync.Items["second"], Is.SameAs(item), "the website item is reused, not respawned");
        Assert.That(sync.Items.ContainsKey("first"), Is.False);
        Assert.That(spawned.Count, Is.EqualTo(1));
        Assert.That(item.Id, Is.EqualTo("second"));
        Assert.That(item.Title, Is.EqualTo("Second"));
        Assert.That(item.Content, Is.EqualTo("https://example.com/2"));
        Assert.That(gateway.DeletedWorkspaceIds, Is.Empty);
    }

    [Test]
    public async Task WebsiteItem_WorkspaceHtmlFileWithoutAKey_IsNotShown()
    {
        gateway.SetWorkspaceItem("plan", "Plan", "web", "pages/plan.html", 1);
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned);
        await TestUtil.WaitUntil(() => gateway.HttpRequests.Any(r => r.Path == "/xrclaw/workspace"));
        await Awaitable.NextFrameAsync();

        Assert.That(spawned, Is.Empty);
        Assert.That(sync.Items, Is.Empty);
    }

    [Test]
    public async Task WebsiteItem_RemoteBrowser_KeepsOnlyNewestWebsiteItemLocally_WithoutDeletingManifest()
    {
        gateway.SetWorkspaceItem("first", "First", "web", "https://example.com/1", 1);
        gateway.SetWorkspaceItem("second", "Second", "web", "https://example.com/2", 1);
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned, allowMultipleWebsites: () => false);
        await TestUtil.WaitUntil(() => sync.TryGetItem("second", out _));
        await Awaitable.NextFrameAsync();

        Assert.That(sync.Items.Values.Count(i => i != null && i.Kind == "web"), Is.EqualTo(1), "Remote Browser keeps one website item locally");
        Assert.That(sync.TryGetItem("second", out _), Is.True);
        Assert.That(sync.TryGetItem("first", out _), Is.False);
        Assert.That(spawned.Count, Is.EqualTo(1));
        Assert.That(gateway.DeletedWorkspaceIds, Is.Empty, "local-only fallback never deletes older website items from the manifest");
    }

    [Test]
    public async Task WebsiteItem_HeadsetBrowser_KeepsMultipleWebsiteItemsOpenSimultaneously()
    {
        gateway.SetWorkspaceItem("first", "First", "web", "https://example.com/1", 1);
        gateway.SetWorkspaceItem("second", "Second", "web", "https://example.com/2", 1);
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned, allowMultipleWebsites: () => true);
        await TestUtil.WaitUntil(() => sync.TryGetItem("first", out _) && sync.TryGetItem("second", out _));
        await Awaitable.NextFrameAsync();

        Assert.That(sync.Items.Values.Count(i => i != null && i.Kind == "web"), Is.EqualTo(2));
        Assert.That(sync.Items["first"].Content, Is.EqualTo("https://example.com/1"));
        Assert.That(sync.Items["second"].Content, Is.EqualTo("https://example.com/2"));
    }

    // #341: a click on a link in a note opens its URL as a website item through the gateway, so the agent and a reconnect see it too.
    [Test]
    public async Task ClickingALinkInANote_OpensItsUrlAsAWebsiteItemNextToTheNote()
    {
        gateway.SetWorkspaceItem("notes", "Notes", "markdown", "notes.md", 1, "[docs](https://example.com/a)");
        var spawned = new List<(string id, string content)>();
        sync = new WorkspaceSync(session, http, (entry, content) =>
        {
            spawned.Add((entry.Id, content));
            return WorkspaceItem.Spawn(entry.Title, content, Vector3.zero, Quaternion.identity, entry.Kind.ToUpperInvariant());
        }, allowMultipleWebsites: () => true);
        session.Start();
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        var note = sync.Items["notes"];
        await TestUtil.WaitUntil(() => note.View.Ready);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        var label = note.View.Find(WorkspaceItemView.MarkdownName).Q<UnityEngine.UIElements.Label>();
        using (var click = UnityEngine.UIElements.Experimental.PointerDownLinkTagEvent.GetPooled(null, "https://example.com/a", "docs"))
        {
            click.target = label;
            label.SendEvent(click);
        }

        await TestUtil.WaitUntil(() => sync.TryGetItem("example.com", out _));
        Assert.That(spawned.Last(), Is.EqualTo(("example.com", "https://example.com/a")));
        Assert.That(sync.Items["example.com"].Kind, Is.EqualTo("web"));
        Assert.That(sync.Items.ContainsKey("notes"), Is.True);
    }

    [Test]
    public async Task ScrollWorkspaceItem_AndGetScrollState_ScrollsOpenItemAndPostsStateInOrder()
    {
        var longBody = string.Join("\n", Enumerable.Range(1, 200).Select(i => $"Line {i}: The quick brown fox jumps over the lazy dog."));
        gateway.SetWorkspaceItem("notes", "Notes", "markdown", "notes.md", 1, longBody);
        sync = new WorkspaceSync(session, http);
        session.Start();
        await TestUtil.WaitUntil(() => sync.TryGetItem("notes", out _));
        var item = sync.Items["notes"];
        await TestUtil.WaitUntil(() => item.View.Ready);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        gateway.Send(ToolCallSessionMessage("call_scroll_1", "scroll_workspace_item", "{\"id\":\"notes\",\"direction\":\"down\",\"pages\":0.8}"));
        gateway.Send(ToolCallSessionMessage("call_query_1", "get_workspace_item_scroll", "{\"id\":\"notes\"}"));

        await TestUtil.WaitUntil(() => gateway.PostedScrollStates.Count == 1);
        var (toolCallId, state) = gateway.PostedScrollStates[0];
        Assert.That(toolCallId, Is.EqualTo("call_query_1"));
        Assert.That((string)state["id"], Is.EqualTo("notes"));
        Assert.That((bool)state["scrollable"], Is.True);
        Assert.That((bool)state["atTop"], Is.False);
        Assert.That((float)state["scrollOffset"], Is.GreaterThan(0f));
        Assert.That((float)state["progress"], Is.GreaterThan(0f).And.LessThan(1f));
        Assert.That(gateway.HttpRequests.Any(r => r.Method == "POST" && r.Path == "/xrclaw/workspace/scroll/call_query_1" && r.Authorization == "Bearer " + gateway.ExpectedToken), Is.True);
    }

    [Test]
    public async Task GetScrollState_WhenItemNotOpenLocally_StaysSilent()
    {
        gateway.SetWorkspaceItem("first", "First", "web", "https://example.com/1", 1);
        gateway.SetWorkspaceItem("second", "Second", "web", "https://example.com/2", 1);
        var spawned = new List<(string id, string content)>();
        await StartWebSync(spawned, allowMultipleWebsites: () => false);
        await TestUtil.WaitUntil(() => sync.TryGetItem("second", out _));

        gateway.Send(ToolCallSessionMessage("call_query_missing", "get_workspace_item_scroll", "{\"id\":\"first\"}"));
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        Assert.That(gateway.PostedScrollStates, Is.Empty, "client without the queried item open must stay silent");
    }

    static string ToolCallSessionMessage(string toolCallId, string name, string argsJson) =>
        $"{{\"type\":\"event\",\"event\":\"session.message\",\"payload\":{{\"sessionKey\":\"agent:xrclaw:openai-user:xrclaw\",\"message\":{{\"role\":\"assistant\",\"content\":[{{\"type\":\"toolCall\",\"id\":\"{toolCallId}\",\"name\":\"{name}\",\"arguments\":{argsJson}}}]}}}}}}";

    sealed class BlockingDeleteWorkspaceHttpClient : IWorkspaceHttpClient
    {
        readonly List<WorkspaceManifestEntry> manifest = new List<WorkspaceManifestEntry>();
        readonly Dictionary<string, string> files = new Dictionary<string, string>();
        TaskCompletionSource<bool> pendingDelete;

        public int ManifestRequests { get; private set; }

        public void AddItem(string id, string title, string kind, string source, int revision, string content)
        {
            manifest.Add(new WorkspaceManifestEntry(id, title, kind, source, revision));
            files[source] = content;
        }

        public TaskCompletionSource<bool> BlockNextDelete()
        {
            pendingDelete = new TaskCompletionSource<bool>();
            return pendingDelete;
        }

        public Task<IReadOnlyList<WorkspaceManifestEntry>> GetManifestAsync()
        {
            ManifestRequests++;
            return Task.FromResult<IReadOnlyList<WorkspaceManifestEntry>>(manifest.ToArray());
        }

        public Task<string> GetContentAsync(string source) =>
            Task.FromResult(files.TryGetValue(source, out var content) ? content : "");

        public async Task DeleteItemAsync(string id)
        {
            var gate = pendingDelete;
            pendingDelete = null;
            if (gate != null)
                await gate.Task;
            manifest.RemoveAll(e => e.Id == id);
        }

        public string GetWebUrl(WorkspaceManifestEntry entry) => entry.Source;

        public Task OpenWebItemAsync(string title, string url) => Task.CompletedTask;

        public Task PostScrollStateAsync(string toolCallId, WorkspaceScrollState state) => Task.CompletedTask;

        public Task<TaskToggleResult> ToggleTaskAsync(string id, int index, bool isChecked, int revision) => Task.FromResult(TaskToggleResult.Failed("not used"));
    }
}
