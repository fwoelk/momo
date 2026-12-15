# ADR 0008: Each emotion model brings its own reference faces

* Status: Accepted; amended by ADR 0013 (every reference face gets a posture); amended 2026-10-20: Plutchik's set has 14 faces (#11).
* Date: 2026-10-14

## Context
ADR 0007 draws the smiley from 17 reference faces: neutral, eight faces for Plutchik's emotion categories and the eight corner faces. It requires that the face depends on the PAD point only, not on the emotion model: an emotion has one face.

With Russell's model selected (ADR 0006) the faces do not fit the emotion categories. Rendered at the typical points of his 28 emotion categories:

* The emotion categories of high arousal and neutral pleasure (tense, alarmed, angry) look bland or half smiling.
* Afraid and annoyed look almost neutral.
* Miserable looks disgusted.
* No emotion category of low arousal looks sleepy.

The cause is not the drawings. The two emotion models disagree about where an emotion lies in PAD space:

| Plutchik | Russell | Angle between the two directions |
|---|---|---|
| anger | angry | 60° |
| fear | afraid | 47° |
| surprise | astonished | 37° |
| joy | happy | 32° |
| sadness | sad | 23° |

Different emotion categories also share a direction: Plutchik's disgust is 10° from Russell's "miserable", surprise 9° from "delighted". One set of faces cannot be right for both models: a face that is right for Plutchik's anger appears 60° away from where Russell's "angry" lies.

Russell's model has a second property that Plutchik's lacks: it has no dominance. Its emotion categories lie on a circle in the plane of pleasure and arousal.

## Decision
**Each emotion model brings its own set of reference faces.** The emotion stays a PAD point. The emotion model decides both how it is named and how it is shown. This supersedes the first requirement of ADR 0007; the rest of ADR 0007 stands, and its 17 faces are now the set of Plutchik's model. **Amended 2026-10-20 (#11):** three corner faces were dropped (ADR 0007), so Plutchik's set has 14 faces.

**The smiley owns the emotion model.** Until now only the panel knew the selected model. It becomes a setting of the smiley, and the Categories menu of the panel changes it. One setting decides words and faces, so they cannot drift apart. When the model changes, pleasure and arousal stay and the face changes at once, without a morph: the emotion did not move.

**Russell's set** has 13 reference faces: neutral, eight for the sectors of his circle and four for single emotion categories.

* The eight sectors are those into which Russell's subjects sorted his emotion categories (ADR 0006). They lie at steps of 45° on the circle:

  | Angle | Sector | Face |
  |---|---|---|
  | 0° | pleasure | closed smile, relaxed eyes |
  | 45° | excitement | brows raised, eyes wide, broad open smile |
  | 90° | arousal | brows slanting inwards, eyes open, mouth closed and slightly down |
  | 135° | distress | brows nearly level with the inner ends slightly up, eyes wide, mouth closed and turned down |
  | 180° | misery | inner brow ends up, mouth strongly down |
  | 225° | depression | inner brow ends up, drooping lids, slack downturned mouth |
  | 270° | sleepiness | eyes closed, small flat mouth |
  | 315° | contentment | half closed eyes, soft smile |

* Four emotion categories get a face of their own, at their angle (ADR 0006), because the blend of the sector faces does not show them:

  | Angle | Emotion category | Face | Why |
  |---|---|---|---|
  | 69.8° | astonished | brows raised and arched, eyes very wide, round open mouth | between excitement and arousal it keeps a smile |
  | 99.4° | angry | brows lowered in a V, eyes narrowed, mouth closed and down | the circle has no dominance to tell anger from alarm |
  | 118.6° | afraid | the drawing of Plutchik's fear | nothing between 90° and 135° carries fear |
  | 240.5° | bored | level brows, half closed lids, flat mouth slanted to one side | between depression and sleepiness it looks sad |

**Russell's model fixes dominance at zero.** While it is selected, the dominance of the smiley is 0, whatever is set, and the Dominance slider of the panel is disabled. Face, posture and voice therefore all show an emotion without dominance. Selecting Plutchik's model again does not bring the earlier dominance back.

**The interpolation is that of ADR 0007**, applied to the set of the selected model: weight 1 / θ² over all faces of the set, expression scaled by distance / design distance up to 1.5, then the same bounds. Russell's faces lie in the plane of pleasure and arousal, where the emotion then is too, and the design distance of every face is 0.7, the radius of the circle in ADR 0006.

