#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine.Android;
#endif
using UnityEngine;

/// <summary>How a permission request ended: still waiting for the user, granted, or denied (#290 US12, #165).</summary>
public enum PermissionState { Pending, Granted, Denied }

/// <summary>The microphone permission answer, which <see cref="MicrophoneInput"/> waits for at start (#290 US12, #165).</summary>
public sealed class MicrophonePermission
{
    /// <summary>Pending until the user answers the prompt; granted or denied then.</summary>
    public PermissionState State { get; private set; } = PermissionState.Pending;

    /// <summary>Records the user's answer.</summary>
    public void Decide(bool granted) => State = granted ? PermissionState.Granted : PermissionState.Denied;
}

/// <summary>
/// Asks for the headset camera and microphone permissions at app start, before the AR camera starts (#293, ADR 0025).
/// The AR camera checks <c>horizonos.permission.HEADSET_CAMERA</c> only when its subsystem starts, so a permission
/// granted after that takes effect at the next start, not by restarting the camera. Denied, the headset answers looks
/// with "camera off". The microphone waits for the answer here instead of reading it before the user has tapped Allow
/// (#290 US12, #165).
/// </summary>
static class HeadsetPermissions
{
    /// <summary>The camera permission the Meta OpenXR camera feature declares for the headset.</summary>
    public const string CameraPermission = "horizonos.permission.HEADSET_CAMERA";

    /// <summary>The microphone permission's answer; <see cref="MicrophoneInput"/> waits for it instead of reading it.</summary>
    internal static readonly MicrophonePermission Microphone = new MicrophonePermission();

    // Before the scene: the AR camera and the microphone start when the scene loads.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Request()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var missing = new List<string>();
        if (!Permission.HasUserAuthorizedPermission(CameraPermission))
            missing.Add(CameraPermission);
        if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            missing.Add(Permission.Microphone);
        else
            Microphone.Decide(true);
        if (missing.Count == 0)
            return;

        var callbacks = new PermissionCallbacks();
        callbacks.PermissionGranted += name =>
        {
            AppLog.Log($"Permission granted: {name}");
            if (name == Permission.Microphone)
                Microphone.Decide(true);
            if (name == CameraPermission)
                AppLog.Log("Camera: a grant after the AR camera started takes effect at the next app start");
        };
        callbacks.PermissionDenied += name =>
        {
            if (name == Permission.Microphone)
                Microphone.Decide(false);
            AppLog.Warn($"Permission denied: {name}; looks and the microphone stay off");
        };
        callbacks.PermissionDeniedAndDontAskAgain += name =>
        {
            if (name == Permission.Microphone)
                Microphone.Decide(false);
            AppLog.Warn($"Permission denied for good: {name}; allow it in Meta Quest system settings");
        };
        try
        {
            Permission.RequestUserPermissions(missing.ToArray(), callbacks);
        }
        catch (Exception e)
        {
            Microphone.Decide(false);
            AppLog.Error("Permissions: the request failed: " + e.Message);
        }
#else
        Microphone.Decide(true);
#endif
    }
}
