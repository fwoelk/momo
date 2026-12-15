# Head gestures: nod, shake and doubt

Background for the planned head gestures of the floating head: nod (pitch oscillation), shake (yaw oscillation) and doubt. The agent is a sphere with a face: it can pitch, yaw, roll and move slightly (see [bodily emotion expression](bodily-emotion-expression.md)). A *head gesture* is a one-off movement; a *posture* is a lasting one (see GLOSSARY.md).

Sources marked *read* were read in full text for this note; the others are cited from abstracts, search snippets, or from how a read paper summarises them, and are marked *secondary*. Where no source gives a number, this note says so; numbers in the recommendation are design values.

## Sources

**Nod and shake**

* **Włodarczak, Buschmeier, Malisz, Kopp & Wagner (n.d., about 2012)**, *read*. Listener head gestures and verbal feedback expressions in a distraction task. Bielefeld University; a feedback-in-dialogue workshop paper (venue and year not printed in the text I read). https://www.cs.utep.edu/nigel/feedback/pdf/P25wlodarczak.pdf — Hand-annotated listener head gestures in German storytelling dialogues.
  * Nods are the default: 81.5 % of 1328 non-overlapping head gestures were nods (N = 1083). One down-up movement counts as one nod cycle.
  * "From more than one nod cycle the duration … increases by 320 ms with each consecutive nod" (regression, adjusted R² = 0.6); added cycles take less time than separate single nods. Intercept and absolute durations are not in the text I read.
  * Listener head gestures start close to the overlapping feedback word, median 202 ms (SD 380 ms) before it; the paper cites another study with nods preceding speech by 175 ms.
  * Via Hadar et al. (1983, 1985): single, linear nods go with turn-taking, low-amplitude single nods with pitch accents; "yes" and "no" movements tend to be cyclic (multiple nods), "uniform and robust across speakers"; damping: amplitude falls as frequency rises. Via Iwano et al. (1996): affirmative feedback occurs with vertical movements of large and small amplitude. All secondary here; no amplitude in degrees is given.
  * Via Poggi, D'Errico & Vincze (2010, *Types of nods. The polysemy of a social signal*, LREC): a nod's meaning depends on co-occurring speech and face. Via Bevacqua: nods of a listening agent were read as "agree" and "understand", with a smile as "like" and "accept".
* **Hale, Ward, Buccheri, Oliver & Hamilton (2020, online 2019)**, *read*. Are you on my wavelength? Interpersonal coordination in dyadic conversations. *Journal of Nonverbal Behavior*, 44(1), 63–83. https://doi.org/10.1007/s10919-019-00320-3 — Motion capture of 26 dyads at 60 Hz.
  * Slow head movement coordinated at about 0.2 to 1.1 Hz; at 2.6 to 6.5 Hz, pitch movement was "very small and quick" (fast nods). Followers lagged leaders by about 0.6 s.
  * Followers spent 22 % of the time in fast-nod behaviour, leaders 10 %; listeners nodded 17 % of the time while the partner spoke, 11 % when silent.
  * Not reported: amplitude in degrees, counts or durations of single nods, shakes (yaw was only plotted).
* **Aburumman, Gillies, Ward & Hamilton (preprint, about 2022)**, *read*. Nonverbal Communication in Virtual Reality: Nodding as a Social Signal in Virtual Interactions. https://research.gold.ac.uk/31730/1/Nodding%20as%20a%20Social%20Signal%20in%20Virtual%20Reality%28Author%29.pdf — Virtual human in VR; journal version not checked.
  * Mimicry nod: 600 ms after the user's nod ends, about the same pitch angle, slow-in and slow-out (starts slowly, accelerates, decelerates and stops). Fast nod as agreement feedback: "2-3 rapid nods", for 15 to 20 % of the user's speaking time. Speeds are given in neck-to-chin radii per second, not degrees.
  * A nodding character was liked and trusted more than a non-nodding one. No recognition rates for nod versus shake.
* **Lee & Hahn (2024)**, *secondary*. Effect of Robot Head Movement and its Timing on Human-Robot Interaction. *International Journal of Social Robotics*, 17(1), 3–14. https://doi.org/10.1007/s12369-024-01196-0 — A three-axis head robot nodded, shook and tilted. Movement raised likeability, anthropomorphism, animacy and perceived intelligence; movement before speech seemed more natural. Abstract only: no angles, cycles or recognition rates known to me.
* **Kendon (2002)**, *secondary*. Some uses of the head shake. *Gesture*, 2(2), 147–182. https://www.jbe-platform.com/content/journals/10.1075/gest.2.2.03ken — Eight uses of the head shake; not simply a verbal "no". The claim that every use involves a negative context (p. 180) is only second-hand (Lücking & Ginzburg, HPSG21 slides).
* **Andonova & Taylor (2012)**, *secondary, snippet only*. Nodding in dis/agreement: a tale of two cultures. *Cognitive Processing*, 13. https://doi.org/10.1007/s10339-012-0472-x — As quoted in a search snippet: vertical head movement denotes agreement in the US, whereas in Bulgaria the pattern is reversed.
* **Livingstone & Palmer (2016)** and **Dael, Mortillaro & Scherer (2012)**, *read*, see [bodily emotion expression](bodily-emotion-expression.md). Relevant here: Livingstone & Palmer found that the speed of vertical and pitch movements "did not vary noticeably with emotion"; only very happy had the largest forward velocity.

