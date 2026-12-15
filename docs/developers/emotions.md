# Emotions

Momo's emotion is one point in the PAD space (pleasure, arousal, dominance, each −1..1 with 0 as neutral; background in [research/emotions.md](../research/emotions.md)). Three things show it: the face, its posture, and the tone of the voice.

## Affect engine

`AffectEngine` holds Momo's emotion as three PAD points on three timescales (ADR 0022).

![Dataflow of the affect engine](img/affect-engine.svg)

*Adapted from the paper ("Momo: An Emotionally Aware XR Tutor").*

Dashed arrows are decay. Without impulses, the mood decays to the temperament with a half-life of 10 minutes, and the current emotion decays to the mood with a half-life of 20 seconds (after ALMA), so the face returns to the mood, not to neutral. The temperament is the typical point of trust unless the researcher sets another. The engine computes the decay in closed form from timestamps, so it does not depend on the frame rate and also runs while the agent is idle.

An impulse with target G and weight w (one value from 0 to 1 per axis) moves the current emotion that fraction of the way towards G, and pulls the mood a smaller fraction (0.15 · w) of the way; each axis is clamped to −1..1. Repeated impulses approach G without overshooting it. Impulses come from two sources:

* **1** Resonance: when voice analysis returns a voice emotion U with ‖U‖ ≥ 0.25, it is an impulse towards U with the weight 0.3 on pleasure and arousal and 0.15 on dominance. Weak estimates are ignored, since a wrong one would make Momo react to an emotion the user did not express. Voice analysis runs on the XR Claw Server, so this happens before the agent answers.
* **2, 3** Feeling first, speaking second: every message carries the voice emotion and Momo's mood. Before the agent writes the reply, it reports an emotion as a category with an intensity (`report_emotion`); the engine looks up the category's PAD point and applies an automatic emotion impulse with the intensity as the weight on all axes. The agent then puts the emotion into words when it is strong or the moment is social.
* **4** The face, the posture and the voice all read the same current emotion, so they agree.

The Affect tab of the settings window shows and steers the engine (temperament, half-lives, impulses by hand, Emotional reaction).

## The smiley

`SmileySphere` shows the emotion as a face. `EmotionSmiley` blends the face from the reference faces in `Assets/Smiley/emotion_faces.json`: the direction of the PAD point decides which face is shown, its distance from neutral how strong the expression is ([ADR 0007](../adr/0007-draw-the-smiley-from-reference-faces-by-direction-and-distance.md)). Each emotion model brings its own reference faces, chosen with the emotion model in the inspector of `EmotionInput` ([ADR 0008](../adr/0008-each-emotion-model-brings-its-own-reference-faces.md)).

`EmotionPosture` adds posture by moving the sphere: every reference face has a reference posture, blended like the faces ([ADR 0013](../adr/0013-every-reference-face-gets-a-posture.md)). The literature behind it is in [research/bodily-emotion-expression.md](../research/bodily-emotion-expression.md).

![Face and posture for the nine emotion categories](img/momo-emotions.png)

*Face and posture (without bob and tremble) for the nine emotion categories; blue circles and dashed lines mark the outline and centre of neutral. From the paper ("Momo: An Emotionally Aware XR Tutor").*

Posture uses eight channels: rise and sink, pitch, approach and withdrawal, yaw, roll, size, bob and tremble. Their directions follow studies of human movement: sad utterances lower the head and happy ones raise it, forward movement marks anger and backward movement fear. So Momo sinks and looks down for sadness, approaches with a lowered chin for anger, rises and bounces for joy, and withdraws and trembles for fear. The studies describe whole bodies; only their direction and relative size are used. Roll has the weakest support and is used sparingly.

A head gesture is a one-off head movement of the sphere, played on top of the posture ([research/head-gestures.md](../research/head-gestures.md)): the agent calls its tool `gesture(name)` (nod, shake or doubt), the Affect tab has a button for each, and `EmotionPosture` adds the rotation of the playing head gesture, from `Resources/Gestures.json`, to that of the posture. The agent's head gesture waits for the voice of its reply (#365); the facial expression and posture do not. Details: the summaries of `GesturePlayer` and `Pipeline.PlayGesture`.

The smiley, its posture and its emotion input make up the visible part of the agent's virtual embodiment, the prefab `Assets/Prefabs/VisibleVirtualEmbodiment.prefab`, so it can be placed in any scene. The sphere sits under the fixed `Smiley` object, which the chat window, the status window and the settings window are anchored to, so they do not move with the posture. The agent's voice (`AgentVoice`, with its `QwenTtsServerTTS`) sits on an object under the sphere in the prefab too, so every scene gets Momo's voice from the embodiment.

For now the emotion is set by hand with `EmotionInput`: in its inspector, or from code with `EmotionSmiley.SetEmotion(v, a, d)`, or `TransitionTo(v, a, d)` for a smooth change.

Details: the summaries of `EmotionSmiley`, `SmileyFaces`, `EmotionPosture` and `EmotionInput`.

## Emotion categories

`IEmotionTranslation` translates between PAD points and the emotion categories of an emotion model, in both directions ([ADR 0006](../adr/0006-translate-between-pad-and-emotion-categories-with-selectable-models.md)). The `EmotionModel` enum has two: `Plutchik` (the default), with his eight primary emotions, and `Russell`, his circumplex in the pleasure–arousal plane with 28 affect words, which ignores dominance. The inspector of `EmotionInput` selects the model. Its Emotion menu below the sliders shows the emotion category closest to the smiley's emotion; picking a category in it moves the smiley to that category's typical point. In code:

```csharp
var translation = EmotionTranslations.Create(EmotionModel.Plutchik);
translation.ToCategory(new Vector3(-0.6f, 0.7f, 0.6f));   // "anger"
translation.TryToPad("fear", out var pad);             // (-0.52, 0.29, -0.42)
```

Details: the summaries of `IEmotionTranslation`, `EmotionTranslations`, `EmotionInput` and `AffectTab`.

The same category and intensity become the TTS style instruction; that path is in [tts.md](tts.md).

## Reference faces and tools

The face parameters are designed with the Python tools in `tools/smiley` (no extra packages; rendering PNGs needs Inkscape):

```sh
python3 tools/smiley/explore.py                   # browser UI with sliders, re-reads the JSON on every change
python3 tools/smiley/smiley.py                    # render the reference faces of both models to Assets/Smiley/Emotions
python3 tools/smiley/smiley.py -0.4 0.6 0         # render the face for one point
python3 tools/smiley/smiley.py -m russell 0.2 0.6 0   # the same with the faces of Russell's model
```

`SmileyRasterizer.cs` is a port of `face_svg` in `smiley.py`; keep both in sync. A test compares the C# output with the PNGs in `Assets/Smiley/Emotions`, so re-render them after changing the JSON or the drawing code.

The launcher icon in `Assets/Icons` is built by `python3 tools/icon/make_icon.py` (needs Inkscape) from `tools/icon/smiley_trust_app.png`, a render of the app's smiley with the trust emotion.
