# ADR 0022: Keep the affect state in Unity as a three-timescale PAD engine with the smiley as its single output

* Status: Accepted
* Date: 2026-11-24

## Context
Momo's emotion was static: the smiley changed only when someone moved a slider or picked a category in the Diagnostics tab (spec #244, map #242). Research in `docs/research/` compared WASABI-like architectures with simpler ones. The agent receives the user's voice emotion as a cue (#45), and ADR 0014 left open whether one plugin tool per signal still fits when signals such as the agent's emotion become frequent.

Requirements:
* Emotion lasts and fades: a short-lived reaction, a mood that lingers, and a stable character.
* Face, posture and voice change together, with no new output paths (ADR 0013).
* The maths is testable without waiting minutes.
* No extra LLM round trip.

## Decision
The affect state lives in Unity as a plain C# `AffectEngine`, owned and ticked every frame by the `Pipeline` (Loop 1). It holds three PAD points in [-1, 1]^3:
* the **Temperament T**, the typical point of `trust` in Plutchik's model (read from the emotion model table, ADR 0018) unless the researcher sets another (see the amendment of #264);
* the **Mood M**, which decays to T with a half-life of 600 s;
* the **Current emotion C**, which decays to M with a half-life of 20 s.

An **Impulse(target, w)** moves C from where it is: C ← C + w(target - C), so repeated impulses accumulate and never overshoot the target; it pulls M by 0.15 w (target - M). **Tick** advances M and C in the closed form of the two coupled decays (see the amendment of 2026-11-25 for the formulas). The engine always works in full PAD; Russell's model needs nothing extra because the smiley already shows dominance 0 (ADR 0006).

**The smiley is the single output port.** Each frame the conversation coordinator sets the smiley's destination to C. Posture and the voice style follow the smiley as before, so the three stay in sync. An Artificial impulse fired in the Affect tab is an impulse with w = its intensity (1 at the start), so the face moves there and fades back in about 20 s. Every impulse is logged through `AppLog`.

Later tickets of #244 add the other inputs to the same engine: a low-road resonance with the voice emotion (an impulse weighted per axis by the damping (0.30, 0.30, 0.15), which also pulls M), a high-road `report_emotion` signal tool, and `agent_mood` in the cue.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Full WASABI-style appraisal engine | Needs an appraisal model and many parameters; the agent already appraises the message. |
| Keep the state on the OpenClaw Server, in the agent | Every frame of decay would need a round trip; the face must change within a frame. |
| Several outputs (face, posture and voice each driven by the engine) | Duplicate paths that can disagree; the smiley already drives the other two. |

## Consequences
* Good: one small module with time passed in, unit-tested without waiting.
* Good: face, posture and voice cannot contradict each other.
* Bad: the engine's state is not saved across restarts.
* Bad: the constants are fixed from the literature, not tuned on user-study data.

## Answer to ADR 0014's "when to revisit"
Signals for the agent's emotion (#24) become frequent enough to ask. One direct plugin tool per signal still fits: the emotion signal is another tool of the same kind as `report_user`, read over the WebSocket and handled the same way. No new channel is needed.

## When to revisit
* The constants need tuning from user-study data.
* The mood has to survive restarts or differ per user.

## Amendment 2026-11-25: impulses add up (#252, #254)
Decided while prototyping the Affect tab (#252); implemented by #254. It replaces the impulse rule in the Decision above.
* An **Impulse(target, w)** moves C from where it is: C ← C + w(target - C). Repeated impulses accumulate and never overshoot the target. M is still pulled by 0.15 w (target - M).
* The low-road **resonance** with the voice emotion V is an impulse too, with the per-axis damping d = (0.30, 0.30, 0.15) as its weight: C ← C + d ⊙ (V - C) and M ← M + 0.15 d ⊙ (V - M). It is still ignored when |V| < 0.25.
* **Tick** uses the closed form of the two coupled decays, so the Affect tab's prediction is exact: with x = M - T, y = C - T, k_C = ln 2 / 20 s, k_M = ln 2 / 600 s, after t seconds M = T + x e^(-k_M t) and C = T + y e^(-k_C t) + x k_C / (k_C - k_M) (e^(-k_M t) - e^(-k_C t)).
* Consequence: a new `report_emotion` starts from the current C, not from M, so the face no longer snaps back to the mood with each signal.

#252 renames B, M and E to Temperament, Mood and Current emotion and makes the half-lives settings.

## Amendment 2026-11-25: glossary terms (#261)
The Persona Baseline B is now the **Temperament T** and the Acute Emotion E the **Current emotion C** (GLOSSARY.md), in this ADR and in the code (`AffectEngine.Temperament`, `Current`, `CurrentHalfLife`). The impulse's target, called T before, is written out as *target*. Behaviour is unchanged.

## Amendment 2026-11-25: settable temperament and half-lives, saved settings (#264)
* The **Temperament T** is settable on the Affect tab (clamped to [-1, 1]^3). Setting it moves neither M nor C: they drift to the new T. This replaces "never changes" in the Decision above.
* The half-lives are settable: C's from 2 s to 120 s (default 20 s), M's from 1 min to 60 min (default 10 min), both clamped to their range.
* With Emotional reaction Off, the Affect tab sets C directly, and the smiley follows C in both states.
* The temperament, both half-lives and **Emotional reaction** are saved in `xrclaw.json` (`"affect"`, owned by `XrClawConfig`) and applied when the app starts. Emotional reaction was session-only in #244 (always On at the start); it is now saved, so a study session starts in the configured condition. M and C are still not saved: Momo starts at her temperament.

## Amendment 2026-11-25: the engine owns time and Emotional reaction (#265, #266)
* The engine has a **clock** in engine seconds. `Tick(realSeconds)` advances it by the real time × **Speed** (1× to 60×, default 1×, not saved), or not at all while **Paused**. Speed scales the engine globally, so the face follows the sped-up C.
* **Reacting** (Emotional reaction) is the engine's own state; `Pipeline.EmotionalReaction` delegates to it and keeps its logging and its gating of impulses, resonance and reports. The Pipeline ticks the engine every frame in both states. While On, `Tick` decays M and C in the closed form above; while Off, the clock runs at the selected speed (switching Off ends a pause) and the history is recorded, but nothing decays: C stays where the Affect tab put it. A switch in either direction puts M and C at T, so switching On again restarts the engine from rest.
* `Predict(t)` returns M and C after t engine seconds without impulse, without changing the state. The engine keeps a history of (clock, T, M, C, reacting) for 3600 engine seconds, for the Affect tab's cube and chart.
