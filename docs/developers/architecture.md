# System components

The deployment and the interaction pipeline, as in the paper (*Momo: An Emotionally Aware XR Tutor*, IEEE AIVR 2027, in preparation).

## Deployment

![Deployment of Momo](img/deployment.svg)

*Adapted from the paper. The figures are built from the TikZ sources in `img/src` by `img/src/build.sh`.*

For every utterance, the headset sends the user's audio to the XR Claw Server and gets back text, the voice emotion and who spoke. It sends that to OpenClaw, which asks the LLM. The reply goes to the TTS on the XR Claw Server, to be spoken. The XR Claw Server's components are started by `./start-xr-claw-services.sh`: whisper-server (port 8080), the voice analysis server (8090) and the TTS server (8100, Qwen3-TTS); the WebSocket runs through an SSH tunnel on port 18789, and OpenClaw reaches the LLM through a self-hosted LiteLLM proxy.

## Interaction pipeline

The conversation is a pipeline of four stages, Input, Analysis, Agent and Output, joined by queues, so the user can keep talking while earlier utterances are still being processed. Each stage is made of components: the VAD (Input), speech-to-text and voice analysis side by side (Analysis), the agent run (Agent) and the TTS (Output). The Sequential workflow switch in the Settings window turns the overlap off: then only one turn runs at a time.

![Interaction pipeline with four stages](img/interaction-pipeline.svg)

*Adapted from the paper.*

An informal data-flow diagram: the numbers label the flows, they do not give an execution order. Double-bordered boxes are queues, solid arrows carry data, and dashed arrows carry control signals and side channels. The affect engine ([emotions.md](emotions.md)) and the system state are not part of a stage.

* **1** The VAD cuts utterances and puts each into the STT queue and the analysis queue.
* **2** The transcript and **3** the voice emotion and the speaker go to the message queue.
* **4** The voice emotion also drives the affect engine directly (resonance).
* **5** The attention tracker adds the pointing and looking targets to the reserved entry of the utterance.
* **6** The system state, that is the open workspace items and the start of a conversation, and **8** the mood of the affect engine are added to the message before it is sent.
* **7** The reply of the agent, which puts its emotion into words, is streamed into the TTS queue.
* **9** The LLM reports its emotion to the affect engine (automatic emotion impulse).
* **10** At the start of each reply, the affect engine gives the TTS the category and intensity of the current emotion as a style instruction, so that the voice expresses it too.

The components run at the same time, each as independent async work on Unity's main thread (no OS threads, locks or races). A queue between two components passes the entities from one to the next, oldest first (first in, first out), so a component never waits for the next one: the user can keep talking while earlier utterances are still being transcribed, thought about or spoken. `Pipeline.Update`, called every frame, starts the work of every free component that has an entry waiting; speech-to-text and voice analysis each work on one utterance at a time.

There are four queues, named after the component that reads them: `sttQueue`, `analysisQueue`, `messageQueue` and `ttsQueue`. In voice mode, the VAD puts every utterance into `sttQueue`, and into `analysisQueue` as well if there is a voice analysis server, so speech-to-text and voice analysis work through their own queues at their own pace. In text mode nothing is listened to: a typed message, and the opening of the conversation by the agent at the start of the application, go straight into `messageQueue`, complete at once.

`messageQueue` is where the two results meet. Each utterance gets an id (a running number) when the VAD finishes it, and at once an empty entry with that id is added to the end of `messageQueue`, which reserves its place in the order. Speech-to-text and voice analysis each hold the id while they wait for their service and write their result into the entry with that id; the services themselves never see it. The entry is complete when both results are in (without a voice analysis server, when the text is in). The agent run takes the head of the queue once it is complete, so the order of the utterances is kept: a slow analysis holds up the later messages, even complete ones. If the transcription fails or comes back empty, the entry is removed (without text there is no message); if the analysis fails, the entry is completed without it (user unknown, no voice emotion).

Voice analysis also has a short way to the face: as soon as it has a voice emotion, the affect engine can lean the face towards a clearly emotional one, without waiting for the transcription or the agent (flow 4, ADR 0022).

The agent run is one component: `chat.send` only acknowledges, and the reply streams back as events of the same run (ADR 0015), so sending, thinking and receiving cannot be told apart by a queue. What is sent is the message with a cue line the user neither sees nor hears: the speaker, whether a conversation starts, the voice emotion, the open workspace items with what the user pointed or looked at, and what the TTS reported. The OpenClaw Server queues per session itself. Words that arrive while the run is in a tool are steered into it (ADR 0016); otherwise the next message waits for the run to end, and is not queued as the next job.

The sequential workflow (`Pipeline.SequentialTurns`, the Sequential workflow dropdown of the Settings window, on by default) is a switch on top of this. It can be changed at any time and takes effect at once. While it is on, a turn runs from the first thing heard or typed until the last word of the reply has been spoken, and in between the microphone is closed and typing is refused (`InputClosed`). So only one component works at a time (the reply is still spoken while it streams in) and no queue holds more than one entry. With it off, the components overlap as described here.

The TTS reads `ttsQueue`. The reply goes into it as soon as the run starts, not when it is over, in voice mode (or for a spoken message after a switch to text mode). The TTS speaks it sentence by sentence while it streams in, after the waiting snippet, and reports back what was spoken, or interrupted by the user, with the next message to the agent.

The classes behind this are in [pipeline.md](pipeline.md).