**Doubt**

* **Stone & Oh (n.d., chapter draft, about 2007/08)**, *read*. Reproducing Natural Behaviors in Conversational Animation (a chapter on signalling uncertainty with the animated face RUTH; Rutgers). https://people.cs.rutgers.edu/~mdstone/pubs/zifbook.pdf — Title and data of the published version not verified.
  * Corpus of face-to-face conversations in which speakers answered factual questions and rated their own certainty from 0 to 100; head pose was coded as a clock direction, no degrees.
  * Judges' certainty ratings matched the speakers' reported certainty. On the animated agent, "both facial movements (displays of affect) and head and eye movements (manifestations of cognitive state) seem to contribute to viewers' judgments" (experiment in Oh & Stone 2007, not read).
  * Observed head poses (impressions, not tested): "tilting their head on tentative replies as if to invite a collaborative response"; face turned slightly sideways "as if in anticipation of a sceptical response"; looking "upward and away" while searching for information.
  * They call these *posture shifts*: the meaning comes from the pose held, with no intrinsic limit to its duration; nods and shakes are meaningful as excursions.
  * An uncertainty cue inventory (via Givens, 2001, secondary here): frowns, sideward eye movements, lip pursing, "side-to-side headshakes, head tilts, self-touch gestures, hand-behind-head cues, palm-up gestures, and the shoulder-shrug". The "facial shrug" (lips pressed, chin raised) "like a shoulder shrug, is a conventional signal of ignorance"; eyelid tightening "can convey doubt". A missing face cue can change the meaning: RUTH's confused expression looked closer to anger.
* **Swerts & Krahmer (2005)**, *secondary*. Audiovisual prosody and feeling of knowing. *Journal of Memory and Language*, 53(1), 81–94. Via Stone & Oh: eyebrow movements, smiling, diverted gaze and marked facial expressions were reliable visual uncertainty cues; head tilt is not among them.
* **Mara & Appel (2015)**, *secondary*. Effects of lateral head tilt on user perceptions of humanoid and android robots. *Computers in Human Behavior*, 44, 326–334. https://doi.org/10.1016/j.chb.2014.09.025 — Edited photos of three robots: tilted heads rated more human-like and cuter; other ratings depended on the robot. Not about doubt; angle not checked.
* **Pejsa et al. (2014)**, *read*. Natural Communication about Uncertainties in Situated Interaction. ICMI '14. https://doi.org/10.1145/2663204.2663249 — Agent that signals its own uncertainty; contains no head-tilt cue.
* **Marsi & van Rooden (2007)**, *secondary, abstract only*. Expressing uncertainty with a talking head in a multimodal question-answering system. MOG 2007, 105–116. Certainty can be expressed with a small repertoire of facial expressions; head movements used and uncertainty recognition not verified.

Not obtained: Heylen (2005, 2006), the Hadar et al. originals, Poggi et al. and Kendon in full, Darwin's chapter on shrugging, Ekman & Friesen, Mehrabian, Bavelas, Ruhland et al. (2015), Kopp, Cassell. The pages were blocked or unreadable, so nothing here rests on them directly.

## What the sources say

**1. Nod and shake as signals.** Nods are by far the most common listener head gesture (81.5 %, Włodarczak et al.). Single small nods serve as back-channel; cyclic, repeated nods go with "yes" and answering (Hadar via Włodarczak). A listener's nod is read as "agree" and "understand" and shifts with the face (Bevacqua, Poggi, both secondary). Fast nods are a normal part of listening (Hale et al.; Aburumman et al.). The shake is tied to negation and negative contexts (Kendon; key claim second-hand); I found far less measured data on the shake than on the nod. Meaning is cultural: in Bulgaria the vertical/horizontal mapping is reversed (Andonova & Taylor, snippet only). Reports of an upward head toss for "no" in Greece and of the Indian head wobble came only from popular and encyclopedia pages, so I do not cite them as findings. The planned nod and shake are therefore for a Western audience.

**2. Measured numbers.**

