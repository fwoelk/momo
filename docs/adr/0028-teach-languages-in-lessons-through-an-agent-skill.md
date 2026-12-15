# ADR 0028: Teach languages in lessons through an agent skill, a lesson signal and a lesson cue

* Status: Proposed
* Date: 2026-12-07

## Context
Momo should teach a language (#63) while staying the sociable companion of her persona (ADR 0011). The user selects the language; lessons start at an advanced level (CEFR B1 and above; B2 until 2026-12-08, widened after the first headset lessons), held entirely in the target language, so neither side switches languages within a lesson (beginners are #348). Assessing what a lesson achieved is kept apart (#349).

Facts that shape the decision (`research_notes/language-teaching-for-an-embodied-agent.md`):
* Speech-to-text and the voice follow one conversation language (#302, unified in #316 with an Auto choice). A French answer heard while the conversation language is English is transcribed wrongly.
* Prompted CEFR-level control of an LLM drifts over long dialogues, and LLMs over-correct (Malik et al. 2024; Almasi & Kristensen-McLachlan 2025).
* The cue line already carries what the XR Claw client tells the agent on every message (ADR 0014), and signals carry what the agent tells the XR Claw client.

Requirements:
* The persona core stays a companion first; teaching applies only during a lesson.
* Speech-to-text and the voice use the lesson's language during a lesson without the user's help, and the conversation language before the lesson afterwards.
* Momo stays at the user's level throughout a long lesson.
* Lessons only in languages the conversation language supports (English, French, German, Chinese, Japanese), and not in a group conversation.

## Decision
**A lesson is a bounded situation, and its teaching method is an agent skill.** The method (placement, conversation tasks, noticeable recasts, recall and spacing, sparse non-verbal feedback) is a skill kept in this repo and deployed to both agent workspaces by the agent deploy script, like the persona core (ADR 0026). Momo uses it only during a lesson; the persona core gains at most a pointer to it. The user starts a lesson by asking; the user or Momo ends it. Momo declines a lesson in a group conversation and in a language the conversation language does not support.

**Momo reports a lesson's start and end with one signal, `report_lesson`.** At the start it carries the lesson's language and the user's level; the XR Claw client then sets the conversation language to the lesson's language and remembers the previous one. At the end the XR Claw client sets the previous one back, so Momo never has to know it. This holds also when the user has chosen Auto (#316): the lesson language replaces Auto for speech-to-text and the voice, and the end restores Auto. The XR Claw client shows the change in the chat window.

**A lesson cue restates the lesson on every message.** While a lesson runs, the cue line carries the lesson's language and the user's level from `report_lesson`, so the level is restated every turn against drift.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Write the teaching method into the persona core | Makes Momo a teacher all the time and weighs on every run; the persona core is a companion first. |
| Two signals that set the conversation language, the second one back to the previous language | Momo would have to know and repeat the previous language; one lesson signal lets the XR Claw client restore it and gives the lesson cue its level. |
| The user sets the conversation language by hand | An extra step before and after every lesson; forgetting it breaks speech-to-text silently. |
| State the level only when the lesson starts | Prompted level control drifts over long dialogues. |

## Consequences
* Good: the persona core stays small; a lesson changes the conversation language and restores it without the user's help; the level is restated every turn.
* Bad: a new signal and a new cue across plugin, client and skill.

## When to revisit
* When beginner lessons (#348) need switching languages within a lesson.
