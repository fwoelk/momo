using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// A shared workspace item (#208, #209, #210, #211, ADR 0019) presenting code files, documents, artifacts, and websites in XR.
/// Spawns at the Left Flank (-25° horizontal gaze offset, 1.30m, eye/chest level, flat-facing the user)
/// with Look C framing (Surface card, 20px rounded corners, Accent top bar, Card content container).
/// The framing is UI Toolkit (#283), from the prefab <c>WorkspaceItem</c>: its child "Frame" is the window (<see cref="WorkspaceItemView"/>, a
/// UXML template per item type); in the fixed 44px slot below it hangs a title bar (#210, prefab <c>ItemTitleBar</c>) with size cycling, pin
/// toggling, and close; below the title bar slot with an exact 0.04m gap is a Grab Handle (#211) with the look of Momo's (prefab <c>HandleLook</c>).
/// The root is placed by the middle of the window, at world scale 1.
/// Root GameObject has a kinematic Rigidbody with gravity disabled and an XRGrabInteractable for hand/controller manipulation.
/// </summary>
// After the conversation coordinator (order 200), which places the status window that a following item is fixed to (#222).
[DefaultExecutionOrder(201)]
[DisallowMultipleComponent]
public class WorkspaceItem : MonoBehaviour
{
    // Placement geometry (ADR 0019)
    public const float LeftFlankDistance = 1.30f;
    public const float LeftFlankYawAngle = -25.0f;
    public const float OuterCornerRadius = 20.0f;

    public enum WindowSize
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    // Window dimensions (panel pixels)
    public static readonly Vector2 SizeSmall = new Vector2(360, 420);
    public static readonly Vector2 SizeMedium = new Vector2(460, 540);
    public static readonly Vector2 SizeLarge = new Vector2(580, 680);
    public static readonly Vector2 DefaultSize = SizeMedium;

    [Header("Item State")]
    [SerializeField] string itemTitle = "workspace_item.txt";
    [SerializeField] string itemContent = "";
    [SerializeField] string itemType = "DOCUMENT";
    [SerializeField] bool isPinned = true;
    [SerializeField] WindowSize currentSize = WindowSize.Medium;

    [Header("Follow Settings")]
    [SerializeField] Transform followTarget;

    Vector3 followOffset;
    Quaternion followRotation;
    bool hasFollowPose;
    bool closed;
    Vector2 sizePixels = SizeMedium;
    readonly HashSet<int> activePointers = new HashSet<int>();
    static long pointerSequence;

    /// <summary>Manifest identifier assigned by the gateway plugin (#219, ADR 0021).</summary>
    public string Id { get; private set; }
    /// <summary>Manifest content kind (for example <c>markdown</c>, <c>code</c>, <c>text</c>, or <c>web</c>).</summary>
    public string Kind { get; private set; }
    /// <summary>Workspace-relative path or <c>https://</c> URL backing this item's content.</summary>
    public string Source { get; private set; }
    /// <summary>Last applied manifest revision number for this item.</summary>
    public int Revision { get; private set; }

    /// <summary>True while a ray, poke, mouse pointer, or grab interactor is targeting this workspace item (#220, ADR 0021).</summary>
    public bool IsPointedAt => activePointers.Count > 0
        || (GrabInteractable != null && (GrabInteractable.isHovered || GrabInteractable.isSelected));

    /// <summary>Monotonic sequence number of the last time a pointer or grab interactor targeted this item.</summary>
    public long LastPointedSequence { get; private set; }

    public string Title => itemTitle;
    public string Content => itemContent;
    public string ItemType => itemType;

    /// <summary>The item type of a Markdown note, which shows as formatted blocks (#332).</summary>
    public const string MarkdownItemType = "MARKDOWN";
    bool IsMarkdown => itemType == MarkdownItemType;

    public WindowSize CurrentWindowSize
    {
        get => currentSize;
        set => SetWindowSize(value);
    }