| Quantity | Nod | Shake |
|---|---|---|
| Amplitude in degrees | No source gives it. Hale et al.: fast nods "very small and quick". | None. |
| Frequency | Slow head movement about 0.2 to 1.1 Hz, fast nods about 2.6 to 6.5 Hz (Hale et al.). | None. |
| Cycle duration | About 320 ms per added cycle, about 3 Hz (Włodarczak et al., derived); inside Hale et al.'s fast-nod band. | None. |
| Number of cycles | One for a back-channel; "2-3 rapid nods" in an agent (Aburumman et al.; a design choice, not a measurement). | None. |
| Timing | Starts about 200 ms before the matching word (Włodarczak); mimicry lag 600 ms (Hale; Aburumman). | None. |

For agents and robots, Aburumman et al. (speeds in radius units) and Lee & Hahn (abstract) are the only parameterised studies I found; none reports degrees.

**3. Recognition on a head-only agent.** No source reports how well nod and shake are recognised on a sphere or head-only agent. Related: a three-axis robot head with nod, shake and tilt was rated more likeable and animate than a still one (Lee & Hahn, abstract), and a nodding virtual human was liked and trusted more (Aburumman et al.). Nod versus shake confusion is not measured anywhere I found.

**4. Rise-fall vs symmetric; speed and arousal.** Włodarczak et al. count a nod as one down-up cycle and a "jerk" as up-down, so the direction of the first stroke is a coding distinction, not an asymmetry result. Aburumman et al. use slow-in and slow-out; Hadar (via Włodarczak) reports damping, amplitude falling as frequency rises. No source compares rise-fall with symmetric motion in recognition. Speed and arousal: Livingstone & Palmer found no clear effect of emotion on the speed of vertical and pitch movements; the only other support is the general activity cue in Wallbott (secondary, see the emotion note). Making nods faster with arousal is a design assumption, not a finding.

## Recommendation for a floating head

All values are design values, to be tuned in the headset. The cycle period is derived from Włodarczak et al. and Hale et al.; every angle and cycle count is a design choice.

* **Nod (agreement, back-channel).** Pitch down then up, 2 cycles, about 10° down from rest, cycle period about 0.35 s, total about 0.8 s including ease in and out, second cycle slightly smaller (damping). For a back-channel: 1 cycle, about 6°. Ease in and out as in Aburumman et al. Start about 0.2 s before any spoken "yes" or "mm-hm".
* **Shake (disagreement).** Yaw left-right-left, 2 to 3 cycles, about ±12° (a little more than the nod, since yaw reads less clearly on a sphere), cycle period about 0.4 s, total about 1.0 s, damped. Symmetric around the rest direction; no source supports an asymmetric shape.
* **Doubt.** One roll tilt, no oscillation, see below. Roll is the one axis neither nod nor shake uses.
* Scale amplitude and speed with arousal at most mildly, since the evidence is weak.

**Doubt head gesture: a held sideways tilt, with the face doing the work.**

* Roll the head to one side, ease in and hold, then ease back. No pitch or yaw change.
* Design values: about 10° of roll, about 0.4 s in, hold about 1.0 to 1.5 s, about 0.6 s out, one tilt, no repeats.
* Pair it with squint and a small facial shrug (eyelid tightening, chin raise, pressed lips): the sources put the doubt signal in the face, and head plus face contribute together (Stone & Oh). Alone, the tilt will read as curious or friendly.
* Reasoning: a tilt is the one head cue Stone & Oh tie to tentative replies; one excursion with a hold has no rhythm, so it cannot be mistaken for a nod or shake. Risk: without the face cue it reads as curiosity.

Alternative: a single slow glance up and aside (about 1 s), the thinking pose of Stone & Oh. It uses pitch and yaw but does not repeat. It says "I am thinking", not "I doubt", so it is weaker. Not recommended: a half-shake (reads as the shake, i.e. disagreement) and a tilt with pullback (untested; withdrawal reads as fear or reluctance).

## Limits

* No source gives amplitude in degrees for a nod or shake, nor any measured shake timing. The nod cycle time comes from one hand-annotated study (Włodarczak et al.) and a motion-capture frequency band (Hale et al.), both of listeners with a body.
* Nod versus shake recognition on a sphere, and rise-fall versus symmetric motion, are untested in the sources found.
* The evidence for head tilt as a doubt cue is thin: one qualitative observation (Stone & Oh, an impression, not tested), a cue inventory from a reference book, and no perception experiment on a tilt alone. Separation of doubt from confusion, curiosity or disagreement is my reading, not a measured confusion.
* The Bulgarian reversal is from a snippet; other cultural claims are unverified.
* Many sources are secondary (abstracts, snippets, or a read paper's summary of others), as marked above. The studies are of people or robots with necks and bodies; a sphere with a face has no shoulders, so transfer is by analogy.
