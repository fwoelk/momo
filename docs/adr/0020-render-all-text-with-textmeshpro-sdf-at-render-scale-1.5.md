# ADR 0020: Render all text with TextMeshPro SDF at render scale 1.5

* Status: Superseded by ADR 0024
* Date: 2026-11-19

## Context
Text in XR Claw's windows is soft on the Quest 3S at reading distance (0.85 m to 1.30 m): it looks blurry and low in contrast next to Meta's own windows, such as the Settings window (#205, found in #179). Every window is a world-space canvas made by `UiKit.CreateWindow` with legacy `UnityEngine.UI.Text` and `dynamicPixelsPerUnit = 2`; the eye texture is 1680x1760 per eye at render scale 1.0, MSAA 4x. In #179, `dynamicPixelsPerUnit` of 2 and 4 both fell short. Meta's own windows use OpenXR composition layers, which the compositor samples at panel resolution, so layers were the first candidate.

Requirements:
* Text of the app's windows, and of workspace items later, reads as well as Meta's Settings window at 0.85 m and 1.30 m.
* One window code path in `UiKit`; the desktop scene shows the same windows.
* The frame rate stays stable on the Quest 3S with the full app running, at the headset's 72 Hz.

## Decision
We render all text with TextMeshPro SDF (`TextMeshProUGUI`) and set the render scale of both URP assets (headset and desktop) to 1.5. We do not use composition layers.

Decided in #205 on the headset: the candidates were tried in a throwaway scene with the same sample texts, side by side with Meta's Settings window, and the user chose TMP SDF at scale 1.5. TMP needs a real font file: the built-in `LegacyRuntime.ttf` has none. The candidate that was judged used Inter (SIL OFL). The four faces (regular, italic, semibold, semibold italic) are in `Assets/Resources/Fonts`, and `UiKit` makes their dynamic SDF font assets at runtime (sampling 90, padding 9, atlas 1024x1024), with semibold as TMP's bold. They are not project assets: TMP fills a dynamic font asset with glyph and kerning data whenever the app or a test runs in the Editor (about 130,000 lines each), which would change in git on every run.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| OpenXR composition layers (quad or cylinder) | Not needed: the cheaper candidates passed, so no layer was built. A layer would also need its own texture and input mirroring per window, would not render in the desktop scene (a second code path in `UiKit`), and is limited to a few active layers. |
| Higher `dynamicPixelsPerUnit` on the legacy `Text` (2, 4) | Tried in #179: not enough. |
| Render scale 1.5 or 2.0 with the legacy `Text` alone | Tried in #205; the verdict of each row alone was not recorded, so TMP SDF and scale 1.5 are chosen as the combination that was judged. |

## Consequences
* Good: sharper text at reading distance without a layer; one window code path, and the desktop scene renders the same windows at the same scale.
* Good: SDF text stays crisp at different distances and sizes, which workspace items of many sizes need.
* Bad: scale 1.5 renders about 2.25 times the pixels of scale 1.0. Measured on the Quest 3S on 2026-11-19 with the full app (Momo, voice pipeline, three windows, two workspace items), 90 s: the headset runs at 72 Hz, which is sufficient for XR Claw, so the 90 Hz of the first plan is not required; FPS 71 to 73 with no second below 72, frame time (`CPU&GPU`) 7.9 ms on average and 10.2 ms at most against a budget of 13.9 ms, GPU level 2, 32 °C. 12 of the 90 seconds had stale frames (at most 4 in one second), 2 had one tear. At 90 Hz (budget 11.1 ms) it is not measured and would leave little headroom.
* Bad: every use of legacy `Text` moves to TMP (`UiKit.AddText`, input fields, dropdowns, chips), and the PlayMode tests that read `Text` components have to read TMP.
* Bad: TextMeshPro Essential Resources and real font files enter the project; the font is a choice of the change (Inter was the one judged). The font assets are made at app start instead of being assets, so TMP Settings has no Inter default: only text made by `UiKit.AddText` uses Inter.

## When to revisit
* The frame budget fails at scale 1.5 with the full app: lower the scale, or consider composition layers for windows with the most text.
* A measurement (stem edge width within 20% of Meta's Settings window, and contrast) shows a gap that the user's verdict did not.
* Workspace items show web views or video, where a layer's compositor-side sampling may matter more than for text.
