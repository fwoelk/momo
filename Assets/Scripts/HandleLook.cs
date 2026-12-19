using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Part of the headset's per-scene config seam (XRScene, #100), on the handle of XR Claw's instance of the AgentRoot prefab
/// (#125): replaces the look of the handle with that of Meta's system windows, a short thin bar with a white dot at its left as
/// the user sees it, the dot decorative. The prefab's package stays unchanged: its pieces are hidden, and its grab collider and
/// behavior stay, bigger than the drawn bar. The bar and the dot are flat white elements of a UI Toolkit panel (#276,
/// <c>Assets/UI/HandleLook.uxml</c>, prefab <c>HandleLook</c>) and take no pointer; the workspace items (#211, #283) hang the
/// same prefab below their windows.
/// </summary>
public class HandleLook : MonoBehaviour
{
    // In panel pixels (UiKit.MetersPerPixel each), as the user sees them: the dot at the left, then the bar.
    public const float BarLength = 60, BarThickness = 6, DotSize = 12, Gap = 8;
    public const float TotalWidth = DotSize + Gap + BarLength;

    /// <summary>
    /// Mounts a grab handle on <paramref name="window"/>: a child "Handle" with this look and a collider bigger than the look,
    /// which the caller places and gives to its grab interactable.
    /// </summary>
    public static BoxCollider Mount(Transform window)
    {
        var handle = new GameObject("Handle").transform;
        handle.SetParent(window, false);
        var look = Instantiate(Resources.Load<GameObject>("HandleLook"), handle, false);
        look.name = "Look";
        var collider = handle.gameObject.AddComponent<BoxCollider>();
        collider.size = new Vector3(TotalWidth * 1.4f * UiKit.MetersPerPixel, 36f * UiKit.MetersPerPixel, 0.08f);   // 0.168m x 0.054m x 0.08m
        return collider;
    }

    /// <summary>
    /// Makes <paramref name="window"/>, which has a kinematic Rigidbody, grabbable by <paramref name="handle"/> alone.
    /// </summary>
    public static XRGrabInteractable MakeGrabbable(GameObject window, BoxCollider handle)
    {
        var grab = window.AddComponent<XRGrabInteractable>();
        grab.attachTransform = handle.transform;
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false;
        grab.forceGravityOnDetach = false;
        grab.colliders.Clear();
        grab.colliders.Add(handle);
        // It registered its colliders with the interaction manager when it was added, which may include the window's colliders: again with the handle's only.
        grab.enabled = false;
        grab.enabled = true;
        return grab;
    }

    void Awake()
    {
        foreach (var renderer in GetComponentsInChildren<Renderer>())
            renderer.enabled = false;
        var look = Instantiate(Resources.Load<GameObject>("HandleLook"), transform, false);
        look.name = "Look";
        // Like the windows, a panel is read from its back: turned away from Momo, whose +Z axis points at the user.
        look.transform.localRotation = Quaternion.Euler(0, 180, 0);
    }
}
