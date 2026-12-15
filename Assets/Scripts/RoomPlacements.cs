using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AgentMotion;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using SerializableGuid = UnityEngine.XR.ARSubsystems.SerializableGuid;

/// <summary>
/// Part of the headset's per-scene config seam (XRScene, #100): brings Momo and the workspace items back to their
/// placements at the next start, and keeps world pinned items in their place in the room when the user recentres
/// (#289, ADR 0019). One saved spatial anchor stands for the room; only the headset has one, so in the Editor this does nothing.
/// Without the saved anchor (another room, or not found in time) a new one serves for the session. It replaces the saved room
/// once the user moves something; until then the placements of the saved room stay in the file.
/// </summary>
[RequireComponent(typeof(ARAnchorManager))]
public class RoomPlacements : MonoBehaviour
{
    const float LoadLimit = 2f;      // seconds that Momo and the items stay hidden at most
    const float LoadRetry = 0.2f;    // seconds
    const float MaxDistance = 5f;    // meters from the user; farther away, Momo starts beside the user
    // When the headset reports a recentre, some poses are still the old ones; all were new 0.1 s later (measured on a Quest 3S).
    const float SettleTime = 0.2f;
    // The headset may move the app's origin when it wakes up, which looks like a recentre by the user.
    const float WakeTime = 3f;       // seconds

    [SerializeField] OpenClawClient client;
    [SerializeField] AgentMotionController motion;
    [SerializeField] AgentStartPose startPose;

    readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
    readonly HashSet<WorkspaceItem> placed = new HashSet<WorkspaceItem>();
    readonly HashSet<WorkspaceItem> movedInRecentre = new HashSet<WorkspaceItem>();
    ARAnchorManager anchors;
    ARAnchor anchor;
    Placements placements = new Placements();
    Coroutine recentring;
    float wokeAt = float.NegativeInfinity;
    bool loading, adopting, ready;

    static string FilePath => Path.Combine(Application.persistentDataPath, "placements.json");

    IEnumerator Start()
    {
        anchors = GetComponent<ARAnchorManager>();
        if (anchors.subsystem == null)
        {
            enabled = false;
            yield break;
        }
        placements = Placements.Load(FilePath);
        client.Workspace.Reconciled += OnReconciled;

        var view = Camera.main;
        var layers = view.cullingMask;
        var firstRoom = !placements.HasSavedRoom;
        if (!firstRoom)
        {
            view.cullingMask = 0;   // draws nothing, so nothing is seen at a place it then leaves
            LoadRoom();
        }
        // AgentStartPose places Momo in the first two frames.
        yield return null;
        yield return null;
        while (loading)
            yield return null;

        if (anchor != null)
        {
            PlaceMomoInRoom();
        }
        else
        {
            placements.anchorId = "";   // in memory only: the poses in the saved room mean nothing here
            startPose.PlaceBesideUser();
            if (!firstRoom)
                _ = CreateAnchor();   // AdoptRoom creates the first one
        }
        yield return null;   // the status window follows Momo at the end of the frame, and following items need it in place

        view.cullingMask = layers;
        ready = true;
        PlaceItems();
        if (firstRoom)
            AdoptRoom();
        motion.OnReleased += SaveMove;
        SubsystemManager.GetSubsystems(inputs);
        foreach (var input in inputs)
            input.trackingOriginUpdated += OnRecentred;
    }

    void OnDestroy()
    {
        foreach (var input in inputs)
            input.trackingOriginUpdated -= OnRecentred;
    }

    // Before the frame is drawn, so an item that has just been spawned is not seen at the Left Flank first.
    void LateUpdate() => PlaceItems();

    void OnApplicationPause(bool paused)
    {
        if (!ready)
            return;
        if (paused)
        {
            if (recentring == null)
                RecordAll();   // to wake up with everything where it is now
            SaveWanderingMomo();
        }
        else
        {
            wokeAt = Time.realtimeSinceStartup;
            PlaceAgain(woke: true);
        }
    }

