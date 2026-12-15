# Alternatives to the WASABI emotion model

Research of 16–18 November 2026 (state of the literature as of November 2026).

## The question

WASABI (Becker-Asano) keeps the whole affect state of an agent as one point in 3-D PAD space (pleasure, arousal, dominance). Categorical emotions are read off regions of that space.

The question that started this research was:

> What scientific alternatives exist to the WASABI model?

## The answer in short

No alternative to WASABI is validated for an LLM-driven agent in a headset, so the choice rests on engineering fit, not on evidence. The credible alternatives fall into four families:

* **Appraisal models:** OCC-based FAtiMA, EMA, Soar-Emote, Scherer's component process model.
* **Dimensional and mood lineage:** ALMA, Kismet, FLAME, Cathexis. ALMA is the closest relative of WASABI.
* **Cognitive architectures and constructed emotion:** CogAff, PSI/MicroPsi, CLARION, ACT-R, MAMID, Reisenzein, active inference.
* **LLM hybrids (2023–2026):** the LLM appraises, and a PAD state is kept outside the model.

The [report](report.md) gives the comparison and the conclusion. For the parallel cognitive-processes analysis (#139) and the scientific rationale for XR Claw's resulting hybrid affective-cognitive architecture (#12, #139, #24), see [`../parallel-cognitive-processes.md`](../parallel-cognitive-processes.md) and [`../affective-cognitive-architecture-rationale.md`](../affective-cognitive-architecture-rationale.md).

## Contents

Start with the report. The notes are its sources: four researchers each read one area, and the report cites only what the notes sourced.

| File | What it holds |
|---|---|
| [report.md](report.md) | The synthesis: how WASABI differs from the alternatives, ALMA as the nearest substitute, a comparison table, thin validation, the latency of appraisal on a Quest, claims flagged as unverified, the gaps that decide the choice, and the conclusion. |
| [appraisal_models.md](appraisal_models.md) | OCC, EMA, FAtiMA and FAtiMA-Toolkit, Soar-Emote, Scherer's component process model, ALMA and Lazarus. How their theory basis, mood and emotion dynamics, validation and implementations differ from WASABI. |
| [dimensional_mood_models.md](dimensional_mood_models.md) | Profiles of the dimensional and mood models (ALMA, Kismet, FLAME, Cathexis), their comparison with WASABI's own mechanism, criticisms and validation. |
| [architectures_and_constructed_emotion.md](architectures_and_constructed_emotion.md) | Where WASABI sits among the families, which approaches are implemented and which are only theory, and notes per approach (cognitive architectures, constructed emotion, active inference). |
| [ml_llm_and_surveys.md](ml_llm_and_surveys.md) | What the surveys say about WASABI, machine-learning and LLM approaches to emotion, and benchmarks for LLM emotion ability. |

## How far to trust it

* Most primary papers were only reachable as abstracts, project pages or search summaries. Each note marks which claims rest on which kind of source, and the report lists claims that are unverified, abstract-only or excluded.
* The only component with human data behind it that the notes found is EMA's expected-utility intensity for hope and fear.
* Some sources could not be read, for example Reisenzein et al. 2013 (blocked by bot protection) and the WASABI thesis itself.

## Follow-up questions

Questions asked after the report was written, with the answers given in the chat. Where an answer rests on the notes only, it says so.

### What is Scherer, and what does OCC mean?

**Scherer** is Klaus R. Scherer (University of Geneva), a founder of appraisal research in emotion psychology. His **Component Process Model (CPM)** treats an emotion as a process in which several components synchronize: appraisal, bodily reaction, motivation, expression and subjective feeling. The trigger is a fast sequence of appraisal checks on an event: is it new, is it pleasant, is it relevant to my goals, can I cope, does it fit my values and norms. The pattern of results decides the emotion. "Scherer-style appraisal" in the report means this idea. The Scherer-line critique of PAD is that a few dimensions cannot capture such differences.

**OCC** stands for Ortony, Clore and Collins, authors of *The Cognitive Structure of Emotions* (1988). It is a rule-based taxonomy of 22 emotion types, each following from how an event (desirable for me?), an agent's action (praiseworthy?) or an object (liked?) is evaluated. It says which emotion arises, not how emotions change over time, so decay and mood are left to each implementation. FAtiMA and ALMA are built on it.

Scherer models a process with bodily components. OCC is a static catalogue of emotion types.

### What is EMA?

EMA ("emotion and adaptation") is the appraisal model of Marsella and Gratch (USC ICT, 2009). Emotion is the agent's evaluation of its situation, followed by coping, then reappraisal.

1. The agent keeps a causal interpretation of the world: beliefs, desires, intentions, plans and who caused what.
2. Each relevant item gets an appraisal frame with desirability, likelihood, causal attribution, controllability and changeability.
3. The variable pattern gives the emotion label. Intensity is mainly desirability combined with likelihood, an expected-utility style formula.
4. Mood is the sum of current emotion intensities per label, passed through a sigmoid. It adds to each new frame's intensity, so a gloomy agent reacts more strongly to bad news.
5. Coping is problem-focused (act on the situation) or emotion-focused (reinterpret, shift blame, drop the goal). It changes beliefs or goals, and the next appraisal yields a different emotion.

Unlike WASABI, EMA keeps no single affect point, only emotion instances tied to the event, goal and cause behind them. It models no bodily arousal and has coping, which WASABI lacks. It needs a full belief-desire-plan model of the world.

Validation: a board-game study with 107 people (101 analysed). Expected-utility models fit hope and fear very well, joy and sadness less well, and an expectation-change model fit worse. The intensity formula is simple to reimplement, but no public code release was confirmed.

### In which family does WASABI fall?

A hybrid of the appraisal and dimensional families, with a dimensional core.

* **Dimensional core:** the affect state is one point in PAD space, with mood and emotion as two valence scalars mapped into it. Same lineage as ALMA, Kismet and Mehrabian.
* **Appraisal front end:** Scherer-style appraisal. Marsella, Gratch and Petta classify it as "Scherer-style appraisal feeding a PAD core affect".
* It is not tied to a full cognitive architecture, and it is neither a constructed-emotion nor an LLM-based approach.

ALMA is the closest relative.

### What are primary and secondary emotions in WASABI?

This answer partly rests on the author's memory of the WASABI papers, not on the notes. Check the exact list in the 2010 paper.

* **Primary emotions** are fast and reactive ("low road"), coming from low-level appraisal. WASABI defines nine as fixed points in PAD space, each with a region around it. From memory they include happy, angry, annoyed, bored, concentrated, depressed, fearful and surprised, some split by dominance. One is active when the current PAD point is near it.
* **Secondary emotions** are slower and cognitive ("high road"), needing expectations about the future or how a past event turned out. WASABI implements three: **hope** (good outcome expected), **fears-confirmed** (expected bad outcome happened) and **relief** (expected bad outcome did not happen). They come from the deliberative layer and have no own PAD point.
* A secondary emotion becomes "aware" when the PAD state sits near a fitting primary emotion. The cognitive layer proposes it and the PAD state decides whether it is felt.
* The cognitive layer also supplies **dominance**. The two valences give only pleasure and arousal. Dominance separates, for example, fear (submissive) from anger (dominant).
* Evidence: 23 participants judged the virtual human MAX older when he showed secondary emotions as well (mean age 27.5 against 19.8). This shows an effect on perceived maturity, not on interaction quality.

### How does ALMA work?

Checked against the full text of Gebhard (2005), "ALMA – A Layered Model of Affect", AAMAS '05, after a first answer from the notes.

ALMA runs affect on three time scales, motivated by Davidson's "emotions bias action, whereas moods bias cognition".

| Layer | Time scale | Representation |
|---|---|---|
| Emotion | seconds | 24 OCC emotion types |
| Mood | minutes to hours | a PAD point (axes -1 to 1) and 8 octant labels |
| Personality | stable | Big Five traits |

* **Octant labels:** exuberant, dependent, relaxed, docile, bored, disdainful, anxious, hostile. Mood strength is the vector norm, divided into slightly, moderate and fully.
* **Default mood from personality** (Mehrabian's mapping):
  * Pleasure = 0.21·Extraversion + 0.59·Agreeableness + 0.19·Neuroticism
  * Arousal = 0.15·Openness + 0.30·Agreeableness − 0.57·Neuroticism
  * Dominance = 0.25·Openness + 0.17·Conscientiousness + 0.60·Extraversion − 0.32·Agreeableness
* **Emotions** come from authored appraisal rules written in the XML language AffectML (for example `GoodEvent desirability=0.7`). They are fed to the earlier EmotionEngine, where personality affects emotion intensity.
* **Emotions to PAD:** a table maps each OCC emotion to a PAD point (fear (−0.64, 0.60, −0.43), joy (0.4, 0.2, 0.1)). Missing entries were filled in by analogy.
* **Virtual emotion centre:** the PAD point of all active emotions, with the average of their intensities.
* **Pull and push:** if the mood lies between the origin and the centre, the centre pulls it. Once the mood is past the centre, it is pushed further into the octant. Repeated fear turns a slightly anxious mood into a moderately or fully anxious one. Usual mood change time: 10 minutes.
* **Return to default:** about 20 minutes. Emotions decay linearly (20 s in the example). Updates run every 500 ms.
* **Use in VirtualHuman:** wording and phrasing, dialog strategy, idle and conversational gestures, posture, facial expression.

Limits the paper states: no evaluation yet, emotion intensity is not influenced by the current mood, appraisal rules cannot change at runtime, and the toolkit was only planned.

Differences from WASABI: ALMA derives mood from emotions in PAD space, while WASABI's mood is a separate valence scalar. ALMA has a personality layer. WASABI has secondary emotions and a richer cognitive layer. The Nadine robot's mood-emotion feedback loop is Nadine's addition, not ALMA's. The 2006 Gebhard & Kipp plausibility study is not in the 2005 paper.
