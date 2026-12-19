using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Keeps XR Claw's local <see cref="WorkspaceItem"/> instances synchronized with the gateway plugin's
/// workspace manifest and projects live shared workspace and user-attention cues (<c>workspace</c>,
/// <c>pointing_at</c>, <c>looking_at</c>) for <see cref="Pipeline"/> (#219, #220, #232, ADR 0021):
/// <list type="bullet">
/// <item>A website item (<c>kind: "web"</c>) downloads nothing: its content is the URL the Panel opens
/// (<see cref="IWorkspaceHttpClient.GetWebUrl"/>), and a new web entry takes over the open website item instead of
/// spawning a second one (#214).</item>
/// <item>On WebSocket connect and reconnect, fetches <c>GET /xrclaw/workspace</c> and reconciles local items
/// (spawning missing items at the left flank, reloading items whose revision increased, and closing items no
/// longer in the manifest without sending <c>DELETE</c>).</item>
/// <item>Reconciles against the manifest when <c>open_workspace_item</c>, <c>update_workspace_item</c>, or
/// <c>close_workspace_item</c> completes (<see cref="IAgentSession.WorkspaceChanged"/>), and also when
/// <c>exec</c> completes while local items are open (<see cref="IAgentSession.WorkspaceFilesChanged"/>) so
/// read-pruning closes orphaned items immediately while preserving local spatial pose, size, and pinned state.</item>
/// <item>When the user closes an item via its title bar, sends <c>DELETE /xrclaw/workspace/items/:id</c>
/// silently without sending a chat message.</item>
/// <item>Exposes <see cref="OpenItems"/>, <see cref="PointingAt"/> (ray/poke/grab), and <see cref="LookingAt"/>
/// (head-gaze ray against each item's window, <see cref="WorkspaceItem.SizeMeters"/>) directly over its tracked items.</item>
/// </list>
/// </summary>
public sealed class WorkspaceSync : IWorkspaceCueSource, IDisposable
{
    /// <summary>Default maximum distance in meters along the head-gaze ray for <see cref="LookingAt"/> hits.</summary>
    public const float DefaultMaxGazeDistance = 5f;
    const float MinGazeDistance = 0.05f;
    const string WebKind = "web";

    readonly IAgentSession session;
    readonly IWorkspaceHttpClient http;
    readonly Func<WorkspaceManifestEntry, string, WorkspaceItem> spawnItem;
    readonly Func<Ray?> getGazeRay;
    readonly Func<bool> allowMultipleWebsites;
    readonly float maxGazeDistance;
    readonly Dictionary<string, WorkspaceItem> items = new Dictionary<string, WorkspaceItem>();
    Task queue = Task.CompletedTask;
    bool disposed;

    /// <summary>
    /// Creates a synchronizer that subscribes to <paramref name="session"/> and reconciles local workspace items
    /// against <paramref name="http"/>, immediately reconciling if already connected, and optionally overrides the
    /// head-gaze ray provider, maximum gaze distance for <see cref="LookingAt"/>, and whether multiple website items
    /// may stay open simultaneously (Headset Browser only, #310).
    /// </summary>
    public WorkspaceSync(
        IAgentSession session,
        IWorkspaceHttpClient http,
        Func<WorkspaceManifestEntry, string, WorkspaceItem> spawnItem = null,
        Func<Ray?> getGazeRay = null,
        float maxGazeDistance = DefaultMaxGazeDistance,
        Func<bool> allowMultipleWebsites = null)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        this.http = http ?? throw new ArgumentNullException(nameof(http));
        this.spawnItem = spawnItem ?? DefaultSpawn;
        this.getGazeRay = getGazeRay ?? DefaultGazeRay;
        this.allowMultipleWebsites = allowMultipleWebsites ?? DefaultAllowMultipleWebsites;
        this.maxGazeDistance = maxGazeDistance;

