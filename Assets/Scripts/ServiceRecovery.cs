using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The headset scene's response to a missing service (#103), where <see cref="ServiceCheck"/> would quit: a lone user in
/// passthrough can't restart the XR Claw Server, and quitting drops them into a black screen. Probes the same services
/// (<see cref="ServiceCheck.FindServices"/>, <see cref="ServiceCheck.FindUnavailableAsync"/>) at the start and every
/// <c>retrySeconds</c>, and while one is unreachable shows a window with a message that names each missing service and how
/// to start it (prefab <c>ServiceRecoveryWindow</c>, a UI Toolkit panel with the Label "Message", #284). When all answer, the window goes away and the check stops. The rest of the app is not blocked meanwhile.
/// The desktop scene has <see cref="ServiceCheck"/> instead; which of the two a scene has is the whole switch.
/// </summary>
public class ServiceRecovery : MonoBehaviour
{
    [Tooltip("Seconds to wait for each service.")]
    [SerializeField] int timeout = 3;
    [Tooltip("Seconds between two checks while a service is missing.")]
    [SerializeField] float retrySeconds = 5;
    [Tooltip("Distance of the message window in front of the user's gaze, in meters.")]
    [SerializeField] float distance = 1.2f;

    /// <summary>The name of the Label in <c>ServiceRecoveryWindow.uxml</c> that shows the message.</summary>
    public const string MessageName = "Message";

    CancellationTokenSource cancel;

    /// <summary>The message window; null until the first message.</summary>
    public Transform Window { get; private set; }

    async void Start()
    {
        cancel = new CancellationTokenSource();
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
        if (Window != null)
            Destroy(Window.gameObject);
    }

    /// <summary>The message for the missing services, each as (name, url, hint): what is missing, the address tried, how to start it, and that it checks again.</summary>
    public static string Message(IEnumerable<(string name, string url, string hint)> missing, int retrySeconds) =>
        "Momo can't reach everything she needs:\n" +
        string.Join("\n", missing.Select(m => $"- {m.name} ({m.url}): not reachable, {m.hint}")) +
        $"\nChecking again every {retrySeconds} seconds.";

    /// <summary>
    /// Checks the <paramref name="services"/> (evaluated again for every check) and calls <paramref name="show"/> with the
    /// <see cref="Message"/> for those that are unreachable, or with null when all answer; repeats every
    /// <paramref name="retrySeconds"/> until all answer, or <paramref name="cancel"/> is set (which throws
    /// <see cref="OperationCanceledException"/>).
    /// </summary>
    public static async Awaitable WatchAsync(Func<IEnumerable<(string name, string url, string hint)>> services, int timeout,
        float retrySeconds, Action<string> show, CancellationToken cancel)
    {
        while (true)
        {
            var current = services().ToList();
            // All probes start before the first is awaited, so the services are checked in parallel.
            var probes = current.Select(s => ServiceCheck.FindUnavailableAsync(new[] { (s.name, s.url) }, timeout)).ToList();
            var missing = new List<(string, string, string)>();
            for (var i = 0; i < probes.Count; i++)
                if ((await probes[i]).Count > 0)
                    missing.Add(current[i]);
            cancel.ThrowIfCancellationRequested();
            if (missing.Count == 0)
            {
                show(null);
                return;
            }
            show(Message(missing, Mathf.CeilToInt(retrySeconds)));
            await Awaitable.WaitForSecondsAsync(retrySeconds, cancel);
        }
    }

    /// <summary>Shows <paramref name="message"/> in a window in front of the user, or hides the window for null.</summary>
    public void Show(string message)
    {
        if (message == null)
        {
            if (Window != null)
                Window.gameObject.SetActive(false);
            return;
        }
        if (Window == null)
        {
            // A scene root, placed in world space: its panel builds its tree whether or not this object is active.
            Window = Instantiate(Resources.Load<GameObject>("ServiceRecoveryWindow")).transform;
            Window.name = "ServiceRecoveryWindow";
        }
        if (!Window.gameObject.activeSelf)
            Place();
        Window.gameObject.SetActive(true);
        // The panel builds its tree when it enables: the text goes in after that.
        var root = Window.GetComponent<UIDocument>().rootVisualElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        root.Q<Label>(MessageName).text = message;
    }

    // In front of the camera's gaze at eye level, facing the user; where the user looks when the message appears.
    void Place()
    {
        var camera = Camera.main;
        if (camera == null)
            return;
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        if (forward == Vector3.zero)
            forward = Vector3.forward;
        Window.position = camera.transform.position + forward * distance;
        Window.rotation = Quaternion.LookRotation(forward);
    }
}
