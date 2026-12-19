# Pipeline

The classes behind the [interaction pipeline](architecture.md#interaction-pipeline): one plain C# `Pipeline` that knows no Unity components (it uses only types such as `Vector3` and `Awaitable`), two read models, and windows that only read and command. Behaviour details live in each class's `/// <summary>`.

```mermaid
classDiagram
direction LR

class Pipeline {
  +StartAsync()
  +Update(deltaSeconds)
  +SendText(text)
  +InteractionMode Mode
  +bool Switching
  +bool SequentialTurns
  +bool TurnRunning
  +bool InputClosed
  +Clear()
  +Dispose()
  +PipelineStatus Status
  +ConversationLog Log
}
class PipelineStatus {
  +StateOf(component)
  +Activity
  +WaitingBefore(component)
  +Line
  +event Changed
  +Tick(seconds)
}
class ConversationLog {
  +Entries
  +Version
  +event Added
}
class Utterance
class IUtteranceSource {
  <<interface>>
}
class ISpeechToText {
  <<interface>>
}
class IVoiceAnalysis {
  <<interface>>
}
class IAgentSession {
  <<interface>>
}
class ISpeechSynthesis {
  <<interface>>
}
class ITextToSpeech {
  <<interface>>
}
class StatusWindow
class ChatWindow
class SettingsWindow

Pipeline *-- PipelineStatus
Pipeline *-- ConversationLog
Pipeline ..> Utterance : sttQueue and analysisQueue
Pipeline --> IUtteranceSource : VAD
Pipeline --> ISpeechToText : speech-to-text
Pipeline --> IVoiceAnalysis : voice analysis
Pipeline --> IAgentSession : agent run
Pipeline --> ISpeechSynthesis : TTS
ISpeechSynthesis ..> ITextToSpeech : uses
StatusWindow ..> PipelineStatus : reads
ChatWindow ..> ConversationLog : reads
ChatWindow ..> Pipeline : SendText
SettingsWindow ..> Pipeline : commands
```

| Part | Role |
| --- | --- |
| `Pipeline` | Four queues named after their reader: `sttQueue`, `analysisQueue` (of `Utterance`), `messageQueue` (private `Message` with its `Analysis`), `ttsQueue` (private `Answer`), and a busy flag per component. `Update` starts free components; `Transcribe` and `Analyse` are async methods that write into their `messageQueue` entry; the agent run and the TTS follow the streamed reply from `Update`. Each component is a method, not a class. Reports to `PipelineStatus`, writes `ConversationLog`. |
| `PipelineStatus` | Read model of the status window: component states, the agent's activity, queue depths, the status line (error, else backlog, else blank). `Tick` clears a red after `FailureSeconds`; a component that next succeeds is no longer red, but the line keeps the error until then. |
| `ConversationLog` | Read model of the chat window: messages and replies, with `Added`. |
| `Utterance` | Audio plus its running id. |
| windows | Render the read models, send commands to `Pipeline`. No logic. |
| `ConversationCoordinator` | Wires services to `Pipeline`, calls `Update` every frame, creates the windows. |

The service ports: `ISpeechToText`, `IVoiceAnalysis` (emotion, speaker, stored voiceprints; not the words), `IAgentSession`, `ISpeechSynthesis` (plays the streamed reply, with stop and outcome) over `ITextToSpeech` (text to audio; not used by `Pipeline` directly).

## Rules

- **Main thread only.** The slow work (HTTP, WebSocket, audio) is async, so components overlap without threads or locks. `Update` starts work and never waits.
- **No new abstractions.** No generic component, handler, reporter or command interface; the service ports are the seams.
- **Dependencies point one way:** windows → `Pipeline`, `PipelineStatus`, `ConversationLog` → ports. The core never references a window or a `MonoBehaviour`.
- **Steering** ([ADR 0016](../adr/0016-let-the-agent-decide-how-to-react-to-overlapping-input.md)) is a few lines in the agent method: while the run is in a tool call, the next message is put into the run.
- **Failures** turn the component red and move on: see [architecture](architecture.md#one-utterance-step-by-step). A failed agent run or reply drops its entry.

## Tests

| Part | How |
| --- | --- |
| `Pipeline` | `core` suite (no scene) with fakes of the ports: call `Update`, await. Covers: utterance to spoken reply, overlap, oldest first, entries completed in either order, failed transcription removes its entry, one failing service drops one entry, steering only during a tool. |
| `PipelineStatus` | alone: set states and queue depths, assert icons, counts, line; red clears on `Tick` |
| `ConversationLog` | through `Pipeline` |
| windows | a window with a hand-filled read model: layout, and that a click calls `Pipeline` |

## Utterances and the VAD

`MicrophoneInput` (on `OpenClawChat`) cuts the always-open microphone signal into utterances by loudness (`UtteranceDetector`, [ADR 0009](../adr/0009-detect-utterances-with-voice-activity-detection-in-unity.md)). `MicrophoneInput.muteWhileSpeaking` ignores it while Momo speaks (for speakers). The start value of the Sequential workflow is `ConversationCoordinator.sequentialTurns`; waiting snippets are `AgentVoice.PlayWaitingSnippets`. `MicrophoneTrace` prints debugging output when switched on in `xrclaw.json` ([settings file](../agents/headset-deploy.md)).

The **VAD tab** shows why something was or was not detected and sets the pause that ends an utterance (`PauseSettings`, `vad.pauseSeconds` in `xrclaw.json`). `UtteranceDetector` writes every frame and utterance into a `VadHistory`; `Pipeline` adds the transcript; `VadTab`, `VadTimeline` and the status window's level bar only read it.

```mermaid
classDiagram
  direction LR
  class UtteranceDetector {
    +float BackgroundNoiseLevel
    +bool IsSpeechThresholdAtMinimum
    +float WindowFillSeconds
    +Process(samples)
    +Reset()
  }
  class VadHistory {
    +Frames
    +Utterances
    +Stats
    +float CurrentLevelDb
    +bool UtteranceRunning
    +AddFrame()
    +AddUtterance()
    +SetTranscript(samples, text)
  }
  class UtteranceRecord {
    +int Number
    +int StartFrame
    +int EndFrame
    +EndedBy
    +float LevelDb
    +float[] Samples
    +string Transcript
  }
  class IUtteranceSource {
    <<interface>>
    +VadHistory History
    +bool Muted
  }
  MicrophoneInput ..|> IUtteranceSource
  MicrophoneInput *-- UtteranceDetector : creates
  MicrophoneInput *-- VadHistory : creates
  UtteranceDetector --> VadHistory : writes
  VadHistory *-- UtteranceRecord : last 5
  Pipeline --> VadHistory : SetTranscript
  SettingsWindow *-- VadTab
  VadTab *-- VadTimeline
  VadTab --> VadHistory : reads
  StatusWindow --> VadHistory : level bar
```

```mermaid
sequenceDiagram
    participant MI as MicrophoneInput
    participant UD as UtteranceDetector
    participant VH as VadHistory
    participant PL as Pipeline
    participant ST as PipelineStatus
    loop every Update while not muted
        MI->>UD: Process samples
        UD->>VH: AddFrame
    end
    Note over UD: pause or 30 s cut
    UD->>VH: AddUtterance
    UD-->>MI: UtteranceDetected
    MI-->>PL: utterance via ConversationCoordinator
    PL->>PL: transcribe with Whisper
    PL->>VH: SetTranscript
    alt transcript is empty
        PL->>ST: Note Not understood
    else transcript has text
        PL->>PL: complete the message
    end
```
