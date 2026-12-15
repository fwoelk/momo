# ADR 0019: Workspace item placement, styling, and handling

* Status: Accepted; amended 2026-12-03: items follow the status window, and placements are kept across restarts (#289, #222)
* Date: 2026-11-19

## Context
As part of the Shared Workspace initiative (#174), XR Claw needs to present documents, code files, and artifacts produced or examined during collaboration between the user and Momo. Issue #179 explored the fundamental ergonomic and visual questions in XR:
1. Where should newly spawned workspace items appear relative to the user and the agent?
2. How should items look next to Momo's native system windows?
3. How should the user move, resize, pin, and dismiss workspace items?
4. Does standard world-space canvas text remain readable at conversational reading distances?

A throwaway prototype on branch `prototype/179-workspace-items` was evaluated directly on the Meta Quest 3S headset and desktop XR Interaction Simulator to settle these questions empirically.

Requirements:
* Items must appear in comfortable reach and view without occluding Momo or her conversation windows (StatusWindow, ChatWindow, SettingsWindow).
* The visual language and controls must feel native to XR Claw and Meta system UI rather than foreign floating cards.
* Moving and grabbing must be rock-solid, with no gravity drop, physics separation, or unexpected shifts during hover expansion.
* The interaction model must clearly distinguish between documents anchored to the room versus documents following the user.

## Decision
1. **Spatial Placement (Left Flank Mirror)**:
   New workspace items spawn at the **Left Flank**, mirroring Momo's Intelligent Mode resting pose on the right:
   * Horizontal gaze offset: `-25°` (to the user's left).
   * Distance: `1.30m` along the gaze ray, placed at eye/chest level.
   * Orientation: Flat-facing the user, upright with pitch aligned to the horizon.
   * Pinning: Default to **World Pinned** (anchored in room coordinates).

2. **Window Frame Styling (Look C: Accent Header Bar)**:
   Workspace items use Look C framing:
   * Outer card in `UiKit.Colors.Surface` (`#d9dce4`) with `20px` corner radius.
   * Top accent header bar in `UiKit.Colors.Accent` (`#2b2a30`) with white text identifying the item type and filename.
   * Content container in `UiKit.Colors.Card` (`#eceef5`) with dark monospace/prose text (`UiKit.Colors.Text`, `#1d1c22`).

3. **Title Bar Re-use (`TitleBar.cs`)**:
   Workspace items re-use Momo's `TitleBar` in a fixed `44px` slot below the window:
   * **At rest**: A dimmed indicator line (`40px × 3px`, alpha `0.55`).
   * **On hover**: Smoothly widens via `TitleBarHover` into a `260px × 26px` rounded pill with `0.3s` linger.
   * **Layout**:
     - Far left: Vector Size button (`ResizeIcon.png`) cycling Small (`360×420`), Medium (`460×540`), and Large (`580×680`) canvas dimensions.
     - Center: Item filename / title label.
     - Right: Vector Pin button (`PinActiveIcon.png` / `PinInactiveIcon.png`) positioned directly to the left of the Close button (`CloseIcon.png`).

4. **Pinning Metaphor (No Blue)**:
   The pin icon visually communicates anchor state through physical metaphor:
   * **Active (World Pinned)**: Vertical orientation, solid black filled (`UiKit.Colors.Text`), needle invisible (sunken flush into the surface).
   * **Inactive (Following)**: Diagonal orientation (tilted 35°), outline only (unfilled), needle visible sticking out from the base.

5. **Grab Handle Re-use (`HandleLook.cs`)**:
   Below the title bar slot, workspace items re-use Momo's Meta-style handle:
   * Elements: `12px` dot + `8px` gap + `60px × 6px` bar (`80px` total width in `UiKit.Colors.Handle`).
   * Vertical spacing: Separated from the title bar slot by an exact `0.04m` (`26.67px` on canvas) free space gap, matching `HandleBelowStatusWindow.cs`. Because the slot height is fixed, the handle never jumps vertically when the title bar expands or collapses.
   * Physics: Rigged via `XRGrabInteractable` attached to the root kinematic `Rigidbody` (`forceGravityOnDetach = false`), preventing gravity dropping or separation on release.

6. **Legibility & Rendering Finding**:
   World-space Canvas rendering (at both 2 and 4 dynamic pixels/unit) does not reach the crystal-clear text quality of Meta OS system windows at reading distance. A follow-up architecture effort (#205) explores OpenXR Composition Layers and SDF text rendering for production workspace items.

7. **Following (amended 2026-12-03, #222)**:
   An item that is not world pinned follows the status window, not the user's head. It is fixed to the status window, without smoothing of its own: it keeps its offset in every frame, moves with Momo, and turns with her level heading, so it stays upright when she tilts.

8. **Placements across restarts (amended 2026-12-03, #289, headset only)**:
   * **Room**: One saved spatial anchor stands for the room. The poses of Momo and of the world pinned items are stored relative to it, those of following items relative to the status window. Only one room is remembered (#311 covers several). Moving something in another room makes that one the saved room; an item that opens there, or a recentre, does not.
   * **Start**: Momo and the items stay hidden until the anchor is found, for at most 2 s. Without the anchor, Momo starts beside the user and world pinned items at the Left Flank; an anchor found later is ignored until the next start. If Momo's saved spot is more than 5 m from the user, she also starts beside the user.
   * **Recentring**: Momo goes to her start spot beside the user, following items come with her, and her new pose is saved. World pinned items stay where they are in the room.
   * **Sleep**: After a sleep of the headset, Momo and the items are where they were in the room. The headset may move the app's origin when it wakes up; that does not count as a recentre.
   * **Closing**: Closing an item forgets its placement; opened again, it spawns at the Left Flank.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| **Agent Wing placement (+35° right)** | Overcrowds Momo's right side, colliding with ChatWindow and SettingsWindow. |
| **Hand-Off placement (0.85m center)** | Directly blocks the user's forward view and eye contact with Momo. |
| **Personal Desk placement (0.55m, +25° tilt)** | Good for physical poke but uncomfortably close for overview reading, and easily clipped by real physical desks. |
| **Look A (Full Native Surface grey)** | Lacks visual hierarchy for distinguishing multiple open files at a glance. |
| **Look B (Minimal Slate Card)** | Thin borders felt washed out against mixed passthrough backgrounds. |
| **Text-based pin button ("Fixed" / "Follow")** | Visually cluttered inside the compact title pill; pin icon is language-agnostic and faster to parse. |
| **Blue highlight for pinned state** | Unnecessary color noise; black filled sunken needle vs tilted outline provides a stronger physical cue consistent with Momo's monochrome UI palette. |
| **130px bulky handle box plate** | Too visually prominent and covered content when looking upward. |
| **Following the user's head** (until 2026-12-03) | Items left Momo and her windows when the user walked away from her. |
| **Restoring items relative to Momo only** | Needs no anchor, but a world pinned item would move in the room with wherever the app is started. |
| **One spatial anchor per object** | More accurate far from the anchor, but every move creates, saves and erases an anchor, and some may be found while others are not. |
| **Recentring moves world pinned items too** | They would lose their place in the room, which is what pinning is for. |

## Consequences
* Good: Consistent UI architecture across Momo and workspace items: shared `TitleBar.cs`, `TitleBarHover.cs`, and `HandleLook.cs` without code duplication.
* Good: Clear spatial symmetry: Momo on the right (+25°), collaborative workspace items on the left (-25°).
* Good: Predictable handling: identical handle spacing and hover behavior means muscle memory transfers between Momo's window and document items.
* Bad: Canvas text sharpness remains limited until Composition Layer integration (#205) is finalized.
* Bad: With one anchor for the room, small rotation errors grow with the distance from it; the accuracy is to be checked on the headset.