    void OnApplicationQuit() => SaveWanderingMomo();

    // In these modes she moves without being released.
    void SaveWanderingMomo()
    {
        if (motion != null && motion.CurrentMode != MotionMode.Fixed)
            Save();
    }

    // Places the items that are new in this session, and records those that have no placement yet.
    void PlaceItems()
    {
        if (!ready || recentring != null)
            return;
        var opened = false;
        foreach (var (id, item) in client.Workspace.Items)
        {
            if (item == null)
                continue;
            var isNew = placed.Add(item);
            if (isNew)
            {
                item.PlacementChanged += () => OnItemMoved(item);
                item.OnUserClosed += closed => Forget(saved => saved == closed.Id);
                item.OnClosed += closed => placed.Remove(closed);
            }
            var saved = placements.Find(id);
            if (saved == null)
            {
                // Newly opened, or the open website item got the id of the next website.
                Record(placements.Add(id), item);
                opened = true;
            }
            else if (isNew)
                Restore(item, saved);
        }
        if (opened)
            Save();
    }

    void Restore(WorkspaceItem item, Placements.Item saved)
    {
        item.SetWindowSize(saved.size);
        if (saved.following)
            item.Follow(saved.pose);
        else if (placements.HasSavedRoom)
            PlaceInRoom(item, saved);
        else
            Record(saved, item);
    }

    void PlaceMomoInRoom()
    {
        var momo = FromRoom(placements.momo);
        if (Vector3.Distance(momo.position, Camera.main.transform.position) <= MaxDistance)
        {
            motion.transform.SetPositionAndRotation(momo.position, momo.rotation);
            motion.SetMode(motion.CurrentMode);   // goes on from the new pose
        }
        else
            startPose.PlaceBesideUser();
    }

    void PlaceInRoom(WorkspaceItem item, Placements.Item saved)
    {
        var pose = FromRoom(saved.pose);
        item.transform.SetPositionAndRotation(pose.position, pose.rotation);
    }

    void Record(Placements.Item saved, WorkspaceItem item)
    {
        saved.size = item.CurrentWindowSize;
        saved.following = !item.IsPinned;
        if (saved.following)
            saved.pose = item.FollowPose;
        else if (anchor != null)
            saved.pose = ToRoom(item.transform);
    }

    // Takes over where everything is now. An item that is not placed yet keeps its saved placement.
    void RecordAll()
    {
        if (anchor == null)
            return;
        placements.momo = ToRoom(motion.transform);
        foreach (var (item, saved) in PlacedItems())
            Record(saved, item);
    }

    IEnumerable<(WorkspaceItem item, Placements.Item saved)> PlacedItems()
    {
        foreach (var (id, item) in client.Workspace.Items)
        {
            var saved = placements.Find(id);
            if (saved != null && item != null && placed.Contains(item))
                yield return (item, saved);
        }
    }

    Pose ToRoom(Transform place) => anchor.transform.InverseTransformPose(new Pose(place.position, place.rotation));

    Pose FromRoom(Pose pose) => anchor.transform.TransformPose(pose);

    // Saving

    void OnItemMoved(WorkspaceItem item)
    {
        if (recentring != null)
            movedInRecentre.Add(item);   // saved at the end of the recentre
        else
            SaveMove();
    }

    // The user moved something: in another room than the saved one, this room becomes the saved one.
    void SaveMove()
    {
        if (recentring != null)
            return;
        RecordAll();   // a recentre needs the new poses, also while the room is not saved
        if (placements.HasSavedRoom)
            Save();
        else
            AdoptRoom();
    }

    // Does nothing while the saved room is another one, and during a recentre, which saves at its end.
    void Save()
    {
        if (!ready || recentring != null || !placements.HasSavedRoom)
            return;
        RecordAll();
        placements.Save(FilePath);
    }