    /// <summary>Backward-compatible integer index: 0=Small, 1=Medium, 2=Large.</summary>
    public int SizeIndex => (int)currentSize;

    public bool IsPinned
    {
        get => isPinned;
        set
        {
            if (isPinned != value)
            {
                isPinned = value;
                if (!isPinned)
                    CaptureFollowPose();
                if (TitleBar != null)
                    TitleBar.Pinned = isPinned;
            }
        }
    }

    /// <summary>What a following item keeps its place beside: the status window (#222), or the user's head in a scene without one.</summary>
    public Transform FollowTarget
    {
        get
        {
            if (followTarget != null) return followTarget;
            var statusWindow = FindAnyObjectByType<StatusWindowView>();
            if (statusWindow != null)
                return followTarget = statusWindow.transform.parent;   // the window's root, which is placed; the view is its panel
            if (Camera.main != null) return Camera.main.transform;
            return null;
        }
        set
        {
            followTarget = value;
            if (!isPinned)
                CaptureFollowPose();
        }
    }

    /// <summary>The window: the panel with the card, the top bar and the content (#283).</summary>
    public WorkspaceItemView View { get; private set; }
    /// <summary>The size of the window in panel pixels (<see cref="UiKit.MetersPerPixel"/> each).</summary>
    public Vector2 SizePixels => sizePixels;
    /// <summary>The size of the window in meters; the root is its middle.</summary>
    public Vector2 SizeMeters => sizePixels * UiKit.MetersPerPixel;
    public Rigidbody Rigidbody { get; private set; }
    public TitleBarView TitleBar { get; private set; }
    /// <summary>The website content of a <c>WEB</c> item: the xrwebview Panel in the content area (#214); null for text items.</summary>
    public WebContentView Web { get; private set; }
    /// <summary>The grab handle below the title bar slot: its look and its collider.</summary>
    public Transform Handle { get; private set; }
    public BoxCollider HandleCollider { get; private set; }
    public XRGrabInteractable GrabInteractable { get; private set; }

    public Action<WorkspaceItem> OnClosed;

    /// <summary>An <c>https://</c> link in this note was clicked, with its URL (#341).</summary>
    public event Action<WorkspaceItem, string> LinkClicked;
    /// <summary>Raised when the user closes this item via its title bar close button (#219, ADR 0021).</summary>
    public Action<WorkspaceItem> OnUserClosed;
    /// <summary>
    /// Sends a click on a task item of a markdown note to the gateway, which ticks it in the file (#342): the task's index and the state the
    /// click asks for; set by <see cref="WorkspaceSync"/>. Without it, clicks on task items do nothing.
    /// </summary>
    public Func<int, bool, Task<TaskToggleResult>> TaskToggler;
    /// <summary>Raised when the user has moved, resized, pinned or unpinned this item (#289).</summary>
    public event Action PlacementChanged;

    /// <summary>
    /// Calculates the Left Flank spawn pose mirroring Momo's Intelligent Mode resting position (+25° right):
    /// -25° horizontal gaze yaw offset, 1.30m distance along the gaze ray at eye/chest level, flat-facing user.
    /// </summary>
    public static (Vector3 position, Quaternion rotation) CalculateLeftFlankPose(Vector3 headPosition, Vector3 headForward)
    {
        Vector3 planarForward = Vector3.ProjectOnPlane(headForward, Vector3.up).normalized;
        if (planarForward.sqrMagnitude < 1e-6f)
            planarForward = Vector3.forward;

        Quaternion yawOffset = Quaternion.AngleAxis(LeftFlankYawAngle, Vector3.up);
        Vector3 gazeDirection = yawOffset * planarForward;

        Vector3 position = headPosition + gazeDirection * LeftFlankDistance;
        position.y = headPosition.y;

        Vector3 lookDirection = Vector3.ProjectOnPlane(position - headPosition, Vector3.up).normalized;
        if (lookDirection.sqrMagnitude < 1e-6f)
            lookDirection = planarForward;

        Quaternion rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        return (position, rotation);
    }

