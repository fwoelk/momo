# Architecture

The deployment and the interaction pipeline, as in the [paper](../../README.md#citation). The figures come from the TikZ sources in `img/src` (`img/src/build.sh`).

## Deployment

![Deployment of Momo](img/deployment.svg)

For every utterance the headset sends the audio to the XR Claw Server and gets back the words, the voice emotion and who spoke. It sends that to OpenClaw, which asks the LLM (through a self-hosted LiteLLM proxy). The reply goes to the TTS on the XR Claw Server and is spoken. Ports: whisper-server 8080, voice analysis 8090, TTS 8100, the WebSocket through the SSH tunnel on 18789.

## Interaction pipeline

Four stages, **Input, Analysis, Agent, Output**, joined by queues, so the user can keep talking while earlier utterances are still being processed. Five components do the work: the VAD (Input), speech-to-text and voice analysis side by side (Analysis), the agent run (Agent) and the TTS (Output).

![Interaction pipeline with four stages](img/interaction-pipeline.svg)

Double-bordered boxes are queues, solid arrows data, dashed arrows control and side channels. The numbers label flows, not an order:

| Flow | What |
| --- | --- |
| 1 | the VAD cuts an utterance and puts it into the STT queue and the analysis queue |
| 2, 3 | the transcript, and the voice emotion with the speaker, go to the message queue |
| 4 | the voice emotion drives the affect engine directly (resonance, [ADR 0022](../adr/0022-keep-the-affect-state-in-a-three-timescale-pad-engine-with-the-smiley-as-output.md)) |
| 5 | the attention tracker adds what the user points at or looks at |
| 6, 8 | the system state (open workspace items, conversation start) and the affect engine's mood join the message |
| 7 | the agent's reply, which puts its emotion into words, streams into the TTS queue |
| 9 | the agent reports its emotion to the affect engine (automatic emotion impulse) |
| 10 | at the start of each reply, the affect engine gives the TTS its category and intensity as a style instruction, so the voice expresses it too |

The affect engine ([Emotions](emotions.md)) and the system state belong to no stage.

## One utterance, step by step

```mermaid
sequenceDiagram
    participant V as VAD
    participant S as speech-to-text
    participant A as voice analysis
    participant M as messageQueue
    participant G as agent run
    participant T as TTS
    V->>M: reserve entry with the next id
    V->>S: utterance via sttQueue
    V->>A: utterance via analysisQueue
    S->>M: transcript into entry
    A->>M: emotion and speaker into entry
    Note over M: complete when both are in
    M->>G: oldest complete entry with cue line
    G->>T: reply streams into ttsQueue
    Note over T: spoken sentence by sentence
```

- **Order is kept.** Each utterance gets a running id and an empty entry at the end of `messageQueue` the moment the VAD finishes it. Speech-to-text and voice analysis write into the entry with their id; the agent takes the head only when it is complete. A slow analysis therefore holds up later, complete entries.
- **Failures drop little.** No transcript (failed or empty): the entry is removed. No analysis: the entry completes without it (speaker unknown, no voice emotion). Without a voice analysis server, the text alone completes it.
- **Text mode** skips Input and Analysis: a typed message, and the agent's opening at start, go straight into `messageQueue`, complete.
- **The cue line**, which the user neither sees nor hears, carries the speaker, whether a conversation starts, the voice emotion, the open workspace items with what the user pointed at or looked at, and what the TTS reported.
- **The agent run is one component**: `chat.send` only acknowledges, and the reply streams back as events of the same run ([ADR 0015](../adr/0015-send-the-chat-over-the-gateway-websocket.md)). Words that arrive while the run is in a tool are steered into it ([ADR 0016](../adr/0016-let-the-agent-decide-how-to-react-to-overlapping-input.md)); otherwise the next message waits for the run to end. The OpenClaw Server queues per session itself.
- **The TTS** gets a voiced reply (voice mode, or a reply to a spoken message after a switch to text mode) as soon as the run starts, not when it ends, speaks it sentence by sentence after the waiting snippet, and reports what was spoken or interrupted with the next message.

## Concurrency

"Parallel" means independent async work on Unity's main thread: no OS threads, no locks, no races. `Pipeline.Update`, called every frame, starts work for every free component with a waiting entry; it never waits itself. Speech-to-text and voice analysis each handle one utterance at a time.

**Sequential workflow** (`Pipeline.SequentialTurns`, on by default, switchable at any time) turns the overlap off, taking effect at once: from the first sound or keystroke until the reply's last word, the microphone is closed and typing refused (`InputClosed`), so one component works at a time (the reply is still spoken while it streams in) and no queue holds more than one entry.

The classes: [Pipeline](pipeline.md).
