using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>
/// Starts the XR Interaction Simulator in XRScene when it plays in the Editor, where the XR provider is not loaded (#101).
/// XRI's own automatic start is off (<c>XRDeviceSimulatorSettings</c>), because it would put the simulator into every scene,
/// DesktopScene included. Does what XRI's loader does, except that the simulator belongs to the scene and goes with it.
/// In a player build, the headset's included, it does nothing.
/// </summary>
public class EditorInteractionSimulator : MonoBehaviour
{
#if UNITY_EDITOR
    // Start, not Awake: the simulator looks for the rig and the camera when it is enabled, and by Start the whole scene is awake.
    void Start()
    {
        if (XRInteractionSimulator.instance != null || UnityEngine.XR.XRSettings.isDeviceActive)
            return;   // already there, or a real headset is driving the rig

        // The settings class is internal to XRI; its asset still names the prefab of the imported sample.
        var settings = Resources.Load<ScriptableObject>("XRDeviceSimulatorSettings");
        var prefab = settings != null ? settings.GetType().GetProperty("simulatorPrefab", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(settings) as GameObject : null;
        if (prefab == null)
        {
            AppLog.Warn("XR Interaction Simulator prefab is missing; reimport the XR Interaction Simulator sample of XR Interaction Toolkit.");
            return;
        }

        var simulator = Instantiate(prefab);
        simulator.name = prefab.name;   // without "(Clone)"
    }
#endif
}