    void OnReconciled(IReadOnlyCollection<string> ids)
    {
        var open = new HashSet<string>(ids);
        Forget(id => !open.Contains(id));
    }

    // Also in the file, which holds the saved room's placements while the user is in another room.
    void Forget(Predicate<string> closed)
    {
        placements.Forget(closed);
        var saved = Placements.Load(FilePath);
        if (saved.Forget(closed))
            saved.Save(FilePath);
    }

    // The anchor

    async void LoadRoom()
    {
        loading = true;
        var from = Time.realtimeSinceStartup;
        StartCoroutine(StopLoading());
        try
        {
            var id = new SerializableGuid(Guid.ParseExact(placements.anchorId, "N"));
            // Right after the start the headset may not have recognised the room yet.
            while (loading)
            {
                var result = await anchors.TryLoadAnchorAsync(id);
                while (loading && result.status.IsSuccess() && result.value.trackingState != TrackingState.Tracking)
                    await Awaitable.NextFrameAsync(destroyCancellationToken);
                if (loading && result.status.IsSuccess())
                {
                    anchor = result.value;
                    AppLog.Log($"Placements: found the room after {Time.realtimeSinceStartup - from:F1} s.");
                    break;
                }
                await Awaitable.WaitForSecondsAsync(LoadRetry, destroyCancellationToken);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            AppLog.Warn($"Placements: could not load the room ({e.GetType().Name}): {e.Message}");
        }
        loading = false;
    }

    IEnumerator StopLoading()
    {
        yield return new WaitForSecondsRealtime(LoadLimit);
        if (loading)
            AppLog.Log($"Placements: did not find the saved room in {LoadLimit} s.");
        loading = false;   // an anchor found later is ignored
    }

    // An anchor for this session; it is found again at the next start only if AdoptRoom saves it.
    async Awaitable CreateAnchor()
    {
        try
        {
            var result = await anchors.TryAddAnchorAsync(new Pose(motion.transform.position, motion.transform.rotation));
            destroyCancellationToken.ThrowIfCancellationRequested();
            // After some errors the headset reports success with an anchor that has no id.
            if (!result.status.IsSuccess() || result.value.trackableId == TrackableId.invalidId)
            {
                AppLog.Warn($"Placements: could not create an anchor ({result.status.statusCode}).");
                return;
            }
            while (recentring != null)
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            anchor = result.value;
            RecordAll();
        }
        catch (OperationCanceledException) { }
    }

    // Makes the room of this session the saved one.
    async void AdoptRoom()
    {
        if (adopting || !ready)
            return;
        adopting = true;
        try
        {
            if (anchor == null)
                await CreateAnchor();
            if (anchor == null)
                return;
            var result = await anchors.TrySaveAnchorAsync(anchor);
            destroyCancellationToken.ThrowIfCancellationRequested();
            if (!result.status.IsSuccess())
            {
                AppLog.Warn($"Placements: could not save the room ({result.status.statusCode}).");
                return;
            }
            // The place of a pinned item that is not open now belongs to the old room.
            placements.items.RemoveAll(saved => !saved.following && !client.Workspace.Items.ContainsKey(saved.id));
            placements.anchorId = result.value.guid.ToString("N");
            Save();
        }
        catch (OperationCanceledException) { }
        finally
        {
            adopting = false;
        }
    }

    // Recentring and waking up

    void OnRecentred(XRInputSubsystem input)
    {
        var sinceWake = Time.realtimeSinceStartup - wokeAt;
        var woke = sinceWake < WakeTime;
        AppLog.Log($"Placements: the origin moved, {(woke ? $"{sinceWake:F1} s after waking up" : "recentred by the user")}.");
        PlaceAgain(woke);
    }

    void PlaceAgain(bool woke)
    {
        if (recentring != null)
            StopCoroutine(recentring);
        recentring = StartCoroutine(Recentre(woke));
    }

    // A recentre moves the app's origin, and everything with it, to the user; the anchor stays in its place in the room.
    // Momo goes to the user with it, but after a sleep of the headset she stays in her place in the room.
    IEnumerator Recentre(bool woke)
    {
        yield return new WaitForSecondsRealtime(SettleTime);
        if (woke && anchor != null)
        {
            var until = Time.realtimeSinceStartup + LoadLimit;
            while (anchor.trackingState != TrackingState.Tracking && Time.realtimeSinceStartup < until)
                yield return null;
            AppLog.Log($"Placements: awake, the anchor is {anchor.trackingState}.");
        }
        foreach (var (item, saved) in PlacedItems())
        {
            if (anchor != null && item.IsPinned && !item.GrabInteractable.isSelected && !movedInRecentre.Contains(item))
                PlaceInRoom(item, saved);
        }
        if (!woke)
            startPose.PlaceBesideUser();
        else if (anchor != null && !motion.IsGrabbed)
            PlaceMomoInRoom();
        yield return null;   // the status window and the following items follow Momo at the end of the frame
        recentring = null;
        if (movedInRecentre.Count > 0)
            SaveMove();
        else if (!woke)
            Save();
        movedInRecentre.Clear();
    }
}

/// <summary>
/// The placements (GLOSSARY.md) as they are saved: the poses of Momo and of world pinned items relative to the anchor of the
/// room, those of following items relative to the status window (<see cref="WorkspaceItem.FollowPose"/>).
/// </summary>
[Serializable]
public class Placements
{
    /// <summary>The placement of one workspace item.</summary>
    [Serializable]
    public class Item
    {
        /// <summary>The item's id in the workspace manifest.</summary>
        public string id;
        /// <summary>Whether the item follows the status window; otherwise it is world pinned.</summary>
        public bool following;
        /// <summary>The size of the item's window.</summary>
        public WorkspaceItem.WindowSize size;
        /// <summary>Relative to the status window if the item is <see cref="following"/>, otherwise to the anchor.</summary>
        public Pose pose;
    }

