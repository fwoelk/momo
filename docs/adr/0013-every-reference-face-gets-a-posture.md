# ADR 0013: Every reference face gets a posture

* Status: Accepted (amends ADR 0008); amended 2026-10-20: 14 postures for Plutchik's set (#11).
* Date: 2026-10-16

## Context
Besides its face, the smiley shows the emotion by its posture (`EmotionPosture`): it moves the sphere around the pose it has at start. Until now the posture was computed from the PAD point alone, the same for every emotion model: dominance tilted the face up or down and made it larger or smaller, the mean of pleasure and arousal raised or lowered it, and arousal set how fast and how far it bobbed.

Rendered at the typical points of the emotion categories (#19, #7):

* The posture was nearly invisible: at most 24 mm of rise (sadness), 4° of tilt and 4% of size (joy), and 4 mm of bobbing.
* Plutchik's anger, disgust and fear all sank by 5 to 8 mm; only fear also tilted down, by 3°. Their typical points are close in PAD space (ADR 0006), so no mapping from PAD alone can tell them apart much better.
* With Russell's model the dominance is 0 (ADR 0008), so pitch and size never changed. As the rise followed pleasure plus arousal, "angry" rose by 12 mm, like "tense" and "excited"; "afraid" rose too.
* Every emotion bobbed in the same smooth sine; only its speed and size changed. Nothing trembled in fear, slumped in sadness or leaned in in anger.

ADR 0008 met the same problem for the faces: the two emotion models put the same emotion in different directions, so one mapping cannot be right for both. Each model therefore brings its own reference faces.

The literature on bodily emotion expression (`docs/research/bodily-emotion-expression.md`) gives cues a floating head can show: rise and pitch (up for happy, down for sad), approach and withdrawal (anger forward, fear and disgust backward), turning away (disgust), expansion (joy, anger) and collapse (sadness), movement activity, repetitive vertical movement (elated joy) and trembling (fear).

Requirements:
* The categories of the selected model are recognisable in posture as well, for those with a bodily expression.
* Posture and face never tell different stories.
* The posture stays a subtle undertone to the face, a little stronger than before.
* It can be tuned by eye without recompiling.

## Decision
**Every reference face gets a reference posture**, designed with it for the same direction from neutral: 17 for Plutchik's set and 13 for Russell's. The neutral posture is rest.

**Amended 2026-10-20 (#11).** Plutchik's set has 14 reference postures: three corner faces were dropped with their postures (ADR 0007).

**The posture is blended like the face** (ADR 0007, ADR 0008): weight 1 / θ² over all reference postures of the selected model, scaled by distance / design distance up to 1.5, then limited to the ranges below. `SmileyFaces` does both blends with the same code, from the same `pad` of each entry.

**A posture has ten values**, each a fraction of a maximum set in the inspector of `EmotionPosture`:

| Value | Range | Maximum |
|---|---|---|
| rise | −1..1 | 6 cm |
| pitch (face up or down) | −1..1 | 12° |
| roll (sideways tilt) | −1..1 | 12° |
| yaw (turned away) | −1..1 | 12° |
| scale | −1..1 | 12% |
| approach (towards or away from whoever the face looks at) | −1..1 | 6 cm |
| bob_amplitude | 0..1 | 9 mm |
| bob_frequency | −1..1 | 0.2 to 1.5 Hz |
| bob_bounce (smooth sine to bouncing ball) | 0..1 | |
| tremble | 0..1 | 3 mm, 9 Hz |

The maximums of rise, pitch, size and bobbing are 1.5 times the earlier ones; the new channels start at a comparable size. The data says how an emotion moves, and the inspector says how strongly, so "subtler" or "stronger" is one change in one place.

**Storage.** Each entry of `Assets/Smiley/emotion_faces.json` gets a nested `posture` object, next to its face parameters. `tools/smiley/smiley.py` ignores it.

**Switching the emotion model.** The face changes at once (ADR 0008). The posture glides to the new model's posture over the smiley's transition time instead: a jumping sphere would look like a jolt, not like a different reading of the same emotion.

**Motion.** Bobbing and tremble keep their phase when their speed changes, so they never jump. Bouncing has the period of the sine, sharp at the bottom and round at the top.

This amends ADR 0008: an emotion model now brings reference faces with their postures. "Posture" and "reference posture" are in `GLOSSARY.md`.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Tune the numbers of the mapping from PAD | Anger, disgust and fear lie close in PAD space; Russell's angry would still rise. |
| One posture per emotion category, blended between categories | 8 postures for Plutchik but 28 for Russell, many a few degrees apart; and a second scheme of directions next to that of the faces, so face and posture could disagree. |
| A posture set of its own per model, with other directions than the faces | Two schemes to keep in step. |
| Postures in the C# emotion model classes, next to the typical points | Tuning by eye needs a recompile, and the faces already keep their data in the JSON. |
| Absolute values (cm, degrees) in the JSON | Making all postures subtler would mean editing 30 entries. |
| Postures jump with the face when the model changes | A visible jolt of the sphere. |

## Consequences
* Good: anger approaches and fear withdraws and trembles, in both models; Russell's angry no longer rises.
* Good: face and posture come from the same directions and cannot drift apart.
* Good: the strength of the whole posture is set in one place.
* Bad: 30 more sets of numbers to design and keep, by judgement after the literature; recognition is not tested with subjects.
* Bad: where the faces of a model are sparse, so are the postures: Russell's annoyed, distressed and frustrated (between afraid and distress) withdraw and tremble like fear, and aroused draws back like astonished.
* Bad: anticipation's typical point is close to neutral, so its posture is weak at the typical point, as its face is.
* Bad: the literature is mostly about bodies, not a floating head; rise, approach and size stand in for trunk posture.

## When to revisit
* A posture reads wrongly in use: change its entry in the JSON; for an overall change, the maximums in the inspector.
* Head gestures, one-off movements such as a nod, are added (#7, done: nod, shake and doubt, in `Resources/Gestures.json`): they are not postures and add to them. More head gestures are a new entry in that table and in the plugin tool `gesture`.
* Recognition matters (an evaluation, a publication): test postures with subjects, with and without the face.
