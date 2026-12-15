# ADR 0010: Recognize users by voice, and leave user memory to the agent

* Status: Accepted, amended 2026-10-15: one agent session for all users instead of one per user (#29); amended 2026-10-19: users are deleted from the development panel, with their user memory (#34); amended 2026-11-09: the voice server is now the voice analysis server (#158); amended 2026-11-22: every utterance is logged for evaluation (#236, #206).
* Date: 2026-10-14

## Context
Until now the XR Claw client sends the same `user` value ("xrclaw") with every request, so the OpenClaw Server keeps one agent session for everybody: the agent cannot tell you from a student who uses the headset the next day.

XR Claw is used by one person at a time: whoever wears the headset, or sits at the laptop. Users change when the headset is passed on. The agent should know who it talks to, call them by name and remember what each of them told it (#15, #18).

Facts found on the OpenClaw Server:
* The `xrclaw` agent keeps long-term memory in `MEMORY.md` and in `memory/`, read in every session. A scheduled job ("Memory Dreaming Promotion") collects material of all sessions into `memory/dreaming/`. Separate agent sessions therefore do not keep users apart.
* `xrclaw` uses the default workspace, `~/.openclaw/workspace`, which appears to be that of the `main` agent too. (Since then `xrclaw` has its own workspace, `~/openclaw-workspaces/xrclaw`.)
* The OpenAI-compatible endpoint drops system messages of the request: the agent saw neither a name nor a secret word given in one.

Measured for speaker recognition (`tools/voice_analysis/measure_speaker.py`): 480 utterances of RAVDESS (24 actors, 3.7 s each, two sentences in 8 emotions); equal error rate of same-speaker decisions for pairs of single utterances. "Hard" pairs are the same speaker in different emotions, or different speakers in the same emotion.

| Voiceprint from | All pairs | Hard pairs |
|---|---|---|
| audeering emotion model, last layer (what the emotion server computes) | 40 % | 50 % |
| audeering emotion model, best layer (1–2) | 26 % | 34 % |
| ECAPA (SpeechBrain, `spkrec-ecapa-voxceleb`) | 8 % | 12 % |

Fine-tuning for emotion has taught the emotion model to ignore who speaks. ECAPA needs 32 ms per utterance on the CPU.

## Decision
**One agent session for all users** (amended 2026-10-15; until then: one agent session per user). The `user` value of the requests stays "xrclaw" for every user; the name prefix of each message tells the agent who speaks. The agent is one being with one stream of experience, like a person in the lab who remembers the whole day's conversations ("Anna was here earlier"), not one with a drawer per person. A wrong recognition then only puts a wrong name on an utterance, not the utterance into another user's conversation.

**Nothing said to the agent is private, and users are told so.** In the introduction the agent says that it talks with everybody here and remembers the conversations. It is discreet on its own judgment, but promises no secrecy: with everything in its context it could not keep that promise.

**Users are recognized by voice.** The emotion server becomes the voice server: it also runs ECAPA and returns a voiceprint for each utterance with its emotion, from one upload. Utterances of at least about 2 s are compared with the stored voiceprints:
* **Sure** match with another user: XR Claw switches to that user silently.
* **Unsure**: the user stays, and the agent asks whether it is still them.
* **Unknown** voice: the agent starts an introduction. It asks for the name and for consent to remember the voice. With consent the voiceprint is stored; without it the person is a guest. Consent is about the voiceprint only: a guest talks in the same agent session as everybody else.

**The agent conducts the introduction, and reports its outcome** with a marker in its reply (`[user: Anna, consent: yes]`), which the client removes before the reply is shown and spoken.

**The name is the key** of the user and the user memory. Two people with the same name have to call themselves differently.

**Every user message starts with the user's name** (`[Anna] …`, or `[unknown voice]`, `[guest]`), because a system message does not reach the agent.

**Voiceprints stay on the laptop**, in a file next to the voice server, and never go to the OpenClaw Server. They are biometric data (GDPR Art. 9): they are only stored with consent, and can be deleted by hand.

**Amended 2026-10-19: deletion from the development panel (#34).** The IMGUI panel lists the stored users and deletes one at a time, after asking again. Deleting a user deletes their voiceprint and their user memory file `memory/users/<name>.md` in the agent's workspace: the voice server removes the file over the SSH control socket of the tunnel first, and the voiceprint only if that worked, so nothing is half deleted. Other mentions stay: what the user said in the agent session, the daily notes, `MEMORY.md`. The agent is not told. If the deleted user is the current one, the voice becomes unknown at once, and the next utterance starts an introduction.

**Amended 2026-10-29: the IMGUI panel is gone (#91).** The Settings tab of the chat window's wing lists the stored users and deletes them as described above, and on the desktop introduces or discards an unknown voice by hand.

**Amended 2026-11-09: renamed (#158).** The voice server is now called the voice analysis server (class `VoiceAnalysisServer`). The old wording in this record stays.

**Amended 2026-11-22: the utterance log (#236, #206).** To measure how well recognition works under real conditions, XR Claw logs the utterances with words whose analysis succeeded and whose speaker is known: voiceprint, matches, the speaker of the cue, the zone, and the transcript. The voice analysis server appends it to `~/.xrclaw/utterances.jsonl` on the laptop (`POST /log`), on by default, off with `logUtterances` in `xrclaw.json`. Nothing of an unknown voice is written before its speaker consents: the client holds those records back and sends them under the user's name at the consent, or drops them (refusal, discarded by hand, or a known speaker recognized meanwhile); a guest is not logged. Holding back instead of correcting afterwards needs no keys, no second endpoint and no rewriting of the log. Deleting a user deletes their records. The introduction tells users that voice and words are logged, and the consent covers it. The words are personal data too and stay on the laptop; there is no expiry.

**User memory is kept apart only by the agent.** `xrclaw` gets its own workspace (`~/openclaw-workspaces/xrclaw`), and its memory is organized by user name, but nothing enforces that the agent reads only the current user's memory, and dreaming still mixes the conversations of all users. The agent may attribute something to the wrong person, as people sometimes do.

## Alternatives considered
| Option | Why not chosen |
|---|---|
| The agent asks for the name every time, no voice recognition | The user has to introduce themselves every time, and nothing notices a new person who takes over the headset. |
| Picking the user from a list | Nobody in a headset will use it. It stays as an override for development. |
| Voiceprints from the emotion model already running | 26–50 % equal error rate against 8–12 % for ECAPA (see above). |
| A separate server for ECAPA | Two uploads per utterance and one more process; the non-commercial license of the emotion model does not extend to ECAPA in the same process. |
| One agent session per user (the decision until 2026-10-15) | The agent would be a different being for each user, and a recognition error would put an utterance into another user's conversation. The separation it suggests is not real anyway: user memory and dreaming are shared. |
| A separate, throwaway agent session for guests | One rule for everybody is simpler; the guest is told in the introduction that conversations are not private. |
| The agent keeps secrets on request | It cannot be relied on with the whole conversation in its context; promising it would mislead users. |
| One OpenClaw agent per user | The only boundary of memory OpenClaw enforces, but a new agent is a configuration change on the OpenClaw Server: new users could not be added automatically. |
| No long-term memory for `xrclaw` | Strict and automatic, but the agent forgets everything that is compacted out of a session, and an occasional mix-up is more human than forgetting. |
| An ID as the key of a user | Two users with the same name are rare in one lab; the name keeps voiceprint and user memory under one obvious label. |
| The name in a system message | The OpenClaw Server drops it. |

## Consequences
* Good: the agent knows who it talks to, without anyone doing anything.
* Good: the agent is one character that remembers everybody, and a recognition error is only a slip of the name.
* Good: new users are added by talking to the agent.
* Good: voice recognition costs one model in a server that already runs, and no second upload.
* Bad: a speaker model errs: with single utterances about every tenth decision is wrong, more often when the emotion differs. Short utterances never switch the user, and the agent asks when unsure.
* Bad: the agent may tell one user what another said, word for word while it is in the session. This is accepted, not a bug, and users are told in the introduction. A study's consent form must say so too.
* Bad: with all users in one agent session it is compacted sooner; what a user said earlier survives only in their user memory.
* Bad: XR Claw stores biometric data. Consent is asked in the introduction; deletion is from the development panel (amended 2026-10-19), and what the user said stays in the agent session and notes.
* Bad: the voice server needs SpeechBrain, which called the removed torchaudio.list_audio_backends (amended 2026-11-30, #272: current SpeechBrain skips that call, so torchaudio is required to be 2.9 or newer).
* Bad: the name prefix is part of every message in the agent session; when the XR Claw client shows earlier messages, it turns the prefix into the speaker's name.
* Bad: the introduction depends on the agent writing the marker correctly. Without it the user stays unknown, and the agent asks again.

## When to revisit
* Users must not learn anything about each other: one agent per user, or one agent session per user and no long-term memory.
* Several people should talk with the agent together: the user is then no longer one person at a time.
* The OpenClaw Server passes system messages through: move the name out of the user messages.
* Recognition errs too often in practice: longer minimum length, or several utterances per decision.

**Amended 2026-12-02: two agent workspaces (#303).** Since #201 the demo agent `xrclaw` and the dev agent `xrclaw-dev` have their own agent workspaces but share the voiceprints. Deleting a user removes `memory/users/<name>.md` in both, with one SSH call, before the voiceprint. If that call fails in one agent workspace only, the file in the other is already gone while the voiceprint stays; deleting again finishes the job, so "nothing is half deleted" now holds for the voiceprint and the logged utterances.

**Amended 2026-12-08: higher thresholds, the storing check and the Speaker tab (#206).** A new voice (Susanne) was taken for a known user (Felix), and her voiceprints were added to his. Two causes: with Sure from 0.44 and Unknown below 0.33 (from #20/#22, set on RAVDESS and TTS voices) a new voice reached an introduction in only 37 % of its utterances in the utterance log, and an introduction under a known name stored all collected voiceprints unchecked. Now the defaults are Sure from 0.60 and Unknown below 0.45 (78 % of a new voice's utterances lead to an introduction in the replayed log), and every voiceprint passes the storing check before it is stored: a sure match of that user and no better match of another user; for a new user, no sure match of another user. A store record in the utterance log says which voiceprints were stored and which rejected. Both thresholds are sliders in the new Speaker tab of the settings window, saved in `xrclaw.json`; the tab also holds everything about speaker recognition that was in the Settings tab. The cost of the higher thresholds: a known user whose voice changes (a cold, another microphone) is unsure more often, and the agent asks more often whether it is still them.
