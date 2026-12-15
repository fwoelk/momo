# ADR 0007: Draw the smiley from reference faces by direction and distance

* Status: Accepted; the requirement that the face depends on the PAD point only is superseded by ADR 0008; amended 2026-10-20: five corner faces instead of eight, named by their position (#11).
* Date: 2026-10-13

## Context
The smiley shows an emotion, a point in PAD space (pleasure, arousal, dominance; each −1..1, 0 neutral), as a face. Until now the face was interpolated trilinearly between eight reference faces at the corners of the PAD cube, with a neutral face at its centre.

With emotion categories (ADR 0006) this proved not good enough. At the typical points of Plutchik's emotion categories, which lie 0.2 to 1.0 from neutral, the smiley shows a weak mix of corner faces:

* Anger does not look angry: its brows tilt slightly towards worried, because the angry brow exists only at the corner (−1, 1, 1) and the typical point of anger has neutral dominance.
* Anger and disgust are almost the same face, and both are close to neutral.
* Surprise is a broad smile.
* The mouth is not flat at neutral pleasure: away from the centre it curves up, so an emotion category of negative pleasure can appear with a smiling face (issue #1).

A reference face at a cube corner cannot fix this: the scheme has no place for a face at a point such as (−0.62, 0.23, 0.03).

Requirements:
* The face depends on the PAD point only, not on the emotion model that is selected for the emotion categories: an emotion has one face.
* Joy, sadness, anger, fear, disgust and surprise, the six emotions with an established facial expression, are recognisable at their typical points. Trust and anticipation, which have none, are distinguishable.
* At its typical point an emotion shows a clear but not maximal face; further out in the same direction the face is stronger.
* The face is neutral at the neutral point and changes continuously everywhere.
* Every PAD point has a face, also where Plutchik has no emotion category (low arousal, for example).
* As before: the face is a set of numeric parameters, drawn the same way by `tools/smiley/smiley.py` and `SmileyRasterizer.cs`, and computed in the Unity client without a service.

## Decision
We interpolate by **direction and distance**. Every reference face except neutral stands for a direction from the neutral point. The direction of a PAD point decides which face is shown, the distance from neutral how strong it is.

**Reference faces.** There are 16 directions and the neutral face:

* Eight faces for Plutchik's emotion categories, each in the direction of its typical point (ADR 0006). They are new, designed after the descriptions of the basic facial expressions and, for fear, after emoji:

  | Emotion | Face |
  |---|---|
  | joy | cheeks push the lower lids up, broad open smile |
  | trust | soft closed smile, relaxed lids |
  | fear | brows raised with the inner ends up and sagging in the middle, eyes very wide, mouth open with both lips arched downwards |
  | surprise | brows raised and arched, eyes wide, small mouth with the jaw dropped |
  | sadness | inner brow ends up, drooping lids, mouth corners down |
  | disgust | brows lowered, eyes narrowed, lopsided mouth with one corner pulled up |
  | anger | brows lowered in a V, tense lids, lips pressed |
  | anticipation | brows slightly raised, eyes open, hint of a smile |

* The eight existing corner faces, unchanged, each in the direction of its corner. They cover the directions without a Plutchik emotion; the four of low arousal are the only faces with drooping eyes.

  **Amended 2026-10-20 (#11).** Three corner faces are dropped, with their postures and images, because they nearly duplicate a face of an emotion category: (−1, −1, −1) is 17° from sadness, (−1, 1, −1) 13° from fear and (1, −1, 1) 22° from trust. (1, 1, 1) is 16° from anticipation but stays: without it the direction loses its broad laugh, and anticipation is a weak face. The five that stay are unchanged and named by their position, as they stand for a direction, not an emotion: "corner +P −A −D", "corner −P −A +D", "corner +P +A −D", "corner −P +A +D", "corner +P +A +D". Plutchik's set now has 14 reference faces; two of the corner faces of low arousal remain.

**Which face.** The face of a PAD point is a blend of all reference faces, weighted by 1 / θ², where θ is the angle between the direction of the point and the direction of the reference face. In the direction of a reference face it is exactly that face.

**How strong.** Every reference face has a design distance: the distance from neutral at which it looks as designed. The expression, the difference from the neutral face, is scaled by distance / design distance, up to 1.5.

* For a Plutchik face the design distance is the distance of its typical point, so the face at the typical point is the designed face. Anticipation is the exception: its typical point is 0.18 from neutral, where a face must look almost neutral, so its design distance is 0.7, about that of the others.
* For a corner face it is the distance of the corner, √3.

**Bounds.** After scaling, the parameters are limited to what can be drawn: the brows stay on the face, the mouth keeps a minimum width, and the lids of an eye do not cross. The bounds hold for every face, also for blends nobody designed, and leave all reference faces as they are. An eye may still close: the corner face "corner +P −A −D" (called "docile / content" until #11) has closed eyes by design, so a minimum opening is not a bound.

**New parameter.** A face gets a ninth parameter, `mouth_slant`: one mouth corner is pulled up. It is what separates disgust from anger. It is 0 for all other reference faces.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Keep the trilinear scheme and redraw the eight corner faces | The typical points lie between the corners; anger with neutral dominance stays a blend of four corner faces. |
| Reference faces at the typical points, blended by the distance to the PAD point | Gives the designed face at the typical point, but further out in the same direction the blend drifts back to the corner faces, so the face does not get stronger there. |
| Draw the face of the selected emotion category, not of the PAD point | One emotion would have two faces, depending on a menu that only selects the emotion categories; the emotion of the agent is a PAD point, not an emotion category. |
| Multiply the PAD point by a gain before drawing | The typical points are not only too close to neutral, they point in other directions than the corners. |
| Only Plutchik's eight faces, without the corner faces | Tried in the prototype: nothing can show low arousal, the largest hole between two faces is 82°, and the emotion category contradicts the mouth as often as today (1.6%). |
| A sharper blend (1 / θ⁴) | In the prototype the emotion category contradicted the mouth more often (2.3% of the cube against 0.8%), and the mouth was less flat at neutral pleasure. |
| A lower limit of the strength for all faces, or a limit per face | The bounds of the drawing solve the same problem in one place and keep the full exaggeration for the faces that can take it. |
| A drop of sweat for fear | Reads fastest as fear, but is a second new feature that must be drawn twice and tested; fear is recognisable without it. It can be added later. |
| Clenched teeth, small pupils or a blue forehead for fear, as in emoji | Each needs new drawing code; not needed to tell fear from the other faces. |

## Consequences
* Good: the six basic emotions are recognisable at their typical points, and all eight Plutchik faces differ from each other.
* Good: the face grows with the distance from neutral in every direction, which matches the intensities of Plutchik's wheel (annoyance, anger, rage) in spirit.
* Good: the mouth is flat at neutral pleasure on the arousal axis (issue #1; on the dominance axis a slight curve remains, about a tenth of a full smile at 0.7), and Plutchik's emotion category contradicts the mouth in 0.8% of the cube, down from 1.7%. Measured with the implementation.
* Good: a new reference face is one more direction; the scheme does not change.
* Bad: the design distances make strength depend on the model data: disgust, 0.42 from neutral, reaches the limit at 0.63, joy only beyond the cube. Strength is therefore not the same function of distance in all directions.
* Bad: the corner faces overlap with the new faces. The corner "anxious / fear" is 13° from fear and "bored / sad" 17° from sadness, so two drawings of nearly the same emotion blend there. The corner faces also still carry the names of Mehrabian's octants (removed as a model in ADR 0006). Amended 2026-10-20 (#11): these two corners are dropped, and the others are named by their position.
* Bad: with 1 / θ² every reference face has a little influence everywhere; disgust's lopsided mouth shows faintly in neighbouring directions.
* Bad: a point exactly between two directions is an even mix of two faces that nobody designed.
* Bad: the reference faces are our own drawings; that people recognise them is our judgement, not tested with subjects.
* Bad: the interpolation exists twice (Python and C#) and must be kept in sync, like the drawing.
* Bad: the points of the Plutchik faces are written in `emotion_faces.json` and again in `EmotionTranslationPlutchik`; a test compares them.
* Bad: at the limit of 1.5 the eyes of disgust are narrow slits.

## When to revisit
* The corner faces are redrawn or replaced, for example by faces for emotion categories of Russell's circumplex (sleepy, calm, bored), which have measured directions.
* Recognition matters (an evaluation, a publication): test the faces with subjects.
* Fear is confused with surprise or sadness in use: add the drop of sweat.
* Intensity should be shown the same in all directions: use one design distance for all faces.

## References
* ADR 0006: Translate between PAD values and emotion categories with selectable emotion models.
* Issues #1 (smiley, PAD values and labels are not consistent) and #3 (architectural decision for the visual representation of basic emotions).
* Ekman, P. (1972). Universals and cultural differences in facial expressions of emotions. In J. K. Cole (Ed.), *Nebraska Symposium on Motivation* (Vol. 19). Lincoln: University of Nebraska Press.
