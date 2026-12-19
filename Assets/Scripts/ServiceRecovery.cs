using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// The headset scene's response to a missing service (#103), where <see cref="ServiceCheck"/> would quit: a lone user in
/// passthrough can't restart the XR Claw Server, and quitting drops them into a black screen. Probes the same services
/// (<see cref="ServiceCheck.FindServices"/>, <see cref="ServiceCheck.FindUnavailableAsync"/>) at the start and every
/// <c>retrySeconds</c>, and while one is unreachable shows a window that names each missing service and how to start it
/// (prefab <c>ServiceRecoveryWindow</c>, a UI Toolkit panel, #284). The window appears in front of the user once the head is
/// tracked, is moved by the grab handle below it and returns in front after a recentre (#408). When all answer, it goes away;
/// the check goes on, so the window comes back when a service stops later. The rest of the app is not blocked meanwhile.
/// The desktop scene has <see cref="ServiceCheck"/> instead; which of the two a scene has is the whole switch.
/// </summary>
public class ServiceRecovery : MonoBehaviour
{
    [Tooltip("Seconds to wait for each service.")]
    [SerializeField] int timeout = 3;
    [Tooltip("Seconds between two checks while a service is missing.")]
    [SerializeField] float retrySeconds = 5;
    [Tooltip("Distance of the message window in front of the user's gaze, in meters.")]
    [SerializeField] float distance = 0.9f;

    const float HandleGap = 0.04f;   // between the window's lower edge and the handle's middle, in meters
    const float SettleTime = 0.2f;   // for the camera to take its pose after a recentre, in seconds

    readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
    CancellationTokenSource cancel;
    XRGrabInteractable grab;
    ServiceRecoveryView view;
    bool placed;

    /// <summary>The message window; null until the first message.</summary>
    public Transform Window { get; private set; }

    async void Start()
    {
        cancel = new CancellationTokenSource();
        SubsystemManager.GetSubsystems(inputs);
        foreach (var input in inputs)
            input.trackingOriginUpdated += OnRecentred;
        try
        {
            await WatchAsync(ServiceCheck.FindServices, timeout, retrySeconds, Show, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            // the scene ended
        }
    }

    void OnDestroy()
    {
        cancel?.Cancel();
        foreach (var input in inputs)
            input.trackingOriginUpdated -= OnRecentred;
        if (Window != null)
            Destroy(Window.gameObject);
    }

    async void OnRecentred(XRInputSubsystem input)
    {
        try
        {
            await Awaitable.WaitForSecondsAsync(SettleTime, cancel.Token);
            PlaceAgain();
        }
        catch (OperationCanceledException)
        {
            // the scene ended
        }
    }

    /// <summary>Puts the window in front of the user again, also after it was moved: after a recentre.</summary>
    public void PlaceAgain() => placed = false;

    /// <summary>
    /// Checks the <paramref name="services"/> (evaluated again for every check) and calls <paramref name="show"/> with those
    /// that are unreachable, each as (name, url, hint), or with null when all answer; repeats every
    /// <paramref name="retrySeconds"/> until all answer, or <paramref name="cancel"/> is set (which throws
    /// <see cref="OperationCanceledException"/>).
    /// </summary>
    public static async Awaitable WatchAsync(Func<IEnumerable<(string name, string url, string hint)>> services, int timeout,
        float retrySeconds, Action<IReadOnlyList<(string name, string url, string hint)>> show, CancellationToken cancel)
    {
        while (true)
        {
            var current = services().ToList();
            // All probes start before the first is awaited, so the services are checked in parallel.
            var probes = current.Select(s => ServiceCheck.ProbeUnavailableAsync(new[] { (s.name, s.url) }, timeout)).ToList();
            var missing = new List<(string, string, string)>();
            for (var i = 0; i < probes.Count; i++)
            {
                var failures = await probes[i];
                if (failures.Count > 0)
                {
                    var service = current[i];
                    var failure = failures[0];
                    missing.Add(failure.IsTlsError
                        ? (service.name, service.url, failure.Detail)
                        : service);
                }
            }
            cancel.ThrowIfCancellationRequested();
            show(missing.Count == 0 ? null : missing);
            await Awaitable.WaitForSecondsAsync(retrySeconds, cancel);
        }
    }

    /// <summary>
    /// Shows the <paramref name="missing"/> services in the window, or hides it for null. The sentence how to start the XR Claw
    /// Server, shared by the hints (<see cref="ServiceCheck.StartServices"/>), stands once below the services.
    /// </summary>
    public void Show(IReadOnlyList<(string name, string url, string hint)> missing)
    {
        if (missing == null)
        {
            if (Window != null)
                Window.gameObject.SetActive(false);
            return;
        }
        if (Window == null)
            Build();
        Window.gameObject.SetActive(true);
        // The panel builds its tree when it enables: the content goes in after that.
        view.Show(missing, Mathf.CeilToInt(retrySeconds));
        UpdatePlacement();
    }

    // A scene root, placed in world space: its panel builds its tree whether or not this object is active. The panel is a child,
    // beside the handle: a panel below another one in the hierarchy is drawn inside it.
    void Build()
    {
        Window = new GameObject("ServiceRecoveryWindow").transform;
        view = Instantiate(Resources.Load<GameObject>("ServiceRecoveryWindow"), Window, false).GetComponent<ServiceRecoveryView>();
        placed = false;
        var body = Window.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var handle = HandleLook.Mount(Window);
        grab = HandleLook.MakeGrabbable(Window.gameObject, handle);
        grab.trackRotation = false;   // the window stays upright; UpdatePlacement turns it to the user
    }

    void LateUpdate() => UpdatePlacement();

    // Gives the window its place, turns it to the user while held, and hangs the handle below it.
    void UpdatePlacement()
    {
        if (Window == null || !Window.gameObject.activeSelf)
            return;
        var camera = Camera.main;
        if (!placed)
            placed = Place(camera);
        else if (grab.isSelected && camera != null)
            Face(Window.position - camera.transform.position);
        // Not seen before it has its place.
        view.Visible = placed;
        grab.attachTransform.localPosition = Vector3.down * (view.Height / 2 + HandleGap);
        grab.attachTransform.gameObject.SetActive(placed);
    }

    // In front of the camera's gaze at eye level. Until the headset is tracked, the camera still lies at its origin, on the floor.
    bool Place(Camera camera)
    {
        if (camera == null || camera.transform.localPosition == Vector3.zero)
            return false;
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        if (forward == Vector3.zero)
            forward = Vector3.forward;
        Window.position = camera.transform.position + forward * distance;
        Face(forward);
        return true;
    }

    // Upright, its forward away from the user: a panel is read from its back.
    void Face(Vector3 away)
    {
        away.y = 0;
        if (away != Vector3.zero)
            Window.rotation = Quaternion.LookRotation(away);
    }
}