    /// <summary>
    /// Calculates the Left Flank spawn pose given the user's head transform.
    /// </summary>
    public static (Vector3 position, Quaternion rotation) CalculateLeftFlankPose(Transform head)
    {
        if (head == null)
            return CalculateLeftFlankPose(Vector3.zero, Vector3.forward);
        return CalculateLeftFlankPose(head.position, head.forward);
    }

    /// <summary>
    /// Spawns a new workspace item at the user's Left Flank pose, automatically resolving Camera.main if head is null.
    /// </summary>
    public static WorkspaceItem SpawnLeftFlank(string title, string content, Transform userHead = null, string itemType = "DOCUMENT")
    {
        if (userHead == null)
        {
            var cam = Camera.main;
            if (cam != null)
                userHead = cam.transform;
        }
        return Spawn(title, content, userHead, itemType);
    }

    /// <summary>
    /// Spawns a new workspace item at the user's Left Flank pose.
    /// </summary>
    public static WorkspaceItem Spawn(string title, string content, Transform userHead, string itemType = "DOCUMENT")
    {
        var (position, rotation) = CalculateLeftFlankPose(userHead);
        return Spawn(title, content, position, rotation, itemType);
    }

    /// <summary>
    /// Spawns a new workspace item at the user's Left Flank pose given head position and forward vector.
    /// </summary>
    public static WorkspaceItem Spawn(string title, string content, Vector3 headPosition, Vector3 headForward, string itemType = "DOCUMENT")
    {
        var (position, rotation) = CalculateLeftFlankPose(headPosition, headForward);
        return Spawn(title, content, position, rotation, itemType);
    }

    /// <summary>
    /// Spawns a new workspace item at explicit world coordinates.
    /// </summary>
    public static WorkspaceItem Spawn(string title, string content, Vector3 worldPosition, Quaternion worldRotation, string itemType = "DOCUMENT")
    {
        var go = Instantiate(Resources.Load<GameObject>("WorkspaceItem"), worldPosition, worldRotation);
        go.name = "WorkspaceItem_" + title;

        var item = go.GetComponent<WorkspaceItem>();
        item.itemTitle = title;
        item.itemContent = content;
        item.itemType = itemType;

        item.BuildUI();
        return item;
    }