    /// <summary>The saved anchor of the room, as 32 hex digits; empty without a saved room.</summary>
    public string anchorId = "";
    /// <summary>Momo's pose relative to the anchor.</summary>
    public Pose momo = Pose.identity;
    /// <summary>The placements of the workspace items, one per id.</summary>
    public List<Item> items = new List<Item>();

    /// <summary>Whether the positions belong to a saved room.</summary>
    public bool HasSavedRoom => !string.IsNullOrEmpty(anchorId);

    /// <summary>The placement of the workspace item <paramref name="id"/>, or null.</summary>
    public Item Find(string id) => items.Find(item => item.id == id);

    /// <summary>Adds a placement for the workspace item <paramref name="id"/>, which must not have one yet.</summary>
    public Item Add(string id)
    {
        var item = new Item { id = id, pose = Pose.identity };
        items.Add(item);
        return item;
    }

    /// <summary>Forgets the items whose ids are <paramref name="closed"/>; true if there were any.</summary>
    public bool Forget(Predicate<string> closed) => items.RemoveAll(item => closed(item.id)) > 0;

    /// <summary>The placements in <paramref name="file"/>; empty ones if it is missing or damaged.</summary>
    public static Placements Load(string file)
    {
        try
        {
            if (File.Exists(file))
                return JsonUtility.FromJson<Placements>(File.ReadAllText(file)) ?? new Placements();
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            AppLog.Warn($"{file}: cannot be read ({e.Message}); starting without placements");
        }
        return new Placements();
    }

    /// <summary>Writes the placements to <paramref name="file"/>; a failure is only logged.</summary>
    public void Save(string file)
    {
        try
        {
            File.WriteAllText(file, JsonUtility.ToJson(this, true));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            AppLog.Warn($"{file}: cannot be written ({e.Message})");
        }
    }
}
