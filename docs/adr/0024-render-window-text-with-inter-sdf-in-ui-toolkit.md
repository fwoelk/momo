# ADR 0024: Render window text with Inter SDF in UI Toolkit at render scale 1.5

* Status: Accepted
* Date: 2026-12-01

## Context
ADR 0020 renders all text with TextMeshPro SDF at render scale 1.5. The windows now move to UI Toolkit (#273, spec #274), where text is not TMP: a `UIDocument` panel draws it with the UI Toolkit text engine. The foundation ticket (#275) put the stage icons and status line of the Status window on a world-space `UIDocument` panel and gates the migration: if UI Toolkit text is worse than today, stop and rethink.

Requirements:
* Text of the windows reads as well as the TMP text of ADR 0020 at 0.85 m and 1.30 m.
* The same face as before (Inter).
* No generated font data changes in git when the app or a test runs in the Editor.
* The frame rate stays at the headset's 72 Hz.

## Decision
UI Toolkit panels draw their text with Inter as a dynamic SDF font asset that `PanelFont` makes at runtime (sampling 90, padding 9, atlas 1024x1024, the parameters of ADR 0020) and sets as `unityFontDefinition` on the root element of the panel. The render scale of 1.5 of both URP assets stays. TMP text stays in the windows that are still uGUI, until #284 removes the old window code.

Checked on the Quest 3S on 2026-12-01 (#275): the text of the stage icons and status line, at 0.85 m and 1.30 m, was judged as sharp as the TMP text, and the app runs at 72 Hz (the user's verdict; no stem-edge measurement).

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Font asset as a project asset (`.asset` for UI Toolkit) | The font asset is filled with glyph and kerning data whenever the app or a test runs in the Editor, which changes the file in git every run (ADR 0020). |
| UI Toolkit default font | Not Inter, and not judged for sharpness. |
| Keep TMP text in the windows, UI Toolkit only for the frames | Leaves two text stacks in one window and defeats the migration. |

## Consequences
* Good: windows are authored in UXML and USS and seen in UI Builder, with the same text quality.
* Good: no generated data enters git.
* Bad: until #284 two text paths exist (TMP through `UiKit.AddText`, UI Toolkit through `PanelFont`); only text that sets the font definition uses Inter, so a new panel root must set it.
* Bad: the font asset is made at app start and released on quit (`PanelFont.Release`).

## When to revisit
* A window with much more text than the stage icons (the chat window, #277) looks worse than TMP.
* The frame budget fails at scale 1.5 with the panels.