    /// <summary>
    /// Builds the Look C framing (the window, the title bar and the grab handle), the kinematic Rigidbody and the XR interaction.
    /// </summary>
    public void BuildUI()
    {
        currentSize = WindowSize.Medium;
        sizePixels = DefaultSize;

        // 1. Kinematic Rigidbody
        Rigidbody = gameObject.AddComponent<Rigidbody>();
        Rigidbody.isKinematic = true;
        Rigidbody.useGravity = false;

        // 2. Look C framing: the window, from the template of the item type (#283)
        View = GetComponentInChildren<WorkspaceItemView>();
        if (itemType == WebContentView.ItemType)
            View.UseWebsiteTree();
        View.Title = itemTitle;
        View.Type = itemType;
        View.SetBody(itemContent, IsMarkdown);
        View.PointerEntered += PointerEntered;
        View.PointerLeft += PointerLeft;
        View.TaskClicked += OnTaskClicked;
        View.LinkClicked += url => LinkClicked?.Invoke(this, url);
        View.Bind();

        // 3. TitleBar mounted in fixed 44px slot below window frame (#210)
        var bar = Instantiate(Resources.Load<GameObject>("ItemTitleBar"), transform, false);
        bar.name = "TitleBar";
        TitleBar = bar.GetComponent<TitleBarView>();
        TitleBar.Title = itemTitle;
        TitleBar.Pinned = isPinned;
        TitleBar.CloseClicked += CloseByUser;
        TitleBar.ResizeClicked += CycleSize;
        TitleBar.PinClicked += TogglePin;
        TitleBar.PointerEntered += PointerEntered;
        TitleBar.PointerLeft += PointerLeft;
        // The cone of a ray at Pin touches the grab handle, which would take the press (#283).
        bar.AddComponent<WindowRayPrecision>().Attach(TitleBar.PointsAtZone);

        // 4. Grab Handle mounted below TitleBar slot with 0.04m gap (#211); the look of Momo's handle, a collider bigger than the look
        Handle = new GameObject("Handle").transform;
        Handle.SetParent(transform, false);
        var look = Instantiate(Resources.Load<GameObject>("HandleLook"), Handle, false);
        look.name = "Look";
        HandleCollider = Handle.gameObject.AddComponent<BoxCollider>();
        HandleCollider.size = new Vector3(HandleLook.TotalWidth * 1.4f * UiKit.MetersPerPixel, 36f * UiKit.MetersPerPixel, 0.08f);   // 0.168m x 0.054m x 0.08m
        HandleCollider.center = Vector3.zero;
        PlaceBelowWindow();

        // 5. XRGrabInteractable on root GameObject (where the kinematic Rigidbody lives), grabbed by the handle only
        GrabInteractable = gameObject.AddComponent<XRGrabInteractable>();
        GrabInteractable.attachTransform = Handle;
        GrabInteractable.movementType = XRBaseInteractable.MovementType.Instantaneous;
        GrabInteractable.throwOnDetach = false;
        GrabInteractable.forceGravityOnDetach = false;
        GrabInteractable.colliders.Clear();
        GrabInteractable.colliders.Add(HandleCollider);
        // It registered its colliders with the interaction manager when it was added, which may include the window's colliders: again with the handle's only.
        GrabInteractable.enabled = false;
        GrabInteractable.enabled = true;
        GrabInteractable.hoverEntered.AddListener(OnGrabHoverEntered);
        GrabInteractable.selectEntered.AddListener(OnGrabSelectEntered);
        GrabInteractable.selectExited.AddListener(OnGrabExited);

        // A website item shows the Panel in the hole of the window (#214). After the grab interactable: it gathers the colliders below the item when it
        // is added, and the page's collider belongs to the page's interactable alone (#288).
        if (itemType == WebContentView.ItemType)
            Web = WebContentView.Attach(this, itemContent);
    }

    // The title bar hangs from the window's lower edge as the status window's does (its panel 4 px below the edge, its zone 16 px), and the
    // handle's middle lies 0.04 m below the title bar slot; both follow the lower edge when the window is resized.
    void PlaceBelowWindow()
    {
        var lowerEdge = -sizePixels.y / 2 * UiKit.MetersPerPixel;
        if (TitleBar != null)
            TitleBar.transform.localPosition = new Vector3(0, lowerEdge - TitleBarView.PanelOffset, 0);
        if (Handle != null)
            Handle.localPosition = new Vector3(0, lowerEdge - TitleBarView.Slot * UiKit.MetersPerPixel - 0.04f, 0);
    }

    /// <summary>Captures the current position and rotation offset relative to the follow target (the status window).</summary>
    public void CaptureFollowPose()
    {
        var target = FollowTarget;
        if (target == null)
            return;

        Vector3 targetPos = target.position;
        Quaternion targetYaw = GetPlanarYaw(target.forward);

        followOffset = Quaternion.Inverse(targetYaw) * (transform.position - targetPos);
        followRotation = Quaternion.Inverse(targetYaw) * transform.rotation;
        hasFollowPose = true;
    }

    /// <summary>The place of a following item relative to the status window's position and level heading.</summary>
    public Pose FollowPose => new Pose(followOffset, followRotation);

    /// <summary>Makes the item follow the status window at <paramref name="offset"/> (a <see cref="FollowPose"/>), and puts it there at once.</summary>
    public void Follow(Pose offset)
    {
        IsPinned = false;
        followOffset = offset.position;
        followRotation = offset.rotation;
        hasFollowPose = true;
        UpdateFollow();
    }