        session.ConnectionChanged += OnConnectionChanged;
        session.WorkspaceChanged += OnWorkspaceChanged;
        session.WorkspaceFilesChanged += OnWorkspaceFilesChanged;
        session.WorkspaceItemScrollRequested += OnWorkspaceItemScrollRequested;
        session.WorkspaceItemScrollQueried += OnWorkspaceItemScrollQueried;

        if (session.IsConnected)
            OnConnectionChanged(true);
    }

    /// <summary>Currently open workspace items keyed by their manifest id.</summary>
    public IReadOnlyDictionary<string, WorkspaceItem> Items => items;

    /// <inheritdoc/>
    public IReadOnlyList<WorkspaceCueItem> OpenItems
    {
        get
        {
            if (items.Count == 0)
                return Array.Empty<WorkspaceCueItem>();

            var result = new List<WorkspaceCueItem>(items.Count);
            foreach (var item in items.Values)
            {
                if (item == null || string.IsNullOrEmpty(item.Id))
                    continue;
                result.Add(new WorkspaceCueItem(item.Id, item.Title ?? ""));
            }
            return result;
        }
    }

    /// <inheritdoc/>
    public string PointingAt
    {
        get
        {
            string bestId = null;
            long bestSeq = long.MinValue;
            foreach (var item in items.Values)
            {
                if (item == null || string.IsNullOrEmpty(item.Id) || !item.IsPointedAt)
                    continue;
                if (item.LastPointedSequence >= bestSeq)
                {
                    bestSeq = item.LastPointedSequence;
                    bestId = item.Id;
                }
            }
            return bestId;
        }
    }

    /// <inheritdoc/>
    public string LookingAt
    {
        get
        {
            if (items.Count == 0)
                return null;
            var maybeRay = getGazeRay();
            if (maybeRay == null)
                return null;

            var ray = maybeRay.Value;
            var direction = ray.direction.normalized;
            if (direction.sqrMagnitude < 1e-6f)
                return null;

            string bestId = null;
            var bestDistance = float.PositiveInfinity;
            foreach (var item in items.Values)
            {
                if (item == null || string.IsNullOrEmpty(item.Id))
                    continue;
                if (!TryIntersectRect(ray.origin, direction, item.transform, item.SizeMeters, maxGazeDistance, out var distance))
                    continue;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestId = item.Id;
                }
            }
            return bestId;
        }
    }

    // The window lies in the plane of its root, which is its middle, at world scale 1.
    static bool TryIntersectRect(Vector3 origin, Vector3 direction, Transform window, Vector2 sizeMeters, float maxDistance, out float distance)
    {
        distance = 0f;
        var normal = window.forward;
        var denom = Vector3.Dot(direction, normal);
        if (Mathf.Abs(denom) < 1e-4f)
            return false;

        var t = Vector3.Dot(window.position - origin, normal) / denom;
        if (t < MinGazeDistance || t > maxDistance)
            return false;

        var worldHit = origin + direction * t;
        var localHit = window.InverseTransformPoint(worldHit);
        if (Mathf.Abs(localHit.x) > sizeMeters.x / 2 || Mathf.Abs(localHit.y) > sizeMeters.y / 2)
            return false;

        distance = t;
        return true;
    }

    static Ray? DefaultGazeRay()
    {
        var cam = Camera.main;
        return cam != null ? new Ray(cam.transform.position, cam.transform.forward) : (Ray?)null;
    }

    /// <summary>
    /// True when the Headset Browser is active (Android Quest build with <c>remoteBrowser</c> off on <c>WebPanel</c>),
    /// allowing multiple website items simultaneously; false with the Remote Browser or in Editor Play Mode (#310).
    /// </summary>
    public static bool DefaultAllowMultipleWebsites()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var prefab = Resources.Load<GameObject>("WebPanel");
        var panel = prefab != null ? prefab.GetComponent<XRWebview.BrowserPanel>() : null;
        return panel == null || !panel.RemoteBrowser;
#else
        return false;
