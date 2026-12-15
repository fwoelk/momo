# XR Agent Motion (`de.haw-kiel.de.agent-motion`)

An autonomous, interactive 3D motion and social positioning system for AI-powered conversational XR agents. Designed for **Unity 6** using the **XR Interaction Toolkit (XRI) 3.x**.

---

## 1. Overview

Conversational agents in XR require natural, non-intrusive spatial behaviors. This package provides a complete motion controller—[`AgentMotionController`](Runtime/AgentMotionController.cs)—that seamlessly coordinates three distinct movement modes:

| Motion Mode | Behavior | Best Used For |
| :--- | :--- | :--- |
| **Fixed in World** | Remains completely stationary at a world coordinate. Manual repositioning via the handle updates its permanent world anchor. | Virtual workstations, whiteboards, presentation stages. |
| **Relative to User** | Travels with the user across physical roomscale movement while locking elevation ($Y$) and ignoring head orientation/gaze. Filtered with critically damped springs and a 2mm deadband. | Free exploration where the agent must remain at an arm's reach without spinning when you look around. |
| **Intelligent** | Autonomously maneuvers into the user's social near-periphery (+25° right, 1.3m away at eye level). Uses Reynolds arrival steering with cubic Hermite deceleration, debounce filters, and roll-locked gaze tracking. | Conversational companion mode, active voice assistance, guided walkthroughs. |

---

## 2. Installation

This package is embedded in the XRClaw project (`Packages/de.haw-kiel.de.agent-motion/`), so there is nothing to install. Edit it in place. The former repository `ai/agent-motion` is archived.

---

## 3. Quickstart (1-Minute Setup)

1. Open your XR scene (containing an `XROrigin` or `Camera.main`).
2. Drag **`AgentRoot.prefab`** (from `Packages/XR Agent Motion/Prefabs/` or `Assets/Prefabs/`) into your scene hierarchy.
3. Press **Play**.
4. The agent will automatically bind to `Camera.main.transform` and start in **Fixed** mode. Reach out with an XR controller or simulated hand and grab the handle (`G` key in simulator) to relocate it anywhere.

---

## 4. Customizing the Agent (Replacing Head, Chat Window, and Handle)

The `AgentRoot` prefab is constructed with a clean, decoupled visual hierarchy. You can replace each sub-component without touching the motion controller code:

```
[AgentRoot]                      <-- Rigidbody (Kinematic), XRGrabInteractable, AgentMotionController
   ├── [Agent Head]              <-- Visual head representation (default: Sphere)
   ├── [Chat Window]             <-- Conversational text display (default: Quad facing user)
   └── [Handle]                  <-- Interaction grab zone (SphereCollider registered with XRGrabInteractable)
```

### 4.1 Replacing the Agent Head
The default head is a simple sphere primitive.
1. In your prefab or instance, expand `AgentRoot` and locate the child GameObject **`Agent Head`**.
2. Delete or disable the placeholder sphere.
3. Add your custom 3D model, rigged avatar, or animated character as a child of `AgentRoot`.
4. Set its Transform:
   - `localPosition = (0, 0, 0)`
   - `localRotation = Quaternion.identity`
5. **Important:** Ensure any physics colliders on the head are either removed or placed on a non-interactive layer so they do not block or interfere with the handle grab collider.

### 4.2 Replacing the Chat Window
The default chat window is a Quad positioned in the user's near-periphery on the agent's right side.
1. Locate the child GameObject **`Chat Window`** under `AgentRoot`.
2. Delete or disable the placeholder Quad.
3. Instantiate your custom conversational UI (such as a World-Space Canvas with TextMesh Pro, a curved UI mesh, or animated speech bubbles) as a child of `AgentRoot`.
4. Set its Transform:
   - `localPosition = (-0.35, 0, 0)` (places it comfortably on the right side of the head as viewed by the user)
   - `localRotation`: Ensure your display surface points along **`+Z`** (`AgentRoot.forward`). For a standard Unity Quad, rotate by `180°` around $Y$ (`Quaternion.Euler(0, 180, 0)`). For a World-Space Canvas, keep `localRotation = Quaternion.identity`.
5. Because `AgentMotionController` enforces **`roll = 0.0°`** and clamps pitch to $[-25^\circ, +25^\circ]$, text on this panel will always remain level and readable.

### 4.3 Replacing the Handle
The handle defines where hands and ray interactors can grab the agent.
1. The **`XRGrabInteractable`** component sits on the root `AgentRoot` GameObject.
2. Under `AgentRoot`, the child GameObject **`Handle`** holds the physical collider (`CapsuleCollider`, $r=0.035\text{m}$, $\text{height}=0.18\text{m}$ along the X-axis) and visual grab bar at `localPosition = (0, -0.16, 0)`.
3. To change the handle (e.g., to a physical ring, collar, pedestal, or invisible proximity box):
   - Replace or reshape the collider on `Handle`.
   - Open `AgentRoot`'s inspector, inspect `XRGrabInteractable`, and ensure the new collider is assigned to the **Colliders** list and **Attach Transform** references `Handle` (so grabbing with rays or hands aligns to the handle rather than jumping to the agent head).
4. When a user grabs this handle:
   - `AgentMotionController` detects the grab event, suspends motion algorithms, and lets XRI move the agent with direct 1:1 responsiveness.
   - Releasing the handle automatically zeroes velocity and recalibrates the anchor according to the active mode.

### 4.4 Architectural Decision: Why the Handle is Separated from the Head and Chat Window

A key architectural design question in spatial agent interfaces is: *Why isolate the grab collider onto a dedicated `Handle` GameObject rather than attaching colliders directly to the `Agent Head` or `Chat Window`?*

