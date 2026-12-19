# ADR 0009: Detect utterances with voice activity detection in Unity

* Status: Accepted
* Date: 2026-10-14

## Context
Until now the user clicked a Mic button on the chat billboard to start a recording and clicked it again to send it (push-to-talk, ADR 0001). A button between every two turns keeps talking to the agent from feeling like a conversation, and in a headset there is no mouse to click it with.

Without the button, the application has to decide by itself when the user starts and stops speaking. `whisper-server` cannot do this: it takes complete audio files (ADR 0001, ADR 0002).

Requirements:
* No action of the user starts or ends an utterance.
* It works in the Unity Editor on the MacBook, with the laptop's microphone and speakers, and later on the headset.
* The agent does not answer its own voice.
* Noise does not become a message to the agent.
* No native plugins in the Unity project (ADR 0002).

Measured with `whisper-server` 1.9.5 and large-v3-turbo-q5_0 on the M2 Max: for 2 s of silence Whisper returns "Thank you.", for a burst of noise "*gunshot*". With the server's own voice activity detection (`--vad`, Silero v5.1.2, 0.9 MB) both return an empty text within 0.02 s, and the 11 s test clip `TestAudio/jfk.wav` is still transcribed correctly (0.73 s instead of 0.67 s).

## Decision
**The microphone is always open, and voice activity detection in Unity cuts its signal into utterances.** There is no wake word and no button.

**Detection is by loudness.** The application tracks the level of the background noise; what is clearly above it counts as speech. A pause of about 1 s ends the utterance. (Amended 2026-12-17, #373: the user sets the pause in the VAD tab, 0.25 s to 3 s, 1 s by default.) An utterance shorter than about 0.3 s is dropped, and one longer than 30 s is cut and sent.

**`whisper-server` runs with `--vad` as a second filter.** Loudness decides where to cut; the server decides whether the piece contains speech. An utterance without a transcript is not sent to the agent.

**The user and the agent take turns.** While the agent's voice or a waiting snippet plays, and for a moment after it, nothing is detected. A setting keeps detection running during the agent's speech; it is meant for headphones. **Amended 2026-11-05 (#136):** the setting is now `MicrophoneInput.muteWhileSpeaking` (before: `interruptByVoice`) and its meaning is inverted: it is off by default, so detection runs during the agent's speech and what the user says is queued, as the pipeline queues utterances while the agent works. Speaking no longer stops the agent: that interruption was removed (#136), as it cut off every queued reply. `AgentVoice.playWaitingSnippets` switches the waiting snippets off; with the setting on they mute the microphone while they play. With speakers, switch it on: nothing is detected while the agent speaks, as described above. The consequence "on speakers the user cannot interrupt the agent" below now holds with either setting.

The user can mute the microphone in the IMGUI panel. The application listens at every start. (Amended 2026-10-29: the mic button of the chat window mutes it, #88; the IMGUI panel is gone, #91.)

## Alternatives considered
| Option | Why not chosen |
|---|---|
| Wake word | Every turn starts with a keyword, which is not how a conversation goes. |
| Another manual trigger (controller button, hand pinch) | Only moves the button. |
| Neural voice activity detection in Unity (Silero through Unity's Inference Engine) | Tells speech from noise, but adds a package, a model file and inference in every frame to the application. The same model already runs in `whisper-server` as the second filter. |
| Voice activity detection on the XR Claw Server, with the microphone streamed to it | Needs a new streaming protocol and sends all audio of the room over the network all the time. |
| `whisper-server --vad` alone | It removes non-speech from a clip it was sent. It does not decide when a clip starts and ends. |
| Raised threshold while the agent speaks | On laptop speakers the agent's voice reaches the microphone about as loud as the user. |
| Echo cancellation | Unity's microphone API has none; on the Mac it needs a native plugin. |

## Consequences
* Good: talking to the agent needs no hands and no look at the billboard.
* Good: the detection runs in the application without dependencies, the same in the Editor and on the headset.
* Good: its rules are plain arithmetic on samples and can be tested without a microphone.
* Good: silence and noise no longer reach Whisper, which invented text for them.
* Bad: on speakers the user cannot interrupt the agent by speaking. A typed message still stops the voice.
* Bad: the pause that ends an utterance is added to every turn, on top of transcription and the reply. Who pauses longer in the middle of a sentence is cut off, and the first half goes to the agent as a message.
* Bad: everything said in the room goes to the agent, also what is meant for somebody else, unless the microphone is muted.
* Bad: a loud noise longer than 0.3 s is still sent to `whisper-server`, which then finds no speech in it.
* Bad: speech that starts just before the agent has finished is detected late and loses its beginning.
* Bad: `whisper-server` needs a second model file, which is not part of the repository (see `docs/operations/speech-to-text.md`).

## When to revisit
* On the Quest 3 (#5): how much of the agent's voice the headset's microphone picks up decides whether interrupting by voice can be the default there.
* Loudness lets through too much noise in practice: move the neural model into Unity.
* Users are often cut off in the middle of a sentence: decide the end of an utterance from what was said, not only from the pause.