#endif
    }

    /// <summary>Looks up a currently open workspace item by its manifest id.</summary>
    public bool TryGetItem(string id, out WorkspaceItem item)
    {
        if (items.TryGetValue(id, out item) && item != null)
            return true;
        item = null;
        return false;
    }

    /// <summary>Raised whenever the set or state of open workspace items changes.</summary>
    public event Action Changed;

    /// <summary>Raised after each reconciliation with the ids in the manifest, also those of items whose content could not be loaded (#289).</summary>
    public event Action<IReadOnlyCollection<string>> Reconciled;

    /// <summary>Unsubscribes from workspace signals and tracked items and clears the local item map.</summary>
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        session.ConnectionChanged -= OnConnectionChanged;
        session.WorkspaceChanged -= OnWorkspaceChanged;
        session.WorkspaceFilesChanged -= OnWorkspaceFilesChanged;
        session.WorkspaceItemScrollRequested -= OnWorkspaceItemScrollRequested;
        session.WorkspaceItemScrollQueried -= OnWorkspaceItemScrollQueried;

        foreach (var item in items.Values.ToArray())
        {
            if (item != null)
            {
                item.OnUserClosed -= OnItemUserClosed;
                item.OnClosed -= OnItemClosed;
                item.LinkClicked -= OnItemLinkClicked;
            }
        }
        items.Clear();
        if (http is IDisposable disposableHttp)
            disposableHttp.Dispose();
    }

    static WorkspaceItem DefaultSpawn(WorkspaceManifestEntry entry, string content)
    {
        var item = WorkspaceItem.SpawnLeftFlank(entry.Title, content, null, FormatItemType(entry.Kind));
        item.SetManifestMetadata(entry.Id, entry.Kind, entry.Source, entry.Revision);
        return item;
    }

    static string FormatItemType(string kind) =>
        string.IsNullOrWhiteSpace(kind) ? "DOCUMENT" : kind.Trim().ToUpperInvariant();

    void OnConnectionChanged(bool connected)
    {
        if (disposed || !connected)
            return;
        _ = Enqueue(ReconcileAsync);
    }

    void OnWorkspaceChanged()
    {
        if (disposed)
            return;
        _ = Enqueue(ReconcileAsync);
    }

    void OnWorkspaceFilesChanged()
    {
        if (disposed || items.Count == 0)
            return;
        _ = Enqueue(ReconcileAsync);
    }

    void OnWorkspaceItemScrollRequested(string id, string direction, float pages)
    {
        if (disposed)
            return;
        _ = Enqueue(() =>
        {
            if (!disposed && TryGetItem(id, out var item))
                item.ScrollBy(direction, pages);
            return Task.CompletedTask;
        });
    }

    void OnWorkspaceItemScrollQueried(string toolCallId, string id)
    {
        if (disposed)
            return;
        _ = Enqueue(async () =>
        {
            if (disposed || !TryGetItem(id, out var item))
                return;
            WorkspaceScrollState? state;
            try
            {
                state = await item.GetScrollStateAsync();
            }
            catch (Exception e)
            {
                AppLog.Warn($"OpenClaw: failed to read scroll state for '{id}' ({e.GetType().Name}): {e.Message}");
                return;
            }
            if (disposed || !state.HasValue)
                return;
            try
            {
                await http.PostScrollStateAsync(toolCallId, state.Value);
            }
            catch (Exception e)
            {
                AppLog.Warn($"OpenClaw: failed to post scroll state for '{id}' ({e.GetType().Name}): {e.Message}");
            }
        });
    }

    async Task ReconcileAsync()
    {
        IReadOnlyList<WorkspaceManifestEntry> manifest;
        try
        {
            manifest = await http.GetManifestAsync();
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: could not fetch workspace manifest ({e.GetType().Name}): {e.Message}");
            return;
        }
        if (disposed)
            return;

        var manifestIds = new HashSet<string>(manifest.Select(e => e.Id));
        var multiWeb = allowMultipleWebsites();
        var activeWebId = multiWeb ? null : manifest.LastOrDefault(e => e.Kind == WebKind)?.Id;
        var effectiveIds = multiWeb
            ? manifestIds
            : new HashSet<string>(manifest.Where(e => e.Kind != WebKind || e.Id == activeWebId).Select(e => e.Id));
        var changed = false;

        if (!multiWeb)
            HandOverWebItem(manifest, activeWebId);

        foreach (var id in items.Keys.ToArray())
        {
            if (!effectiveIds.Contains(id) || items[id] == null)
            {
                CloseLocalItem(id, notify: false);
                changed = true;
            }
        }

        foreach (var entry in manifest)
        {
            if (disposed)
                return;
            if (!multiWeb && entry.Kind == WebKind && entry.Id != activeWebId)
                continue;
            if (await ApplyEntryAsync(entry, multiWeb))
                changed = true;
        }

        if (changed)
            Changed?.Invoke();
        Reconciled?.Invoke(manifestIds);
    }

    // With the Remote Browser (single tab, #214, #310), when a newer web entry becomes the active one,
    // reuse the open local website item instead of respawning. Revision 0 forces a reload on ApplyEntryAsync.
    void HandOverWebItem(IReadOnlyList<WorkspaceManifestEntry> manifest, string activeWebId)
    {
        if (string.IsNullOrEmpty(activeWebId) || items.ContainsKey(activeWebId))
            return;
        var newWeb = manifest.LastOrDefault(e => e.Kind == WebKind && e.Id == activeWebId);
        if (newWeb == null)
            return;
        var oldId = items.Where(kv => kv.Value != null && kv.Value.Kind == WebKind && kv.Key != activeWebId)
            .Select(kv => kv.Key).FirstOrDefault();
        if (oldId == null)
            return;
        var item = items[oldId];
        items.Remove(oldId);
        items[newWeb.Id] = item;
        item.SetManifestMetadata(newWeb.Id, newWeb.Kind, newWeb.Source, 0);
    }

    async Task<bool> ApplyEntryAsync(WorkspaceManifestEntry entry, bool multiWeb)
    {
        if (items.TryGetValue(entry.Id, out var existing) && existing != null)
        {
            if (entry.Revision <= existing.Revision)
            {
                if (entry.Title != existing.Title)
                {
                    existing.SetContent(entry.Title, existing.Content, FormatItemType(entry.Kind));
                    existing.SetManifestMetadata(entry.Id, entry.Kind, entry.Source, existing.Revision);
                    return true;
                }
                return false;
            }

            var (reloaded, updatedContent) = await TryFetchContentAsync(entry, "reload");
            if (!reloaded || disposed || existing == null)
                return false;

            existing.SetContent(entry.Title, updatedContent, FormatItemType(entry.Kind));
            existing.SetManifestMetadata(entry.Id, entry.Kind, entry.Source, entry.Revision);
            return true;
        }

        var (loaded, content) = await TryFetchContentAsync(entry, "load");
        if (!loaded || disposed)
            return false;

        if (!multiWeb && entry.Kind == WebKind)
        {
            foreach (var otherId in items.Where(kv => kv.Value != null && kv.Value.Kind == WebKind).Select(kv => kv.Key).ToList())
                CloseLocalItem(otherId, notify: false);
        }

        var item = spawnItem(entry, content);
        if (item == null)
            return false;
        item.SetManifestMetadata(entry.Id, entry.Kind, entry.Source, entry.Revision);
        item.OnUserClosed += OnItemUserClosed;
        item.OnClosed += OnItemClosed;
        item.TaskToggler = (index, isChecked) => ToggleTaskAsync(item, index, isChecked);
        item.LinkClicked += OnItemLinkClicked;
        items[entry.Id] = item;
        return true;
    }

    async Task<(bool ok, string content)> TryFetchContentAsync(WorkspaceManifestEntry entry, string action)
    {
        if (entry.Kind == WebKind)
        {
            var url = http.GetWebUrl(entry);
            if (url == null)
                AppLog.Warn($"OpenClaw: website item '{entry.Id}' has no web key; update the OpenClaw plugin on the OpenClaw Server.");
            return (url != null, url);
        }
        try
        {
            return (true, await http.GetContentAsync(entry.Source));
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: could not {action} workspace item '{entry.Id}' ({e.GetType().Name}): {e.Message}");
            return (false, null);
        }
    }

    void CloseLocalItem(string id, bool notify = true)
    {
        if (!items.TryGetValue(id, out var existing))
            return;
        items.Remove(id);
        if (existing != null)
        {
            existing.OnUserClosed -= OnItemUserClosed;
            existing.OnClosed -= OnItemClosed;
            existing.LinkClicked -= OnItemLinkClicked;
            existing.Close();
        }
        if (notify)
            Changed?.Invoke();
    }

    // A note that was outdated, or ticked with an answer that does not say its new revision, is reloaded: the manifest has a newer revision of it.
    async Task<TaskToggleResult> ToggleTaskAsync(WorkspaceItem item, int index, bool isChecked)
    {
        TaskToggleResult result;
        try
        {
            result = await http.ToggleTaskAsync(item.Id, index, isChecked, item.Revision);
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: could not tick task {index} of workspace item '{item.Id}' ({e.GetType().Name}): {e.Message}");
            return TaskToggleResult.Failed(e.Message);
        }
        if (result.Outcome == TaskToggleOutcome.Failed)
            AppLog.Warn($"OpenClaw: could not tick task {index} of workspace item '{item.Id}': {result.Error}");
        var reload = result.Outcome == TaskToggleOutcome.Outdated
            || (result.Outcome == TaskToggleOutcome.Ok && result.Revision == TaskToggleResult.UnknownRevision);
        if (reload && !disposed)
            _ = Enqueue(ReconcileAsync);
        return result;
    }

    // A link the user clicked in a note opens as a new website item through the gateway (#341); the next reconcile spawns it.
    void OnItemLinkClicked(WorkspaceItem note, string url)
    {
        if (disposed || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;
        _ = Enqueue(async () =>
        {
            try
            {
                await http.OpenWebItemAsync(uri.Host, url);
            }
            catch (Exception e)
            {
                AppLog.Warn($"OpenClaw: could not open link as website item ({e.GetType().Name}): {e.Message}");
                return;
            }
            await ReconcileAsync();
        });
    }

    void OnItemUserClosed(WorkspaceItem item)
    {
        if (disposed || item == null || string.IsNullOrEmpty(item.Id))
            return;
        var id = item.Id;
        DetachAndRemove(item);
        _ = Enqueue(() => DeleteRemoteAsync(id));
    }

    void OnItemClosed(WorkspaceItem item)
    {
        if (disposed || item == null || string.IsNullOrEmpty(item.Id))
            return;
        DetachAndRemove(item);
    }

    void DetachAndRemove(WorkspaceItem item)
    {
        item.OnUserClosed -= OnItemUserClosed;
        item.OnClosed -= OnItemClosed;
        item.LinkClicked -= OnItemLinkClicked;
        if (items.TryGetValue(item.Id, out var tracked) && ReferenceEquals(tracked, item))
        {
            items.Remove(item.Id);
            Changed?.Invoke();
        }
    }

    async Task DeleteRemoteAsync(string id)
    {
        try
        {
            await http.DeleteItemAsync(id);
        }
        catch (Exception e)
        {
            AppLog.Warn($"OpenClaw: could not delete workspace item '{id}' ({e.GetType().Name}): {e.Message}");
        }
    }

    Task Enqueue(Func<Task> step) => queue = After(queue, step);

    static async Task After(Task previous, Func<Task> step)
    {
        await previous;
        await step();
    }
}
