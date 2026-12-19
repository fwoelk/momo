# Windows

`ConversationCoordinator` and its three windows: status, chat and settings. Each window is a plain class with its own world-space UI Toolkit panel (`UIDocument`) and hint box; the same UI serves desktop and headset. What each class does in detail: its `/// <summary>`. How to build UI Toolkit panels here: [UI Toolkit runbook](../agents/ui-toolkit.md).

## Placement

```
 Settings window          Momo (anchor)          Chat window
 (user's left)                                   (user's right, Momo's -X)
                       ┌────────────────┐
                       │ Status window  │   ← lower edges of all three align
                       └────────────────┘
                         TitleBarView (fixed slot)
                         handle (HandleBelowStatusWindow, HandleLook)
```

`ConversationCoordinator` places the windows around the steady part of Momo (`anchor`) every frame. On the desktop they face the camera. On the headset (`lockWindowsToAnchor`) the anchor is Momo's `AgentRoot`, moved by the agent-motion package: chat and settings windows stand beside her, upright, facing the way she does (only her yaw counts), and the status window hangs straight below her, so nothing turns with the user's head. The chat window is open at every start (closing only hides it); the settings window is closed and opens on General. `textModeAvailable` is off on the headset, which removes Text/Voice, the input field, Send, Clear and the Speaker tab's Introduce section.

## Building blocks

| Window | View, prefab, files | Notes |
| --- | --- | --- |
| Status | `StatusWindowView`, prefab `StatusWindow`, UXML/USS in `Assets/UI` | buttons, mic level, line, component icons, queue markers. Owns `TitleBarView` (close button; `HoverProgress` times the widening pill). |
| Chat | `ChatWindowView`, prefab `ChatWindow`, `ChatWindow.uxml`/`.uss` | log is a `ScrollView` of `ChatMessage.uxml` rows, reused while a reply streams. `ChatWindow` keeps the logic; closing drops the panel tree and reopening rebinds messages, unsent text, mode and locks. |
| Settings | `SettingsWindowView`, prefab `SettingsWindow`, `SettingsWindow.uxml`/`.uss` | six tabs as pages of one UXML: `GeneralTab` (removes sections a scene lacks; on the headset it adds the Movement section, `motion`, that switches Momo's motion mode), `SpeakerTab` (only with a voice analysis server; otherwise its header is hidden), `SttTab`, `TtsTab`, `VadTab`, `AffectTab`. Templates: `StoredUser.uxml`, `DeleteQuestion.uxml`, `DropdownOption.uxml` (drawn by `PanelDropdown` in a floating card). |

Shared pieces:

- **Hints**: every element that takes the pointer has its hint as a tooltip in the UXML or template. `PanelHint` shows the tooltip from the UXML, or for a state the hidden label `element.state`. All windows share one timing, so at most one hint shows.
- **Drawing**: `VadTimeline` and `TrajectoryChart` draw with `generateVisualContent`. The Affect tab's PAD cube is real 3D in front of the panel: `PadCube`, `PadLines` meshes, a small panel per label (`CubeLabel`).
- **Style**: `UiKit` holds palette, window sizes, `MetersPerPixel` and value formats. `PanelFont` gives Inter with semibold and italic faces. Icons are Material Symbols (Apache 2.0) in `Assets/Resources`.
- **Workspace items** are UI Toolkit too: prefab `WorkspaceItem` (`WorkspaceItemView`, `TextItem.uxml` or `WebsiteItem.uxml`, `WorkspaceItem.uss`), with a title bar (`TitleBarView` from `ItemTitleBar`: Resize, Pin) and the handle look (`HandleLook`). The affect log window is a text item; the service recovery window is the prefab `ServiceRecoveryWindow`.

## Classes

Tabs get what they build into and what they reach as constructor parameters; `SettingsWindow` hands its view to each tab's factory.

```mermaid
classDiagram
  direction TB

  class ConversationCoordinator {
    <<MonoBehaviour>>
    -OpenClawClient client
    -Transform anchor
    -bool textModeAvailable
    -EmotionInput emotionInput
    +Pipeline Pipeline
    +InteractionMode Mode
    +ChatWindow ChatWindow
    +StatusWindow StatusWindow
    +SettingsWindow SettingsWindow
  }
  class ChatWindow {
    +bool Open
    +ChatWindowView View
    +Refresh()
    +MessageSent()
  }
  class StatusWindow {
    +StatusWindowView View
    +TitleBarView TitleBar
    +Refresh()
  }
  class SettingsWindow {
    +SettingsWindowView View
    +bool Open
    +SettingsWindowTab Tab
    +Refresh()
  }
  class SettingsWindowTab {
    <<enumeration>>
    General
    Speaker
    Stt
    Tts
    Vad
    Affect
  }
  class ChatWindowView
  class StatusWindowView
  class TitleBarView
  class PanelHint
  class GeneralTab
  class SpeakerTab
  class SttTab
  class TtsTab
  class VadTab
  class AffectTab
  class VadTimeline
  class IUtteranceSource {
    <<interface>>
  }
  class Pipeline
  class ModelSettings
  class UserRecognition
  class EmotionInput {
    <<MonoBehaviour>>
  }
  class OpenClawClient {
    <<MonoBehaviour>>
  }

  ConversationCoordinator *-- ChatWindow
  ConversationCoordinator *-- StatusWindow
  ConversationCoordinator *-- SettingsWindow
  ConversationCoordinator --> Pipeline : owns, updates
  ConversationCoordinator --> OpenClawClient
  ConversationCoordinator --> IUtteranceSource
  ConversationCoordinator --> EmotionInput
  ChatWindow *-- ChatWindowView
  StatusWindow *-- StatusWindowView
  StatusWindow *-- TitleBarView
  ChatWindowView *-- PanelHint
  StatusWindowView *-- PanelHint
  TitleBarView *-- PanelHint
  ChatWindow --> Pipeline : log, mode
  StatusWindow --> Pipeline : status
  StatusWindow --> IUtteranceSource : mute, level
  StatusWindow --> ChatWindow : opens
  StatusWindow --> SettingsWindow : opens
  SettingsWindow --> SettingsWindowTab
  SettingsWindow *-- GeneralTab
  SettingsWindow *-- SpeakerTab
  SettingsWindow *-- SttTab
  SettingsWindow *-- TtsTab
  SettingsWindow *-- VadTab
  SettingsWindow *-- AffectTab
  VadTab *-- VadTimeline
  VadTab --> IUtteranceSource : History
  GeneralTab --> ModelSettings
  SpeakerTab --> UserRecognition
  SpeakerTab --> Pipeline : last recognition
  AffectTab --> EmotionInput
  AffectTab --> Pipeline : Emotional reaction, voice emotion
  OpenClawClient --> ModelSettings
  Pipeline --> UserRecognition
```

Tests replace `MicrophoneInput` with `FakeUtteranceSource`, both implementing `IUtteranceSource`.
