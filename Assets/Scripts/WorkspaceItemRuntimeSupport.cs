using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// Runtime support for spawning and testing WorkspaceItems in XR and desktop sessions (#208).
/// Instantiated automatically via [RuntimeInitializeOnLoadMethod] or can be placed directly in XRScene.
/// Spawns a sample item at the user's Left Flank via:
/// - Secondary button on right controller (B button on Quest Touch / XRI simulator).
/// - F8 keyboard shortcut.
/// - Menu: XR Claw > Shared Workspace > Spawn Workspace Item.
/// </summary>
public class WorkspaceItemRuntimeSupport : MonoBehaviour
{
    static WorkspaceItemRuntimeSupport instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoInitialize()
    {
        if (!Application.isPlaying)
            return;

        if (FindAnyObjectByType<WorkspaceItemRuntimeSupport>() == null)
        {
            var go = new GameObject("WorkspaceItemRuntimeSupport");
            go.AddComponent<WorkspaceItemRuntimeSupport>();
            DontDestroyOnLoad(go);
        }
    }

    [Header("Testing Controls")]
    [SerializeField] Key spawnKey = Key.F8;
    [SerializeField] bool spawnOnStart;

    public const float SpawnCooldownSeconds = 0.5f;
    float lastSpawnTime = -10f;

    InputAction spawnAction;
    readonly List<UnityEngine.XR.InputDevice> rightControllers = new List<UnityEngine.XR.InputDevice>();
    bool wasSecondaryPressed;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        // Setup InputSystem action listening to keyboard and right controller secondary button
        spawnAction = new InputAction("SpawnWorkspaceItem", InputActionType.Button);
        spawnAction.AddBinding("<Keyboard>/f8");
        spawnAction.AddBinding("<XRController>{RightHand}/secondaryButton");
    }

    void OnEnable()
    {
        spawnAction?.Enable();
    }

    void OnDisable()
    {
        spawnAction?.Disable();
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
        spawnAction?.Dispose();
    }

    void Start()
    {
        if (spawnOnStart)
        {
            TrySpawnSample();
        }
    }

    void Update()
    {
        bool triggered = false;

        // 1. Check Keyboard F8
        var kb = Keyboard.current;
        if (kb != null && kb[spawnKey].wasPressedThisFrame)
        {
            triggered = true;
        }

        // 2. Check InputSystem action (XRController secondary button)
        if (!triggered && spawnAction != null && spawnAction.WasPressedThisFrame())
        {
            triggered = true;
        }

        // 3. Always update native XR InputDevices tracking each frame for clean edge detection
        bool edgeTriggered = CheckRightControllerSecondaryButtonEdge();
        if (!triggered && edgeTriggered)
        {
            triggered = true;
        }

        if (triggered)
        {
            TrySpawnSample();
        }
    }

    /// <summary>Attempts to spawn a sample workspace item, guarded by a debounce cooldown to prevent double-spawning.</summary>
    public bool TrySpawnSample()
    {
        if (Time.unscaledTime - lastSpawnTime < SpawnCooldownSeconds)
            return false;

        lastSpawnTime = Time.unscaledTime;
        SpawnSample();
        return true;
    }

    /// <summary>Checks whether the right controller secondary button (B button) transitioned from unpressed to pressed this frame.</summary>
    public bool CheckRightControllerSecondaryButtonEdge()
    {
        rightControllers.Clear();
        InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Right | InputDeviceCharacteristics.Controller, rightControllers);
        bool pressed = false;
        for (int i = 0; i < rightControllers.Count; i++)
        {
            if (rightControllers[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool btn) && btn)
            {
                pressed = true;
                break;
            }
        }

        bool wasTriggered = pressed && !wasSecondaryPressed;
        wasSecondaryPressed = pressed;
        return wasTriggered;
    }

    /// <summary>Spawns a sample architectural markdown document at the user's Left Flank.</summary>
    public static WorkspaceItem SpawnSample()
    {
        return WorkspaceItem.SpawnLeftFlank(
            "sample_document.md",
            "# Shared Workspace Architecture\n\nCollaborative document examined in XR.\n\n- Positioned at Left Flank (-25 deg, 1.30m)\n- Look C Accent header & Surface card\n- Re-uses TitleBar and Grab Handle\n- World-pinned by default",
            null,
            "DOCUMENT");
    }
}