    /// <summary>Puts the item at its place beside the follow target when it is unpinned and not grabbed; it moves with the target as if fixed to it.</summary>
    public void UpdateFollow()
    {
        if (isPinned)
            return;

        if (GrabInteractable != null && GrabInteractable.isSelected)
            return;

        var target = FollowTarget;
        if (target == null)
            return;

        if (!hasFollowPose)
            CaptureFollowPose();

        Quaternion targetYaw = GetPlanarYaw(target.forward);
        transform.SetPositionAndRotation(target.position + targetYaw * followOffset, targetYaw * followRotation);
    }

    void LateUpdate()
    {
        UpdateFollow();
    }

    void OnGrabHoverEntered(HoverEnterEventArgs args) => LastPointedSequence = ++pointerSequence;

    void OnGrabSelectEntered(SelectEnterEventArgs args) => LastPointedSequence = ++pointerSequence;

    void OnGrabExited(SelectExitEventArgs args)
    {
        if (!isPinned)
            CaptureFollowPose();
        PlacementChanged?.Invoke();
    }

    /// <summary>Records the pointer <paramref name="pointerId"/> entering the window or its title bar for <see cref="IsPointedAt"/> tracking.</summary>
    public void PointerEntered(int pointerId)
    {
        activePointers.Add(pointerId);
        LastPointedSequence = ++pointerSequence;
    }

    /// <summary>Removes the pointer <paramref name="pointerId"/> leaving the window or its title bar from <see cref="IsPointedAt"/> tracking.</summary>
    public void PointerLeft(int pointerId) => activePointers.Remove(pointerId);

    void OnDisable() => activePointers.Clear();

    void OnDestroy()
    {
        activePointers.Clear();
        if (GrabInteractable != null)
        {
            GrabInteractable.hoverEntered.RemoveListener(OnGrabHoverEntered);
            GrabInteractable.selectEntered.RemoveListener(OnGrabSelectEntered);
            GrabInteractable.selectExited.RemoveListener(OnGrabExited);
        }
    }

    static Quaternion GetPlanarYaw(Vector3 forward)
    {
        Vector3 planarForward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        if (planarForward.sqrMagnitude < 1e-6f)
            planarForward = Vector3.forward;
        return Quaternion.LookRotation(planarForward, Vector3.up);
    }

    /// <summary>Converts a WindowSize enum value to pixel dimensions.</summary>
    public static Vector2 GetDimensions(WindowSize size) => size switch
    {
        WindowSize.Small => SizeSmall,
        WindowSize.Medium => SizeMedium,
        WindowSize.Large => SizeLarge,
        _ => SizeMedium
    };

    /// <summary>Cycles between Small, Medium, and Large sizes.</summary>
    public void CycleSize()
    {
        currentSize = currentSize switch
        {
            WindowSize.Small => WindowSize.Medium,
            WindowSize.Medium => WindowSize.Large,
            _ => WindowSize.Small
        };
        SetSize(CurrentSizeDelta());
        PlacementChanged?.Invoke();
    }

    /// <summary>Returns the dimensions for the current size.</summary>
    public Vector2 CurrentSizeDelta() => GetDimensions(currentSize);

    /// <summary>Toggles pinned state between true and false.</summary>
    public void TogglePin()
    {
        IsPinned = !IsPinned;
        PlacementChanged?.Invoke();
    }

    /// <summary>Sets the window dimensions via the WindowSize enum.</summary>
    public void SetWindowSize(WindowSize size)
    {
        currentSize = size;
        Resize(GetDimensions(size));
    }

    /// <summary>Sets the window dimensions in panel pixels.</summary>
    public void SetSize(Vector2 size)
    {
        if (size == SizeSmall) currentSize = WindowSize.Small;
        else if (size == SizeMedium) currentSize = WindowSize.Medium;
        else if (size == SizeLarge) currentSize = WindowSize.Large;
        Resize(size);
    }

