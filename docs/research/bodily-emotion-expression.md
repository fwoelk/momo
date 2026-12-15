# Bodily emotion expression for a floating head

Background for the reference postures of the smiley (#19, [ADR 0013](../adr/0013-every-reference-face-gets-a-posture.md)). The agent is a sphere with a face: it has no arms, trunk or legs. What it can do is what a head and an upper body do as a whole: move up and down, lean towards or away from someone, tilt (pitch, roll), turn away (yaw), look bigger or smaller, and move rhythmically or tremble. This note collects what the literature says about these cues, and translates it into those channels.

Sources marked *read* were read in full text for this note; the others are cited from abstracts or from how the read papers summarise them, and are marked *secondary*.

## Sources

* **Livingstone & Palmer (2016)**, *read*. Head movements encode emotions during speech and song. *Emotion*, 16(3), 365–380. https://doi.org/10.1037/emo0000106 — Motion capture of vocalists speaking and singing very happy, happy, neutral, sad and very sad statements.
  * Vertical: "vocalists vertically raised their head during happy and neutral vocalizations and lowered their head during sad vocalizations. Very sad productions appeared to exhibit larger downward vertical displacement."
  * Pitch: "Vocalists appeared to tilt their heads upward for happy utterances and downward for sad utterances", more so for very happy and very sad.
  * Forward: very happy and very sad showed larger forward displacement than happy and sad, and very happy the largest forward velocity.
  * Yaw and roll: "No significant effects were indicated for either rotational angle." The speed of vertical and pitch movements did not vary noticeably with emotion.
  * The movements began seconds before the voice, so they are expression, not a by-product of speaking; observers judged the emotion from head movement alone well above chance.
* **Dael, Mortillaro & Scherer (2012)**, *read*. Emotion expression in body action and posture. *Emotion*, 12(5), 1085–1101. https://doi.org/10.1037/a0025737 — Ten actors portraying twelve emotions, coded with the Body Action and Posture system.
  * Hot anger: "communicative and emphasizing gestures combined with forward body inclination"; the "action tendency to attack … seems to be represented in the forward directed movement of the trunk or body."
  * This forward dimension "strongly discriminated hot anger but also irritation from panic fear and anxiety, two emotions characterized by the opposite tendency, namely, to withdraw or avoid contact." Forward versus backward movement is read as fight versus flight.
  * Elated joy: "not characterized by forward approach locomotion but instead by repetitive vertical movement of the arms and knees, reflecting the activation state 'exuberant'"; pride shares the symmetrical up-and-down movement.
  * Interest: "forward trunk lean and facing head orientation."
  * Sadness and despair: "a loss of overall muscle tone and absence of action."
  * Pleasure: "tilting the head upward away from the interaction partner."
  * Behaviour factors include "head tilted lateral averted", "head shake", "backward whole body lean" and "forward whole body movement".
* **Wallbott (1998)**, *secondary*. Bodily expression of emotion. *European Journal of Social Psychology*, 28(6), 879–896. Actors' portrayals of 14 emotions; observers recognised emotions from body movement far above chance. Collapsed upper body for sadness and shame; movement activity and expansiveness distinguish active emotions (elated joy, hot anger) from passive ones (sadness, boredom).
* **Coulson (2004)**, *secondary*. Attributing emotion to static body postures: Recognition accuracy, confusions, and viewpoint dependence. *Journal of Nonverbal Behavior*, 28(2), 117–139. 176 computer-generated mannequin postures: anger and sadness were recognised from posture alone at up to over 90 %, disgust hardly at all; happiness and surprise were confused with each other.
* **Mignault & Chaudhuri (2003)**, *secondary*. The many faces of a neutral face: Head tilt and perception of dominance and emotion. *Journal of Nonverbal Behavior*, 27(2), 111–132. A raised head is seen as dominant and superior, a bowed one as submissive and sad.
* **Carver & Harmon-Jones (2009)**, *secondary*. Anger is an approach-related affect. *Psychological Bulletin*, 135(2), 183–204. Anger goes with approach, not withdrawal, although it is unpleasant.
* **Darwin (1872)**, *secondary*. *The Expression of the Emotions in Man and Animals*, ch. 12. Trembling in fear and terror; in extreme rage the body may tremble too.
* **Rozin, Haidt & McCauley (2008)**, *secondary*. Disgust. In *Handbook of Emotions* (3rd ed.). Disgust is a rejection response: turning away from and withdrawing from the object.

## What carries over to a floating head

| Channel | Cue in the literature | Used for |
|---|---|---|
| rise / sink | head raised for happy, lowered for sad (Livingstone & Palmer); collapsed body for sadness (Wallbott) | up with pleasure and activation, down with sadness, depression, sleepiness |
| pitch | head tilted up for happy, down for sad (Livingstone & Palmer); raised head = dominance, bowed = submission (Mignault & Chaudhuri); head up and away for pleasure (Dael) | up for joy, surprise, disdain; down for sadness, fear, and the lowered glare of anger |
| approach / withdraw | forward for hot anger and interest, backward for fear and anxiety (Dael); anger is approach-related (Carver & Harmon-Jones); disgust withdraws (Rozin et al.) | anger and anticipation approach; fear, disgust, astonishment withdraw |
| yaw (turn away) | head averted (Dael); turning away in disgust (Rozin et al.) | disgust, disdain, boredom |
| roll (sideways tilt) | "head tilted lateral averted" (Dael). Livingstone & Palmer found no roll effect for happy/sad, so this is the weakest cue | a small tilt for trust, contentment, sleepiness, boredom, sadness |
| size | expansive vs. collapsed posture (Wallbott); dominance | larger for joy and anger, smaller for fear and sadness |
| bob amplitude and speed | movement activity of active vs. passive emotions (Wallbott); loss of tone and absence of action in sadness (Dael) | larger and faster for joy, excitement, anger; small and slow for sadness and sleepiness |
| bob shape (bounce) | repetitive vertical movement in elated joy (Dael) | joy and excitement bounce; everything else bobs smoothly |
| tremble | trembling in fear (Darwin) | fear, anxiety, distress; a little in anger |

## Per emotion

* **Joy / happiness, excitement**: rises, faces up, a little larger, bounces with a large, fast bob, slight approach.
* **Trust, contentment, pleasure**: slight rise, a gentle sideways tilt, slow smooth bob; trust leans in a little.
* **Surprise, astonishment**: rises and faces up strongly, draws back a little (startle), small bob.
* **Fear, anxiety, distress**: withdraws, sinks a little, faces down, smaller, trembles, fast small bob.
* **Anger**: approaches, chin down (pitch down), larger, fast bob; hardly rises or sinks; a little tremble.
* **Disgust, disdain**: turns away and withdraws; disdain looks down the nose (pitch up).
* **Sadness, misery, depression**: sinks and faces down strongly, smaller, slow small bob, a slight sideways tilt.
* **Sleepiness, boredom**: sinks, head tilted sideways, very slow bob; boredom also turns away.
* **Anticipation / interest**: leans in, facing the user.

## Limits

* Most of these findings are about the body, not a floating head; rise, approach and size stand in for posture of the trunk.
* The magnitudes in the literature are of whole bodies in portrayals; the reference postures use them as directions and relative sizes only. The absolute sizes are kept small on purpose, as an undertone to the face, and are set in `EmotionPosture`.
* Roll has the weakest support and is used sparingly.
* Disgust is poorly recognised from posture alone (Coulson); its face carries it.
