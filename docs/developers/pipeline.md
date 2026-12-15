# Pipeline architecture

The software behind the interaction pipeline of [architecture.md](architecture.md) (#136).

One concrete `Pipeline` class without Unity types, a status and a log as read models, and windows that only read and command.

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
class ITextToSpeech {
  <<interface>>
}

class ISpeechSynthesis {
  <<interface>>
}

class StatusWindow
class ChatWindow
class SettingsWindow

Pipeline *-- PipelineStatus
Pipeline *-- ConversationLog
Pipeline ..> Utterance : sttQueue and analysisQueue
Pipeline --> IUtteranceSource : VAD, hears the user
Pipeline --> ISpeechToText : speech-to-text
Pipeline --> IVoiceAnalysis : voice analysis
Pipeline --> IAgentSession : Agent run
Pipeline --> ISpeechSynthesis : TTS
ISpeechSynthesis ..> ITextToSpeech : uses
StatusWindow ..> PipelineStatus : reads
ChatWindow ..> ConversationLog : reads
ChatWindow ..> Pipeline : SendText
SettingsWindow ..> Pipeline : commands
```

## Parts

| Part | Responsibility |
|---|---|
| `Pipeline` | Plain C#. Holds four plain queues named after their reader, `sttQueue` and `analysisQueue` (both of `Utterance`), `messageQueue` (of private `Message`, carrying private `Analysis`) and `ttsQueue` (of private `Answer`), and one busy flag per component. `Analysis`, `Message`, and `Answer` are private nested records of `Pipeline`, alongside `AttentionDwell`, `AgentRun`, and `Speech`. `Update(deltaSeconds)` is called once per frame: a component that is free and has an entry in its queue starts work for it: speech-to-text and voice analysis are async methods (`Transcribe`, `Analyse`) that write their result into the entry of `messageQueue`; the agent run and the TTS follow the streamed reply and the voice's outcome from `Update()`, since neither has anything to await. Each component is a method, not a class; if one grows too large it can move into a class of its own, without a base class. It reports every change to `PipelineStatus` and writes to `ConversationLog`. |
| `PipelineStatus` | Read model for the status window: component states, the agent's activity, queue depths and the status line (error, then backlog, then blank). `Tick(seconds)` clears a red after `FailureSeconds`; a component that next succeeds is no longer red, but the line keeps the error until then. |
| `ConversationLog` | Read model for the chat window: the messages and replies so far, with an `Added` event. |
| `Utterance` | Plain public data (co-located with `IUtteranceKeeper`): the audio with its running id. |
| Windows | Render `PipelineStatus` and `ConversationLog`; send commands through `Pipeline`. No logic of their own. |
| Existing services | Unchanged, but for the names of two interfaces. `Pipeline` uses their interfaces directly; the wiring stays in `ConversationCoordinator`, which shrinks to creating the `Pipeline` and the windows. |

Interface names:

| Name | Was | Role |
|---|---|---|
| `IVoiceAnalysis` | `IVoiceServer` | analyses the voice, not the words: emotion, who is speaking, stored voiceprints |
| `ISpeechSynthesis` | `IAgentVoice` | plays the reply, streamed, with stop and outcome; `Pipeline` uses it in the TTS |
| `ITextToSpeech` | unchanged | turns text into audio; used by `ISpeechSynthesis`, not by `Pipeline` |

## Rules

- **"Parallel" means independent async work on Unity's main thread.** The slow work (HTTP, WebSocket, audio) is already async, so the components overlap without OS threads, locks or races. `Update()` only starts work; it never waits.
- **Four stages, five components; speech-to-text and voice analysis run in parallel.** The VAD puts every utterance into `sttQueue`, and into `analysisQueue` as well if there is a voice analysis server, so each component works through its own queue at its own pace. When the VAD finishes an utterance, `Pipeline` gives it the next `Utterance.Id` (a running number) and at once adds an empty entry with that id to the end of `messageQueue`, which reserves its place in the order. Each of the two components holds the id while it waits for its service and writes its result into the entry with that id; `ISpeechToText` and `IVoiceAnalysis` never see it. The entry (a `Message`) is complete when both results are in (without a voice analysis server, when the text is in). The agent run takes the oldest entry once it is complete, so the order of the utterances is kept.
- **No new abstractions.** No generic component, no handler interface, no reporter interface, no command interface. The existing service interfaces are the seams.
- **Dependencies point one way:** windows → `Pipeline`, `PipelineStatus`, `ConversationLog` → service interfaces. The core never references a window or a MonoBehaviour.
- **Steering (ADR 0016) is a few lines in the agent method:** while the run is in a tool call, a message in `messageQueue` is taken out and put into the run; otherwise it waits.
- **Failures:** a component that fails is set red in `PipelineStatus` and goes on with the next entry. A failed transcription removes its entry from `messageQueue` (without text there is no message). A failed analysis completes the entry without it (user unknown, no voice emotion). A failed agent run or reply drops that entry.

## Tests

| Part | Test |
|---|---|
| `Pipeline` | The `core` PlayMode suite (`Assets/Tests`, no scene) with the fakes of the service interfaces, which `Awaitable` needs. Call `Update()` and await: an utterance becomes a spoken reply; a second one overlaps the first; the oldest goes first; an entry is completed whichever result arrives first, and the agent takes the oldest entry only when it is complete (also when the second utterance's results come back before the first's); a failed transcription removes its entry; a failing service drops one entry and the next goes on; steering only during a tool. |
| `PipelineStatus` | Without anything else: set states and queue depths, assert icons, counts and the line (the scenarios of the approved prototype, `prototypes/136-parallel-status.html`); the red clears on `Tick`. |
| `ConversationLog` | Through `Pipeline`: entries and version. |
| Windows | PlayMode: a window with a hand-filled `PipelineStatus` or `ConversationLog`; check layout and that a click calls the `Pipeline`. |
| Services | Unchanged: existing server tests and PlayMode tests. |

## What changed in the code

| Was | Became |
|---|---|
| `TurnTaking` | Replaced by `Pipeline`, `PipelineStatus` and `ConversationLog`. |
| `ConversationCoordinator` | Creates the `Pipeline`, calls its `Update()` every frame, and creates the windows. |
| `StatusWindow` | Renders `PipelineStatus` (five icons, queue numbers, line). |
| `TurnStage`, `StageState` | `PipelineComponent` with the five components of the four stages (#299); `ComponentState` is idle, busy or failed. |

## Utterances

The microphone is always open: there is no button to start or stop speaking ([ADR 0009](../adr/0009-detect-utterances-with-voice-activity-detection-in-unity.md)). `MicrophoneInput` on `OpenClawChat` cuts its signal into utterances by loudness (`UtteranceDetector`); each one is transcribed by whisper and sent to the agent. With the sequential workflow off, the user can keep talking while earlier utterances are still being transcribed, thought about or spoken: they wait in queues, and the agent takes them oldest first (`Pipeline`). The Sequential workflow dropdown of the Settings window (its start value is `ConversationCoordinator.sequentialTurns`, on by default) selects the older one-utterance-at-a-time workflow, and the Play waiting snippets dropdown (`AgentVoice.PlayWaitingSnippets`) the short sounds while Momo thinks. In the sequential workflow the microphone is closed and typing refused from the first utterance until the reply has been spoken, so only one component works at a time (the reply is still spoken while it streams in) and no queue holds more than one entry. By default the user can talk while the agent speaks, who does not stop for it; with speakers, `MicrophoneInput.muteWhileSpeaking` detects nothing while the agent speaks, so it does not hear itself. The mic button of the status window mutes the microphone, with a bar for its level; the VAD tab of the settings window shows why something was or was not detected (#196).

Details: the summaries of `MicrophoneInput`, `MicrophoneTrace` (debugging output, switched on in the settings file `xrclaw.json`, see [headset-deploy](../agents/headset-deploy.md)), `UtteranceDetector` and `Pipeline`.

## VAD tab

The VAD tab of the settings window (between TTS and Diagnostics; "VAD" is the label's only use of the abbreviation, see [GLOSSARY.md](../../GLOSSARY.md)) shows what `UtteranceDetector` does today, without changing how it detects (#196): a level meter and a timeline of the last seconds with the speech threshold, the background noise detection window and the utterances, the numbers behind them, and the last utterances with the start of their transcript, how each ended, and a play button for the audio as it was sent to whisper. What each part shows, and when it pauses, is in the summaries of `VadTab`, `VadTimeline` and `VadHistory`.

`UtteranceDetector` writes every frame and every finished utterance into a `VadHistory`, which `MicrophoneInput` creates and exposes as `IUtteranceSource.History`. `Pipeline` adds the transcript to it. `VadTab` (with `VadTimeline`, which draws the curves) and the level bar of `StatusWindow` only read it.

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
  Pipeline --> PipelineStatus : Note
  SettingsWindow *-- VadTab
  VadTab *-- VadTimeline
  VadTab --> VadHistory : reads
  StatusWindow --> VadHistory : reads the bar level
  StatusWindow --> PipelineStatus : shows the Note
```

```mermaid
sequenceDiagram
    participant MI as MicrophoneInput
    participant UD as UtteranceDetector
    participant VH as VadHistory
    participant CC as ConversationCoordinator
    participant PL as Pipeline
    participant ST as PipelineStatus
    participant VT as VadTab

    loop every Update while not muted
        MI->>UD: Process samples
        UD->>VH: AddFrame
    end
    Note over UD: an utterance ends
    UD->>VH: AddUtterance
    UD-->>MI: UtteranceDetected
    MI-->>CC: UtteranceDetected samples
    CC->>PL: Submit utterance
    PL->>PL: Transcribe with Whisper
    PL->>VH: SetTranscript
    alt transcript is empty
        PL->>ST: Note Not understood and nothing sent
        Note over VH: row shows empty
    else transcript has text
        PL->>CC: send message
    end
    loop every frame while the VAD tab is open
        VT->>VH: read Frames and Utterances and Stats
        VT->>VT: draw meter and timeline and numbers and list
    end
```

```
Every Update (mic not muted): MicrophoneInput -> UtteranceDetector.Process -> VadHistory.AddFrame
Pause or 30 s cut:  UtteranceDetector -> VadHistory.AddUtterance, then UtteranceDetected -> MicrophoneInput -> ConversationCoordinator -> Pipeline
After whisper:      Pipeline -> VadHistory.SetTranscript; if empty, Pipeline -> PipelineStatus.Note
VAD tab open:       VadTab reads VadHistory every frame and draws
```

Details: the summaries of `VadHistory`, `VadTab`, `VadTimeline` and `UtteranceDetector`.
