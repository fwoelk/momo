using System.Collections;
using AgentMotion;
using UnityEngine;

/// <summary>
/// Part of the headset's per-scene config seam (XRScene, #100): Momo starts in Fixed mode and snaps to her spot in the
/// user's field of view, +25° right of the gaze, 1.3 m away, at eye level (the motion controller's settings), relative to the
/// camera's pose at the start; she does not glide in from where the scene places her. She stays there until the user
/// picks another mode, or <see cref="RoomPlacements"/> brings her back to her placement. A recentre puts her at that spot again (#289).
/// </summary>
public class AgentStartPose : MonoBehaviour
{
    [SerializeField] AgentMotionController motion;

    // Snaps at once, so Momo is never drawn at the place the scene gives her, and again one frame later, when the rig
    // has tracked the camera into its first pose. The spot is the Intelligent mode's target: she is placed there, then
    // her own mode goes on from where she stands.
    IEnumerator Start()
    {
        var camera = Camera.main;   // the controller copes with none: she then keeps the scene's place
        if (camera != null)
            motion.UserCamera = camera.transform;
        motion.SetMode(MotionMode.Fixed);
        PlaceBesideUser();
        yield return null;
        PlaceBesideUser();
    }

    /// <summary>Puts Momo at her spot beside the user, as at the start; her motion mode stays (#289).</summary>
    public void PlaceBesideUser()
    {
        var mode = motion.CurrentMode;
        motion.SetMode(MotionMode.Intelligent);
        motion.SnapToTarget();
        motion.SetMode(mode);
    }
}
