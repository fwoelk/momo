# ADR 0006: Translate between PAD values and emotion categories with selectable emotion models

* Status: Proposed; amended 2026-10-20: the corner faces of the smiley are named by their position (#11); amended 2026-11-10: the typical points of Plutchik's model are in `EmotionModels.json`, and the voice speaks the category of the selected model (#157, ADR 0018).
* Date: 2026-10-12

## Context
XR Claw describes emotions as points in the PAD space (pleasure, arousal, dominance; each −1..1, 0 neutral): the emotion server returns them for the user's voice (ADR 0003), and the smiley, its posture and the agent's voice are driven by them (ADR 0005). People, prompts for the LLM and parts of the literature use emotion categories instead ("angry", "relaxed"). We need to go from a PAD point to an emotion category and from an emotion category to a PAD point.

There is no single correct translation. Emotion models differ in which emotion categories they have, in how many dimensions they have, and in where they draw the borders:

* **Mehrabian's PAD octants** name the eight combinations of low and high pleasure, arousal and dominance (Mehrabian 1996). They describe temperament, not momentary emotions.
* **Russell's circumplex** arranges affect words, its emotion categories, in a circle in the plane of pleasure and arousal; it has no dominance (Russell 1980).
* **Plutchik's wheel** has eight primary emotions in four opposite pairs, with intensities and mixtures; it is not defined in a dimensional space at all (Plutchik 1980, 2001).

Which one fits depends on the use: Plutchik's emotion categories are the ones people use, Russell's model is the common choice when only pleasure and arousal are reliable.

Requirements:
* Translate in both directions: PAD point to emotion category, and emotion category to a typical PAD point.
* Several translations exist side by side; the code that uses a translation does not depend on which one, and the user chooses one.
* Plutchik and Russell are available; another model can be added without changing the callers.
* Every emotion category translates to a PAD point that translates back to the same emotion category.
* Pure calculation in the Unity client: no service, no model download, testable without the Editor scene.

## Decision
We define the interface **`IEmotionTranslation`** (`Assets/Scripts`) and choose the implementation by the enum **`EmotionModel`** through `EmotionTranslations.Create(model)`. An enum can be a serialized field, so a component can offer the choice in the Inspector or in a menu.

```csharp
public interface IEmotionTranslation
{
    string Name { get; }
    IReadOnlyList<string> Categories { get; }
    string ToCategory(Vector3 pad);                        // x = pleasure, y = arousal, z = dominance, each -1..1
    bool TryToPad(string category, out Vector3 pad);    // false: the model has no such emotion category
    bool TryGetDistance(Vector3 pad, string category, out float distance);   // from the typical point, as the model measures it
}
```

Both models are implemented the same way, by the base class `EmotionTranslationPrototype`: each emotion category has one typical PAD point (prototype). `ToCategory` returns the emotion category of the nearest prototype (Euclidean distance), `TryToPad` returns the prototype. `TryGetDistance` returns the same distance for one emotion category, so that a caller can show how well an emotion category fits. A model sets a weight per axis; weight 0 ignores an axis.

* **Neutral:** every model also has the emotion category `neutral`, with (0, 0, 0) as its prototype. Neither model names this state, but a translation needs an answer there. It is an emotion category like the others: a point is neutral where (0, 0, 0) is the nearest prototype, so the size of the neutral region depends on how far the other prototypes of the model are from the centre (about 0.35 in the pleasure–arousal plane for Russell, as little as 0.09 towards anticipation for Plutchik). Until 2026-10-13 neutral was instead every point closer than 0.2 to the centre, a second rule that made the typical point of anticipation neutral.
* **Scale:** PAD points are −1..1 with 0 as neutral, as everywhere in the project and as in Russell & Mehrabian (1977), so a point is also its vector from neutral. Other scales (1 to 9, the 0..1 of the speech model) are converted linearly where the values enter. Until 2026-10-13 the project used 0..1 with 0.5 as neutral; all values were converted with 2x − 1.

### Mehrabian (removed)
Until 2026-10-13 a third model named the eight octants of the PAD space after Mehrabian (1996): exuberant, dependent, relaxed, docile, hostile, anxious, disdainful, bored, with the octant centres (−0.5 or 0.5 per axis) as prototypes. It was removed because these names are of little use here: Mehrabian coined them to describe temperament, that is personality traits, not the emotion of a moment. The reference faces of the smiley still carry them as descriptions. **Amended 2026-10-20 (#11):** they no longer do; the corner faces are named by their position, such as "corner +P −A −D" (ADR 0007).

### Russell (`EmotionTranslationRussell`)
The emotion categories are the 28 affect words that Russell (1980) placed on a circle around neutral in the pleasure–arousal plane (his Figure 2), each at its angle (0° = high pleasure, 90° = high arousal). The prototypes are at radius 0.7 with neutral dominance, and the dominance axis has weight 0. The nearest prototype is therefore the emotion category whose angle is nearest to the angle of the point, whatever its dominance.

Russell had 36 subjects sort each emotion category into one of eight sectors, which lie on the circle 45° apart: pleasure (0°), excitement, arousal, distress, misery, depression, sleepiness, contentment (315°). His Table 2 gives the frequencies. With Ross' procedure an emotion category is the mean of the unit vectors of its sectors, weighted by these frequencies; the direction of the mean is its angle, and its length P (0 to 1) says how much the subjects agreed.

| Emotion category | Angle | P | Angle is |
|---|---|---|---|
| happy | 7.8° | 0.85 | published |
| delighted | 24.9° | 0.85 | published |
| excited | 48.6° | 0.94 | published |
| astonished | 69.8° | 0.91 | published |
| aroused | 73.8° | 0.91 | published |
| tense | 92.8° | 0.82 | published |
| alarmed | 96.5° | 0.87 | published |
| angry | 99.4° | 0.75 | recomputed |
| afraid | 118.6° | 0.86 | recomputed |
| annoyed | 128.8° | 0.68 | recomputed; P is below the range of the paper, so this row of the table is in doubt |
| distressed | 139.9° | 0.87 | recomputed |
| frustrated | 142.4° | 0.71 | recomputed |
| miserable | 188.7° | 0.90 | published |
| sad | 207.5° | 0.74 | published; the table gives 195.3° |
| gloomy | 208.4° | 0.88 | recomputed |
| depressed | 209.6° | 0.83 | recomputed |
| bored | 240.5° | 0.79 | recomputed |
| droopy | 256.6° | 0.88 | published |
| tired | 267.7° | 0.97 | published; the table gives 267.2° |
| sleepy | 271.9° | 0.95 | published |
| calm | 316.2° | 0.94 | published |
| relaxed | 317.4° | 0.92 | recomputed |
| at ease | 319.9° | 0.92 | recomputed |
| satisfied | 320.2° | 0.95 | recomputed |
| content | 324.0° | 0.93 | recomputed |
| serene | 328.6° | 0.90 | published |
| glad | 349.8° | 0.88 | recomputed |
| pleased | 353.2° | 0.85 | published |

* **Angles:** the paper prints the angle of 15 emotion categories and says the others are available from the author. We recomputed the other 13 from Table 2. The same recomputation gives the published angle to 0.1° for 13 of the 15 published ones; for sad and tired it does not, so the printed table seems not to be the data the text is based on there. The published angle is used wherever there is one.
* **P:** the paper prints only its range (.71 to .97), so all values are recomputed from Table 2. P is recorded in the code as data about the emotion category and not used: it measures agreement, not intensity, so it is not the radius, and it does not weight the distance. Weighting was tried on paper: dividing the distance by P changes little, and choosing the most likely emotion category (a spread of angles for each, wider for low P) leaves nine of the 28 without any point.
* **Radius:** the paper gives no radius; 0.7 for all emotion categories is ours.
* **Crowded emotion categories:** some are almost at the same angle (calm, relaxed, at ease and satisfied within 4°), so the emotion category changes between them with small changes of the point.

Until 2026-10-13 the emotion categories were the names of the eight sectors (pleasure, excitement, arousal, distress, displeasure, depression, sleepiness, relaxation) at 45° steps. They were replaced because they are names of sectors, not rated words, and two of them are also names of PAD axes.

### Plutchik (`EmotionTranslationPlutchik`)
The emotion categories are Plutchik's eight primary emotions. Since Plutchik gives no coordinates, the prototypes are the ratings of the corresponding words by Warriner et al. (2013), read from their published data:

| Emotion category | Valence | Arousal | Dominance |
|---|---|---|---|
| joy | 8.21 | 5.55 | 7.00 |
| trust | 7.24 | 4.30 | 6.95 |
| fear | 2.93 | 6.14 | 3.32 |
| surprise | 7.44 | 6.57 | 5.17 |
| sadness | 2.40 | 2.81 | 3.84 |
| disgust | 3.32 | 5.00 | 4.84 |
| anger | 2.50 | 5.93 | 5.14 |
| anticipation | 5.26 | 5.39 | 5.53 |

(Values on the 1..9 scale of the source, as in the source code; converted with (x − 5) / 4.)

**Anticipation is rated close to neutral**, 0.18 away, so the emotion category changes from neutral to anticipation only 0.09 from the centre in that direction, and a mildly pleasant, aroused and dominant emotion is labelled anticipation. Trust is 0.40 from joy and takes the calm pleasant points.

An earlier version used the ratings of Russell & Mehrabian (1977) as reproduced by Guo & Choi (2021), with our own placement of trust and anticipation. Its values for joy and fear did not match that table (fear had the rating of "terrified").

Plutchik's intensities (serenity – joy – ecstasy) and mixed emotions (love = joy + trust) are not translated; the distance from neutral and the second-nearest prototype would be the place to add them.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| One fixed translation (e.g. only Plutchik) | The models answer different questions and none is the accepted standard; the choice should be visible and changeable, not built in. |
| A separate algorithm per model (`atan2` for the circle, nearest neighbour for Plutchik) | Gives the same emotion categories as nearest prototype with the tables above, with two pieces of code and two ways to go back from an emotion category to a point. |
| Nearest neighbour in the full list of 151 rated words of Russell & Mehrabian (1977) | Many near-synonyms close together make the emotion category unstable, the words do not form a model the user can choose, and we do not have the complete table. |
| Let the LLM name the emotion for a PAD point | Slow, not reproducible, needs the OpenClaw Server; no inverse. |
| A dedicated type for a PAD point instead of `Vector3` | The project already passes pleasure, arousal and dominance as three floats or a `Vector3` (`EmotionSmiley`, `EmotionPosture`); a new type would need conversions at every call. |
| Reuse the anchor list of the TTS server (`tools/tts/tts_server.py`) | It runs in another process and language and serves another purpose (wording a style instruction for the voice). Amended with #157: the server no longer has an anchor list; the typical points of Plutchik's model are in `Assets/Resources/EmotionModels.json`, read by the client and the tools (ADR 0018), and the voice speaks the category of the selected model (docs/developers/tts.md). |

## Consequences
* Good: callers depend only on `IEmotionTranslation`; switching the model is one enum value.
* Good: a new model is a table of emotion categories and PAD points in one small class plus one enum value.
* Good: both directions come from the same table, so emotion category → PAD → emotion category always returns the emotion category (covered by a test for every emotion category of every model).
* Good: no dependencies, runs anywhere in the client.
* Bad: the translations are not equivalent. The same point gets emotion categories of different meaning ("hostile", "anger", "distress"), and emotion category → PAD in one model followed by PAD → emotion category in another is not a translation between the models' emotion categories in any validated sense.
* Bad: emotion category → PAD loses information. An emotion category covers a region, and the typical point is only its representative; for Russell the dominance is always neutral.
* Bad: Plutchik's emotion categories are unevenly placed: anticipation lies almost at neutral, and anger and disgust are close together (0.32 apart), so the emotion category changes easily between them.
* Bad: the ratings of Warriner et al. are for words, not for felt emotions, and their dominance ratings vary widely between raters (standard deviation 2.0 to 2.8 on the scale of 1..9).
* Bad: the emotion category `neutral` is ours, not part of any of the models, and its region differs between the models.
* Bad: the nearest prototype ignores how reliable an axis is; dominance from the voice model (ADR 0003) is the least reliable value but counts fully for Plutchik.

## When to revisit
* The emotion categories are used for something that needs validated coordinates (an evaluation, a publication): compare the Plutchik coordinates with another rated word list such as the NRC VAD lexicon.
* Intensity or mixed emotions are needed (Plutchik's rings and dyads).
* The PAD values come from a source whose range is much narrower than −1..1, so that most points are neutral or fall into one emotion category: calibrate the values before translating.
* The TTS server and the client should use the same emotion categories. (Since #157 the client sends the category as a style instruction and the server speaks it, so they cannot differ.)

## References
* Mehrabian, A. (1996). Pleasure-arousal-dominance: A general framework for describing and measuring individual differences in temperament. *Current Psychology*, 14(4), 261–292. <https://doi.org/10.1007/BF02686918>
* Russell, J. A., & Mehrabian, A. (1977). Evidence for a three-factor theory of emotions. *Journal of Research in Personality*, 11(3), 273–294. <https://doi.org/10.1016/0092-6566(77)90037-X>
* Russell, J. A. (1980). A circumplex model of affect. *Journal of Personality and Social Psychology*, 39(6), 1161–1178. <https://doi.org/10.1037/h0077714>
* Plutchik, R. (1980). *Emotion: A psychoevolutionary synthesis*. New York: Harper & Row.
* Plutchik, R. (2001). The nature of emotions. *American Scientist*, 89(4), 344–350. <https://doi.org/10.1511/2001.4.344>
* Guo, Y., & Choi, J. D. (2021). Enhancing cognitive models of emotions with representation learning. <https://arxiv.org/abs/2104.10117> (reproduces 22 of the ratings of Russell & Mehrabian 1977)
* Warriner, A. B., Kuperman, V., & Brysbaert, M. (2013). Norms of valence, arousal, and dominance for 13,915 English lemmas. *Behavior Research Methods*, 45(4), 1191–1207. <https://doi.org/10.3758/s13428-012-0314-x> (source of the ratings used for Plutchik)
