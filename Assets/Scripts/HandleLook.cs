using UnityEngine;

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