    // The window's panel, the title bar and the handle below it, and the page of a website item follow the size.
    void Resize(Vector2 size)
    {
        sizePixels = size;
        if (View != null)
            View.SetSize(size);
        PlaceBelowWindow();
        if (Web != null)
            Web.Resize(size);
    }

    /// <summary>Sets the item type displayed in the top bar.</summary>
    public void SetType(string type)
    {
        itemType = type;
        if (View != null)
        {
            View.Type = type;
            View.SetBody(itemContent, IsMarkdown);
        }
    }

    /// <summary>Updates title, body content, and optional item type, updating the title bar as well; the body keeps its scroll position.</summary>
    public void SetContent(string title, string content, string type = null)
    {
        itemTitle = title;
        itemContent = content;
        if (!string.IsNullOrEmpty(type))
            itemType = type;
        if (Web != null)
            Web.Show(content);
        else if (View != null)
        {
            View.Title = title;
            View.SetBody(content, IsMarkdown);
        }
        if (View != null && !string.IsNullOrEmpty(type))
            View.Type = type;
        if (TitleBar != null && (Web == null || !Web.HasPageTitle))
            TitleBar.Title = title;
    }

    /// <summary>Goes back one page in a website item; does nothing for other items (#214).</summary>
    public void GoBack()
    {
        if (Web != null)
            Web.Panel.GoBack();
    }

    /// <summary>Goes forward one page in a website item; does nothing for other items (#214).</summary>
    public void GoForward()
    {
        if (Web != null)
            Web.Panel.GoForward();
    }

    /// <summary>Reloads the page of a website item; does nothing for other items (#214).</summary>
    public void ReloadPage()
    {
        if (Web != null)
            Web.Panel.Reload();
    }

    /// <summary>
    /// Scrolls this workspace item vertically (<c>up</c>, <c>down</c>, <c>top</c>, <c>bottom</c>) by <paramref name="pages"/>
    /// of the visible viewport height (default 0.8, ignored for <c>top</c>/<c>bottom</c>) (#310).
    /// </summary>
    public void ScrollBy(string direction, float pages = 0.8f)
    {
        if (Web != null)
        {
            Web.ScrollBy(direction, pages);
            return;
        }

        if (View == null || !View.Ready)
            return;
        if (!(View.Find(WorkspaceItemView.ContentName) is ScrollView scroll))
            return;

        var viewportHeight = scroll.contentViewport.layout.height;
        var contentHeight = scroll.contentContainer.layout.height;
        if (float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || float.IsNaN(contentHeight) || float.IsInfinity(contentHeight))
            return;
        var maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
        var current = scroll.scrollOffset;
        float nextY;
        switch (direction)
        {
            case "down":
                if (pages <= 0f)
                    return;
                nextY = Mathf.Clamp(current.y + pages * viewportHeight, 0f, maxScroll);
                break;
            case "up":
                if (pages <= 0f)
                    return;
                nextY = Mathf.Clamp(current.y - pages * viewportHeight, 0f, maxScroll);
                break;
            case "top":
                nextY = 0f;
                break;
            case "bottom":
                nextY = maxScroll;
                break;
            default:
                return;
        }

        scroll.scrollOffset = new Vector2(current.x, nextY);
    }

    /// <summary>Queries the vertical scroll state of this workspace item; returns null if unavailable (#310).</summary>
    public Task<WorkspaceScrollState?> GetScrollStateAsync()
    {
        if (Web != null)
            return Web.GetScrollStateAsync(Id ?? "");

        if (View == null || !View.Ready)
            return Task.FromResult<WorkspaceScrollState?>(null);
        if (!(View.Find(WorkspaceItemView.ContentName) is ScrollView scroll))
            return Task.FromResult<WorkspaceScrollState?>(null);

        var viewportHeight = scroll.contentViewport.layout.height;
        var contentHeight = scroll.contentContainer.layout.height;
        if (float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || float.IsNaN(contentHeight) || float.IsInfinity(contentHeight))
            return Task.FromResult<WorkspaceScrollState?>(null);

        var state = WorkspaceScrollState.FromMetrics(Id ?? "", scroll.scrollOffset.y, viewportHeight, contentHeight);
        return Task.FromResult<WorkspaceScrollState?>(state);
    }

