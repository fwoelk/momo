using UnityEngine;

/// <summary>
/// Part of the headset's per-scene config seam (XRScene, #100), on XR Claw's instance of the AgentRoot prefab, whose package
/// stays unchanged: keeps the handle below the status window (#104), by the title bar's slot (#125) plus a gap, so the
/// status window sits between Momo's face and the handle and the hand that grabs the handle does not cover it. Like the status window
/// (which hangs straight down in the world, whatever Momo's pitch) the handle hangs straight down from her, so it stays
/// on the vertical line under the status window when she tilts.
/// </summary>
// After the conversation coordinator (order 200), which places the status window that the handle hangs from.
[DefaultExecutionOrder(201)]
public class HandleBelowStatusWindow : MonoBehaviour
{
    [SerializeField] ConversationCoordinator view;
    [SerializeField] Transform handle;
    [Tooltip("Free space between the title bar's slot below the status window and the handle, in meters.")]
    [SerializeField] float gap = 0.04f;

    // The status window's lower edge is its position; the handle hangs straight down from it, on the status window's vertical line.
    // The slot is the same with the title bar's pill shown or not, so the handle does not jump.
    void LateUpdate() => handle.position = view.StatusWindow.Root.position - Vector3.up * (view.StatusWindow.TitleBar.Height + gap);
}