**New parameter.** A face gets a tenth parameter, `mouth_round`, from 0 to 1. It moves the control points of both lip curves out to the mouth corners and hides the teeth: at 0 the mouth is the shape drawn until now, at 1 an oval. It is limited to this range after scaling, like the other bounds. Only "astonished" uses it. Plutchik's surprise keeps its mouth.

**Storage.** Both sets are in `Assets/Smiley/emotion_faces.json`, as the lists `plutchik` and `russell`. The reference images of Russell's set are in `Assets/Smiley/Emotions/` with the prefix `Russell_`.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep one set of faces for both models and add faces for Russell's emotion categories to it | The models contradict each other: a face for Russell's "angry" at 99° would also be shown for Plutchik's emotions in that direction, where Plutchik has surprise and anticipation nearby. |
| Draw the face of the selected emotion category, not of the PAD point | Rejected in ADR 0007 and still wrong: the emotion of the agent is a PAD point, and every point needs a face, also between emotion categories. |
| Move Russell's typical points to where the existing faces fit | The angles are Russell's data; changing them would make the model ours. |
| A face for each of the 28 emotion categories | 28 drawings to design and keep, many for emotion categories 1° to 4° apart that mean nearly the same (calm, relaxed, at ease, satisfied). |
| Only the eight sector faces | Tried in the drafts: angry looks alert, afraid stern, bored sad, astonished smiles. |
| Faces of their own also for annoyed and alarmed | Annoyed was tried and removed. Alarmed lies 3° from angry; a face there would flip between fear and anger within a few degrees. |
| Ignore dominance only in Russell's faces and keep the slider | The slider would move without any effect on emotion category or face, and posture and voice would show a dominance that the model does not know. |
| Morph the face when the model is switched | A morph suggests that the emotion moved. |
| Keep the model in the panel and pass it to the smiley on each redraw | The emotion of the agent will also be set from code, without the panel; the smiley would have no model then. |
| A round mouth without a new parameter | Tried: two lip curves between two corners give an almond with teeth, which reads as speaking. |

## Consequences
* Good: with Russell's model the face fits the selected emotion category; with Plutchik's model nothing changes.
* Good: one piece of interpolation code serves both sets, and a further model can bring a third set.
* Good: Russell's sectors give his set a principled base: the eight faces are evenly spaced, so no direction is further than 22.5° from a designed face.
* Bad: the same PAD point now has two faces, depending on the emotion model. Switching the model changes the face although the emotion is the same.
* Bad: a second set of drawings must be kept, with its reference images and tests.
* Bad: with Russell's model the agent cannot show dominance at all, also not by posture or voice, and switching to it loses the dominance that was set. Dominance estimated from speech is still shown in the chat panel, but cannot be shown by the agent (issue #10).
* Bad: between 90° and 119° the set has three faces (arousal, angry, afraid) with opposite brows. Moving through that region changes the face quickly; "alarmed" at 96.5° looks nearly as angry as "angry".
* Bad: aroused (73.8°) looks like astonished (69.8°), and annoyed (128.8°) looks tense with a trace of fear, because neither has a face of its own.
* Bad: "afraid" uses the drawing of Plutchik's fear, so that drawing exists in both sets and can drift apart.
* Bad: as in ADR 0007 the faces are our own drawings; that people recognise them is our judgement, not tested with subjects.
* Bad: the drawing has a tenth parameter that exists twice (Python and C#) and is used by one face.

## When to revisit
* An emotion category of Russell's is shown wrongly in use: give it a face of its own; the scheme takes any number of directions.
* The quick change of the face around 99° disturbs: remove the face for "angry" or for "afraid".
* Plutchik's surprise should also get the round mouth.
* Recognition matters (an evaluation, a publication): test the faces with subjects.

## References
* ADR 0006: Translate between PAD values and emotion categories with selectable emotion models.
* ADR 0007: Draw the smiley from reference faces by direction and distance. Its requirement that the face depends on the PAD point only is superseded by this ADR.
* Issue #10: Emotion estimation from text and voice must fit Russell's model.
* Russell, J. A. (1980). A circumplex model of affect. *Journal of Personality and Social Psychology, 39*(6), 1161–1178.