    /// <summary>The notice that says a click on a task item came too late: the note changed, was reloaded and has to be ticked again.</summary>
    public const string TaskOutdatedNotice = "The note was outdated, so it was reloaded. Tick the box again.";
    /// <summary>The start of the notice of a click on a task item that failed; the reason follows.</summary>
    public const string TaskFailedNotice = "Could not tick the box: ";
    const float NoticeSeconds = 5;
    bool taskToggleInFlight;
    int noticeVersion;

    // The box flips at once; a failure puts it back and says why. One toggle at a time per item: the next one needs the revision this one returns.
    async void OnTaskClicked(int index, bool isChecked, VisualElement box)
    {
        if (taskToggleInFlight || TaskToggler == null)
            return;
        taskToggleInFlight = true;
        View.Notice = null;
        box.EnableInClassList(MarkdownRenderer.TaskDoneClass, isChecked);

        TaskToggleResult result;
        try
        {
            result = await TaskToggler(index, isChecked);
        }
        catch (Exception e)
        {
            result = TaskToggleResult.Failed(e.Message);
        }
        taskToggleInFlight = false;
        if (this == null)
            return;

        if (result.Outcome == TaskToggleOutcome.Ok)
        {
            // The note keeps the tick, so that building it again (a resize, a reload that keeps its text) shows it.
            itemContent = MarkdownRenderer.WithTask(itemContent, index, isChecked);
            View.SetBody(itemContent, IsMarkdown);
            // An unknown revision stays as it is: the reload that WorkspaceSync queued sets it.
            if (result.Revision != TaskToggleResult.UnknownRevision)
                Revision = result.Revision;
            return;
        }
        // The note may have been built again while the request was out: the box to put back is the one that is shown now.
        View.TaskBox(index)?.EnableInClassList(MarkdownRenderer.TaskDoneClass, !isChecked);
        ShowNotice(result.Outcome == TaskToggleOutcome.Outdated ? TaskOutdatedNotice : TaskFailedNotice + result.Error);
    }

    async void ShowNotice(string text)
    {
        var version = ++noticeVersion;
        View.Notice = text;
        await Awaitable.WaitForSecondsAsync(NoticeSeconds);
        if (this != null && version == noticeVersion)
            View.Notice = null;
    }

    /// <summary>Updates the workspace manifest metadata tracked for this item (#219, ADR 0021).</summary>
    public void SetManifestMetadata(string id, string kind, string source, int revision)
    {
        Id = id;
        Kind = kind;
        Source = source;
        Revision = revision;
    }

    /// <summary>Dismisses and cleanly destroys the workspace item without marking it as a user-initiated close.</summary>
    public void Close()
    {
        if (closed)
            return;
        closed = true;
        OnClosed?.Invoke(this);
        if (gameObject != null)
            Destroy(gameObject);
    }

    // Invoked by the title bar close button so WorkspaceSync can send a silent DELETE to the gateway plugin.
    void CloseByUser()
    {
        if (closed)
            return;
        OnUserClosed?.Invoke(this);
        Close();
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("XR Claw/Shared Workspace/Spawn Workspace Item %#w")]
    public static void MenuSpawnWorkspaceItem()
    {
        if (Application.isPlaying)
        {
            var item = WorkspaceItemRuntimeSupport.SpawnSample();
            Debug.Log($"[WorkspaceItem] Spawned '{item.Title}' at {item.transform.position}");
        }
        else
        {
            Debug.LogWarning("[WorkspaceItem] Workspace items can only be spawned in Play mode.");
        }
    }
#endif
}