This separation addresses several fundamental XR UX and engineering challenges:

1. **Elimination of Interaction Contention (Single Responsibility Principle)**:
   - If the physics collider is attached to the `Chat Window` or `Agent Head`, any ray interactor or direct poke intended to click buttons, scroll text, or select options will inadvertently trigger the `XRGrabInteractable`, dragging the entire agent rather than interacting with the UI.
   - By isolating grab collision to `Handle` and registering only that collider with `XRGrabInteractable.colliders`, the chat display and avatar head remain completely available for conversational raycasts, gaze detection, or UI events without grab conflict.

2. **Occlusion-Free Spatial Manipulation**:
   - In XR, grabbing an entity directly by its head or conversational window causes the user's hand, controller model, and ray visualization to occlude the agent's face and chat text.
   - Positioning the handle below the agent ($Y = -0.16\text{m}$, just beneath the 25cm head) ensures that the user's hands remain below their line of sight, allowing continuous visibility of avatar expressions and messages during repositioning.

3. **Spatial Affordance & Horizon OS Standards**:
   - Direct physical manipulation in VR requires unambiguous affordances. Grabbing an agent by its facial mesh or text bubble feels unnatural and semantically confusing.
   - Following modern XR design paradigms (e.g., Meta Quest Horizon OS floating window grab bars and companion anchors), placing a sleek, horizontal pill bar with a glowing central grip accent establishes an immediate, intuitive cue: *"Grab here to reposition me"*.

4. **Decoupled Swappability (Open-Closed Principle)**:
   - By separating `Agent Head`, `Chat Window`, and `Handle` into distinct child GameObjects under `AgentRoot`, developers can swap out the visual avatar (e.g., replacing the primitive sphere with a rigged 3D character or robotic mesh) or replace the chat quad with a custom curved UI canvas without modifying the interaction physics, grab offsets, or motion controllers.

5. **Disproportionate Grab Volume for VR Usability**:
   - Grabbing in VR with motion controllers or far-field ray interactors benefits from a forgiving interaction volume ($18\text{cm} \times 7\text{cm}$ capsule). Placing the collider on a dedicated handle allows the physical hit volume to be sized generously for accessibility while keeping the visual pill bar ($13\text{cm} \times 1.6\text{cm}$) compact, elegant, and minimal.

---

## 5. Developer C# Scripting API

### Switching Modes at Runtime
```csharp
using AgentMotion;
using UnityEngine;

public class ExampleAgentController : MonoBehaviour
{
    [SerializeField] private AgentMotionController _motion;

    public void EnableAutonomousMode()
    {
        // Switch to Intelligent steering
        _motion.SetMode(MotionMode.Intelligent);
    }

    public void PinToWorkstation()
    {
        // Pin stationary at current world transform
        _motion.SetMode(MotionMode.Fixed);
    }

    public void FollowUserLocomotion()
    {
        // Follow horizontal user walking while preserving elevation
        _motion.SetMode(MotionMode.RelativeToUser);
    }
}
```

### Event Hooks
```csharp
void OnEnable()
{
    _motion.OnModeChanged += HandleModeChanged;
    _motion.OnGrabbed += HandleGrabbed;
    _motion.OnReleased += HandleReleased;
}

void OnDisable()
{
    _motion.OnModeChanged -= HandleModeChanged;
    _motion.OnGrabbed -= HandleGrabbed;
    _motion.OnReleased -= HandleReleased;
}

private void HandleModeChanged(MotionMode newMode) => Debug.Log($"Agent Mode: {newMode}");
private void HandleGrabbed() => Debug.Log("User grabbed agent handle");
private void HandleReleased() => Debug.Log("Agent released and anchor recalibrated");
```

---

## 6. Inspector Settings Reference

### Planar Settings (`PlanarSettings`)
- **`smoothTime`** (default: `0.30s`): Critically damped spring follow latency ($2\zeta\omega$).
- **`deadband`** (default: `0.002m` / 2mm): Sub-millimeter tracking noise filter.
- **`teleportThreshold`** (default: `1.50m`): Instant snap distance when user teleports across roomscale boundaries.
- **`followUserYaw`** (default: `false`): When true, matches user torso rotation around vertical axis.

### Intelligent Settings (`IntelligentSettings`)
- **`socialDistance`** (default: `1.30m`): Desired personal distance outside personal space.
- **`gazeOffsetAngle`** (default: `+25.0°`): Rightward angular offset off user gaze vector.
- **`hysteresisDistance`** (`0.50m`) & **`hysteresisAngle`** (`45.0°`): Dual-threshold reaction trigger.
- **`hysteresisDuration`** (default: `1.50s`): Debounce duration before repositioning triggers.
- **`emergencyLeashDistance`** (default: `2.00m`): Bypasses reaction delay if user walks away rapidly.
- **`maxSpeed`** (default: `1.30 m/s`): Human walking speed limit.
- **`maxAcceleration`** (default: `2.00 m/s²`): Steering acceleration limit.
- **`stopRadius`** (`0.03m`) & **`slowingRadius`** (`0.80m`): Cubic Hermite arrival deceleration radii.
- **`maxAngularSpeed`** (default: `90.0°/s`): Smooth rotational tracking rate.

---

## 7. Automated Dependency Verification

The package includes an editor startup validator (**`PackageStartupValidator.cs`**) that runs automatically whenever a project opens:
- Checks if **`com.unity.xr.interaction.toolkit`** is installed.
- Verifies that the installed version satisfies **`>= 3.0.0`** (required for XRI 3 namespaces).
- If missing or outdated, an editor dialog prompts with an **"Install / Update"** button that automatically pulls the recommended version (`3.7.0`) via Unity Package Manager.

