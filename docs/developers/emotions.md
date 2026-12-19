# Emotions

Momo's emotion is one point in PAD space: pleasure, arousal, dominance, each −1..1, 0 neutral ([background](../research/emotions.md)). Face, posture and voice all show that one point, so they always agree.

## Affect engine

`AffectEngine` keeps three PAD points on three timescales ([ADR 0022](../adr/0022-keep-the-affect-state-in-a-three-timescale-pad-engine-with-the-smiley-as-output.md)).

![Dataflow of the affect engine](img/affect-engine.svg)

*Adapted from the paper. Dashed arrows are decay.*

| Point | Decays to | Half-life |
| --- | --- | --- |
| current emotion | mood | 20 s |
| mood | temperament | 10 min |
| temperament | — | set by the researcher; default the typical point of trust |

So the face returns to the mood, not to neutral (after ALMA). Decay is computed in closed form from timestamps: independent of frame rate, and running while the agent is idle.

**Impulses.** An impulse with target G and per-axis weight w (0..1) moves the current emotion that fraction of the way to G and the mood 0.15 · w of the way; each axis is clamped to −1..1, so repeated impulses approach G without overshoot. The figure's flows:

| | Source | Impulse |
| --- | --- | --- |
| 1 | **Resonance**: voice analysis returns a voice emotion U with ‖U‖ ≥ 0.25 | towards U, weight 0.3 on pleasure and arousal, 0.15 on dominance. Weaker estimates are ignored: a wrong one would make Momo react to a feeling nobody showed. Happens before the agent answers. |
| 2, 3 | **Feeling first, speaking second**: each message carries the voice emotion and Momo's mood; before replying, the agent calls `report_emotion(category, intensity)` | towards the category's PAD point, weight = intensity on all axes. The agent puts the feeling into words when it is strong or the moment is social. |
| 4 | face, posture and voice read the current emotion | — |

The Affect tab shows and steers the engine (temperament, half-lives, manual impulses, Emotional reaction).

## The smiley

`EmotionSmiley` on `SmileySphere` blends reference faces from `Assets/Smiley/emotion_faces.json`: the direction of the PAD point picks the face, its distance from neutral the strength ([ADR 0007](../adr/0007-draw-the-smiley-from-reference-faces-by-direction-and-distance.md)). Each emotion model brings its own faces, chosen in the inspector of `EmotionInput` ([ADR 0008](../adr/0008-each-emotion-model-brings-its-own-reference-faces.md)).

![Face and posture for the nine emotion categories](img/momo-emotions.png)

*Face and posture (without bob and tremble) for the nine categories; blue circles and dashed lines mark neutral's outline and centre. From the paper.*

**Posture.** `EmotionPosture` moves the sphere; every reference face has a reference posture, blended the same way ([ADR 0013](../adr/0013-every-reference-face-gets-a-posture.md)). Eight channels: rise/sink, pitch, approach/withdraw, yaw, roll, size, bob, tremble. Directions follow studies of human movement ([research](../research/bodily-emotion-expression.md)): Momo sinks and looks down in sadness, approaches chin-down in anger, rises and bounces in joy, withdraws and trembles in fear. Only direction and relative size are taken from whole-body studies; roll, the weakest-supported, is used sparingly.

**Head gestures.** `gesture(name)` (nod, shake, doubt) plays a one-off head movement from `Resources/Gestures.json` on top of the posture ([research](../research/head-gestures.md)); the Affect tab has a button for each. The agent's gesture waits for the voice of its reply; face and posture do not. Details: `GesturePlayer`, `Pipeline.PlayGesture`.

**The prefab.** Smiley, posture, emotion input and the voice (`AgentVoice` with `QwenTtsServerTTS`, on an object under the sphere) form `Assets/Prefabs/VisibleVirtualEmbodiment.prefab`, so any scene gets all of Momo. The sphere sits under the fixed `Smiley` object, which the windows anchor to, so they do not move with the posture.

**By hand**: the inspector of `EmotionInput`, or `EmotionSmiley.SetEmotion(v, a, d)` / `TransitionTo(v, a, d)` for a smooth change. Details: `EmotionSmiley`, `SmileyFaces`, `EmotionPosture`, `EmotionInput`.

## Emotion categories

`IEmotionTranslation` converts between PAD points and an emotion model's categories, both ways ([ADR 0006](../adr/0006-translate-between-pad-and-emotion-categories-with-selectable-models.md)). `EmotionModel` has `Plutchik` (default, eight primary emotions) and `Russell` (circumplex, 28 affect words, ignores dominance).

```csharp
var translation = EmotionTranslations.Create(EmotionModel.Plutchik);
translation.ToCategory(new Vector3(-0.6f, 0.7f, 0.6f));   // "anger"
translation.TryToPad("fear", out var pad);                // (-0.52, 0.29, -0.42)
```

The Emotion menu in `EmotionInput`'s inspector shows the nearest category; picking one moves the smiley to its typical point. The same category and intensity become the [voice's style instruction](tts.md).

## Designing faces

The face parameters are designed with `tools/smiley` (plain Python; PNG rendering needs Inkscape):

```sh
python3 tools/smiley/explore.py                       # browser UI with sliders, re-reads the JSON live
python3 tools/smiley/smiley.py                        # render both models' reference faces to Assets/Smiley/Emotions
python3 tools/smiley/smiley.py -0.4 0.6 0             # one point
python3 tools/smiley/smiley.py -m russell 0.2 0.6 0   # one point, Russell's faces
```

> [!IMPORTANT]
> `SmileyRasterizer.cs` ports `face_svg` from `smiley.py`; keep them in sync. A test compares the C# output with the PNGs in `Assets/Smiley/Emotions`, so re-render after changing the JSON or the drawing code.

The launcher icon (`Assets/Icons`) comes from `python3 tools/icon/make_icon.py` (Inkscape), a render of the smiley in trust (`tools/icon/smiley_trust_app.png`).
