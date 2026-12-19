# Settings window

Open it with the gear in the status window; it stands on Momo's left and opens on **General**. Point at any control for a second to see its hint. Settings marked *saved* are kept in `xrclaw.json` across restarts.

| Tab | Use it to… |
| --- | --- |
| [General](#general) | pick the model, set how turns run, allow the camera |
| [Speaker](#speaker) | see who Momo thinks you are, tune recognition, delete users |
| [STT](#stt-speech-to-text) | set the language you speak |
| [TTS](#tts-text-to-speech) | change Momo's voice |
| [VAD](#vad-voice-activity-detection) | find out why Momo did or did not hear you |
| [Affect](#affect) | watch and steer Momo's emotion |

While the model or thinking level changes, the whole window is locked.

## General

<img src="img/settings-general.png" alt="General tab of the settings window" width="420">

| Setting | Meaning |
| --- | --- |
| **Model** | The LLM the agent uses, from those the OpenClaw Server offers (see below). Empty while not connected. Shared by every client of the agent session. |
| **Thinking** | How much the model thinks before answering, from the levels offered for it. Shared like the model. Leave it **off**: every level above makes Momo take noticeably longer before she starts to answer. |
| **Sequential workflow** | **On** (default): one turn at a time; Momo hears nothing until she has spoken her reply. **Off**: you can go on talking while she answers ([Getting started](getting-started.md#one-turn-at-a-time-the-default)). |
| **Play waiting snippets** | On: short sounds ("Hmm.") while the agent thinks. |
| **Camera** | On: Momo may look through the headset camera when the conversation gives her a reason. Off: she says the camera is off. |
| **Movement** (headset only) | **Fixed**: she stays where she is. **Relative to user**: she keeps her place next to you. **Intelligent**: she chooses where to be. |

<img src="img/settings-model-dropdown.png" alt="The Model dropdown, open, with an image icon in front of some models" width="420">

The icons in front of a model say which inputs it reads besides text; the same icons stand in the closed dropdown for the model picked:

| Icon | The model reads |
| --- | --- |
| picture | images: what Momo sees through the headset camera (**Camera**) reaches it as a picture |
| video | LLM can handle video input (still unsupported by Momo, though) |
| none | text only: a look through the camera gives it nothing to see |

## Speaker

<img src="img/settings-speaker.png" alt="Speaker tab of the settings window" width="420">

Only present when a voice analysis server is configured. How recognition works: [Using Momo](using-momo.md#introductions).

| Part | Meaning |
| --- | --- |
| **Momo thinks she talks to** | Who she takes you to be, sent with every message. Set by an utterance of 2 s or more, or by an introduction. |
| **Force unknown** | Makes the voice unknown: she starts an introduction with your next utterance. Nothing is stored or deleted. |
| **Voice recognition** | The last utterance (length, first words) and its best matches with stored users: score and zone. **Collected** counts the voiceprints kept for a pending introduction. |
| **Thresholds** | **Sure from** (default 0.60): a match at or above is surely that user, and the voiceprint is stored. **Unknown below** (default 0.45): all matches below make the voice unknown. In between nothing changes. **Reset defaults** restores both. *Saved.* |
| **Stored users** | Everyone Momo recognizes; delete one here (asks first). Deleting removes their voiceprint and user memory ([Privacy](privacy.md)). |
| **Introduce the voice** (desktop only) | Store the collected voiceprints under a typed name, with consent, or **Discard** them. |

A voiceprint is stored only if it matches that user at Sure from or higher and no other user better.

## STT (Speech-to-Text)

<img src="img/settings-stt.png" alt="STT tab of the settings window" width="420">

| Setting | Meaning |
| --- | --- |
| **Language** | The language you speak. **Auto**: Whisper detects it per utterance, and Momo replies in the language you spoke. A fixed language is more reliable for short utterances. *Saved.* |
| **Detected** | The language detected in your last utterance (a dash with a fixed language). |

## TTS (Text-to-Speech)

<img src="img/settings-tts.png" alt="TTS tab of the settings window" width="420">

| Setting | Meaning |
| --- | --- |
| **Voice Character & Identity** | The TTS model: 1.7B (full expression and style) or 0.6B (faster). |
| **Preset speaker** | Momo's base voice. |
| **Language** | **Auto**: the voice speaks the STT language (the detected one under Auto). A fixed language is always spoken, whatever you speak, so replies may be read in the wrong voice. **Voice speaks** shows the result. |
| **Speaker modulation / persona timbre** | Free text (up to 400 characters) put before every emotion instruction. 1.7B only. |
| **Pace** | 0.50× to 2.00×, default 1.00×. |
| **Sampling temp** | Variation in pitch and pace, 0.00 to 1.00, default 0.30. |
| **Live prompt & dispatch** | Whether the TTS server is ready, the style instruction last sent, and the start of the text. |
| **Reset defaults** | Restores all voice settings. |

All TTS settings are *saved*.

## VAD (Voice Activity Detection)

<img src="img/settings-vad.png" alt="VAD tab of the settings window" width="420">

Voice activity detection: what the microphone heard and why it did or did not count as speech.

| Part | Meaning |
| --- | --- |
| **Level meter** | The microphone level now (−80 to 0 dBFS), red while it counts as speech. **speech** is the threshold: 4 × the background **noise** level (the quietest frame of the last 5 s), never below −54 dBFS. |
| **Last 30 s** | Level (red = speech), threshold (red line), noise (blue), digital silence (purple), utterances (numbered). An orange line marks a microphone reopen: R Reopen, X Reset audio sys, A automatic. |
| **Last utterances** | The last five as sent to speech recognition: number, start of the transcript (`[empty]` = nothing recognized), when, how long, how it ended (pause or cut at the longest length), level. **Play** replays one, louder; the microphone is muted meanwhile. |
| **Utterance ends after silence of** | 0.25 s to 3 s, default 1 s (↺). Shorter: faster answers, but your input may cut you off when you pause too long during speech. *Saved.* |
| **Microphone** | **Automatic reopen**: reopen after 2 s without samples. **Reopen**: close, wait 0.5 s, open. **Reset audio sys**: also stops playing audio and resets Unity's audio system. |
| **Numbers** | The current threshold and noise level, and how many frames of the noise window are digital silence. |

## Affect

<img src="img/settings-affect.png" alt="Affect tab of the settings window" width="420">

Momo's emotion as three points in PAD space (pleasure, arousal, dominance, each −1 to 1): **T** temperament, **M** mood, **C** current emotion. How they move: [Emotions](../developers/emotions.md#affect-engine).

| Part | Meaning |
| --- | --- |
| **PAD space** | T, M, C in a 3D cube: solid trails the past, dashed the prediction. Drag to rotate, scroll to zoom, **P A D** to look along an axis. |
| **Emotional reaction** | **On**: her emotion reacts to impulses and fades back to her temperament. **Off**: it stays where the sliders put it; switching on resets mood and current emotion to the temperament. *Saved.* |
| **Chart** | **Distance** of M and C from T, or **Pleasure** of all three, over the last 60 s × speed, and the prediction. |
| **Reset / Pause / Speed / Log** | Jump M and C to T; stop the engine's time; run it 1× to 60× faster (not saved); open the affect log. |
| **Automatic emotion impulse** | The last emotion Momo reported herself (`report_emotion`). |
| **Voice emotion** | The emotion in your last utterance: moves C 30 % towards it (dominance 15 %), ignored near neutral. |
| **Artificial impulse** | Set a target with the sliders or a **Category**, an **Intensity** (0 = no move, 1 = all the way), then **Impulse**. |
| **Head gesture** | Play **Nod**, **Shake** or **Doubt**. |
| **Temperament** | Where mood and emotion drift to: sliders or a category (Plutchik's 8 and neutral). *Saved.* With Emotional reaction off, these sliders set the current emotion directly. |
| **Half-lives** | How fast C fades to M, and M to T. *Saved.* |
