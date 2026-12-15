# Classes of the chat window

The conversation coordinator (`ConversationCoordinator`) and its three windows, as built in #104 from the architecture approved there; before, in #86–#91 (architecture approved in #81), the chat window was one canvas with a wing. Each window is a plain class with its own world-space panel (a UI Toolkit `UIDocument`, #273–#284) and its own hint box, which shows below the control pointed at. `ConversationCoordinator` owns the turns, the interaction mode, the model selection and the microphone wiring, places the windows around the steady part of Momo (`anchor`), facing the camera on the desktop, and refreshes them every frame: the chat window on the user's right (Momo's -X), the settings window on its left, the status window below its face, placed by its lower edge so that the lower edges of the three windows align (#125). The status window's buttons open and close the chat window (open at every start, closing only hides it) and the settings window (closed at start, opens on its General tab). On the headset (`lockWindowsToAnchor`, #100) the anchor is Momo's `AgentRoot`, which moves with the agent-motion package: the chat window and the settings window then stand beside her, facing the way she does and upright (only her yaw counts), in every mode, and the General tab gets a Movement section (`motion`) that switches her mode. The status window takes the same orientation and hangs straight below her, so it does not turn with the user's head. The window icons are Material Symbols (Apache 2.0) in `Assets/Resources`. The same UI serves the desktop and the headset: `textModeAvailable` is off on the headset, which removes the Text/Voice button, the input field, Send, Clear, and the Introduce section of the Speaker tab.

The status window (#276) is one UI Toolkit panel, `StatusWindowView` (buttons, mic level, status line, component icons, queue markers and hint; prefab `StatusWindow`, UXML and USS in `Assets/UI`). It owns a `TitleBarView` (#125), a panel of its own in a fixed slot below its lower edge, with the close button (#112, #143); `HoverProgress` times the pill that widens while the pointer is over it. `PanelHint` shows the hints of a panel: the tooltip of the element in the UXML, or, for a state, the text of the hidden label `element.state` below it. When a hint shows and hides is in the summary of `PanelHint`; the timing is shared by all windows, so at most one hint shows (#270). `HandleBelowStatusWindow` hangs the handle below that slot, and `HandleLook` draws the handle as a panel too.

The chat window (#277) is a UI Toolkit panel too, `ChatWindowView` (prefab `ChatWindow`, `ChatWindow.uxml` and `.uss`): the log is a `ScrollView` with one `ChatMessage.uxml` per message, rows reused as a reply streams in, and the Text/Voice button, the input field (`TextField`), Send and Clear; their hints and the placeholder are in the UXML. `ChatWindow` keeps the pipeline logic and its public members. Closing the window deactivates it, which drops the panel's tree; on reopening the view binds the new tree and shows the messages, the unsent text, the mode and the locks again. `PanelFont` gives the panels Inter with its semibold face for bold and its italic face. Workspace items (#283) are UI Toolkit too: the prefab `WorkspaceItem` holds the window (`WorkspaceItemView`, `TextItem.uxml` or `WebsiteItem.uxml` by item type, `WorkspaceItem.uss`), and the item adds the title bar (`TitleBarView` from prefab `ItemTitleBar`, with Resize and Pin) and the handle's look (prefab `HandleLook`) below it. The affect log window is such a text item (#282). `UiKit` holds the palette, the window sizes, `MetersPerPixel` and the value formats, and the service recovery window is the prefab `ServiceRecoveryWindow`.

The settings window (#278) is a UI Toolkit panel too, `SettingsWindowView` (prefab `SettingsWindow`, `SettingsWindow.uxml` and `.uss`): the window, the tab headers and the General tab, whose sections are all in the UXML (`GeneralTab` removes those a scene lacks), and the Speaker tab (#206, `SpeakerTab`), with the stored users (`StoredUser.uxml`), the question before deleting one (`DeleteQuestion.uxml`) and the options of the dropdowns (`DropdownOption.uxml`, drawn by `PanelDropdown` in a floating card over the window) as templates. Every element that takes the pointer has its hint as a tooltip in the UXML or the template. The TTS, VAD and Affect tabs are pages of the same UXML (#279, #280, #281), their hints tooltips there too; `TtsTab`, `VadTab` and `AffectTab` find their elements by name and bind each new tree of the panel. `VadTimeline` and `TrajectoryChart` are elements that draw their lines in the panel (`generateVisualContent`). The Affect tab's PAD cube is 3D in front of its plot: `PadCube` with `PadLines` meshes and a small world-space panel per label (`CubeLabel`), beside the window's panel, drawn over it.

What each class does in detail is in its `/// <summary>`.

```mermaid
classDiagram
  direction TB

  class ConversationCoordinator {
    <<MonoBehaviour>>
    -OpenClawClient client
    -Transform anchor
    -float sideOffset
    -bool textModeAvailable
    -EmotionInput emotionInput
    +Pipeline Pipeline
    +InteractionMode Mode
    +bool SettingsChanging
    +ChatWindow ChatWindow
    +StatusWindow StatusWindow
    +SettingsWindow SettingsWindow
    +string Hint
  }

  class ChatWindow {
    +ChatWindow(parent, Pipeline, Func~bool~ locked, bool textInput, Action~string~ send, Action switchMode)
    +Transform Root
    +bool Open
    +string Hint
    +ChatWindowView View
    +Refresh()
    +MessageSent()
  }

  class StatusWindow {
    +StatusWindow(parent, Pipeline, IUtteranceSource, Func~bool~ locked, ChatWindow, SettingsWindow, Action closeApp)
    +Transform Root
    +StatusWindowView View
    +TitleBarView TitleBar
    +string Hint
    +Refresh()
  }

  class ChatWindowView {
    +ModeClicked, SendClicked, ClearClicked
    +string InputText
    +Bind()
    +ShowMessages(lines)
    +ShowMode(text)
    +SetInteractable(name, on)
    +FocusInput()
    +WithoutTextInput()
  }

  class StatusWindowView {
    +GearClicked, MicClicked, ChatClicked
    +ShowMic(muted, tint)
    +ShowLevel(visible, fraction, color)
    +ShowComponent(component, tint, texture)
    +ShowQueue(component, waiting, tint)
    +ShowStatus(text, color)
  }

  class TitleBarView {
    +CloseClicked
    +HoverProgress Hover
    +bool Expanded
  }

  class PanelHint {
    +Func Clock$
    +Tick()$
    +Func StateOf
    +string Text
    +Show(element)
    +Hide(element)
  }

  class SettingsWindow {
    +SettingsWindow(parent, Func~bool~ locked, createSettings, createTts, createVad, createAffect)
    +Transform Root
    +SettingsWindowView View
    +bool Open
    +SettingsWindowTab Tab
    +string Hint
    +Refresh()
  }

  class SettingsWindowTab {
    <<enumeration>>
    Settings
    Tts
    Vad
    Affect
  }

  class UiKit {
    <<static>>
    +Colors
    +Vector2 WindowSize
    +Vector2 SettingsWindowSize
    +float MetersPerPixel
    +Signed(value)$ string
    +LogValue(u, min, max)$ float
  }

  class GeneralTab {
    +GeneralTab(SettingsWindowView, ModelSettings, ...)
    +Refresh()
  }

  class SpeakerTab {
    +SpeakerTab(SettingsWindowView, UserRecognition, Pipeline, SpeakerThresholds, Func~bool~ voiceMode, bool introduceByHand, Action save)
    +Refresh()
    +DeleteQuestion(string user)$ string
  }

  class AffectTab {
    +AffectTab(SettingsWindowView, EmotionInput, Pipeline, zoneOf, Func~bool~ voiceMode, Action save)
    +PadCube Cube
    +Refresh()
  }

  class VadTab {
    +VadTab(SettingsWindowView, IUtteranceSource, Func~bool~ voiceMode, Action stopAgentVoice)
    +Refresh()
  }

  class VadTimeline {
    <<VisualElement>>
    +Draw(VadHistory)
  }

  class VadHistory {
    +Frames
    +Utterances
    +Stats
    +AddFrame()
    +AddUtterance()
    +SetTranscript()
  }

  class IUtteranceSource {
    <<interface>>
    +event UtteranceDetected
    +ListeningState State
    +float Level
    +float SpeechThreshold
    +VadHistory History
    +bool Muted
    +DiscardUtterance()
  }

  class MicrophoneInput {
    <<MonoBehaviour>>
    +bool Muted
  }

  class FakeUtteranceSource {
    <<test>>
    +bool Muted
  }

  class Pipeline {
    +PipelineStatus Status
    +ConversationLog Log
    +UserRecognition UserRecognition
    +LastRecognition
    +VoiceEmotion
    +VoiceEmotionContext
  }

  class ModelSettings {
    +ThinkingMenu
    +bool Changing
    +SelectModel(string)
    +SelectThinking(int)
  }

  class UserRecognition {
    +KnownUsers
    +StoredUsers
    +CollectedVoiceprints
    +Choose(string user)
    +Introduce(string name, bool consent)
    +Discard()
    +DeleteAsync(string user)
  }

  class EmotionInput {
    <<MonoBehaviour>>
    +EmotionSmiley Smiley
    +EmotionModel EmotionModel
    +SelectEmotionModel(EmotionModel)
    +SelectEmotionCategory(string) bool
  }

  class OpenClawClient {
    <<MonoBehaviour>>
    +ModelSettings Settings
  }

  ConversationCoordinator *-- ChatWindow
  ConversationCoordinator *-- StatusWindow
  ConversationCoordinator *-- SettingsWindow
  ConversationCoordinator --> Pipeline : owns, updates
  ConversationCoordinator --> OpenClawClient
  ConversationCoordinator --> IUtteranceSource : utterances, mode
  ConversationCoordinator --> EmotionInput : hands to the Affect tab
  ConversationCoordinator ..> GeneralTab : creates for the settings window
  ConversationCoordinator ..> VadTab : creates for the settings window
  ConversationCoordinator ..> AffectTab : creates for the settings window
  ConversationCoordinator ..> SpeakerTab : creates with a voice analysis server
  ChatWindow *-- ChatWindowView
  ChatWindowView *-- PanelHint
  StatusWindow *-- StatusWindowView
  StatusWindow *-- TitleBarView
  StatusWindowView *-- PanelHint
  TitleBarView *-- PanelHint
  TitleBarView *-- HoverProgress
  SettingsWindow ..> UiKit : window size
  ChatWindow --> Pipeline : log, mode
  StatusWindow --> Pipeline : status (components, queues, line)
  StatusWindow --> IUtteranceSource : mic mutes, level bar
  StatusWindow --> ChatWindow : button flips Open
  StatusWindow --> SettingsWindow : gear flips Open
  SettingsWindow *-- GeneralTab
  SettingsWindow *-- VadTab
  SettingsWindow *-- AffectTab
  SettingsWindow *-- SpeakerTab
  VadTab *-- VadTimeline
  VadTab --> IUtteranceSource : reads History
  IUtteranceSource --> VadHistory
  StatusWindow --> VadHistory : level bar
  Pipeline --> VadHistory : SetTranscript
  SettingsWindow --> SettingsWindowTab
  GeneralTab ..> UiKit
  AffectTab ..> UiKit
  GeneralTab --> ModelSettings
  SpeakerTab --> UserRecognition
  SpeakerTab --> SpeakerThresholds : sliders
  SpeakerTab --> Pipeline : last recognition
  AffectTab --> EmotionInput
  AffectTab --> Pipeline : Emotional reaction, voice emotion
  Pipeline --> UserRecognition
  OpenClawClient --> ModelSettings
  IUtteranceSource <|.. MicrophoneInput
  IUtteranceSource <|.. FakeUtteranceSource
```

## Changes from the approved diagram

From the diagram approved in #104:

- The windows build their canvases at fixed sizes (chat window 400 × 500, settings window 540 × 500 since #196, status window 200 wide), so `ConversationCoordinator` lost its `panelSize` and `metersPerPixel` fields.
- `SettingsWindow` hands its view to each tab through its factory (`createTts`, `createVad`, `createAffect` take the `SettingsWindowView`, #279–#281).
- The VAD tab (#196) sits between TTS and Affect; `createVad` builds it. The Affect tab has no Microphone section and no `IUtteranceSource` parameter. How `VadHistory` is fed is in [pipeline.md](pipeline.md) under "VAD tab".
- The Diagnostics tab became the Affect tab (#252, #262). `createAffect` gets the whole page, not its scrolling content: the page has a fixed top (the PAD cube's and the trajectory chart's cards, the Emotional reaction switch) over a `ScrollView` of its own. The Face section is gone, Emotional reaction moved here from the Settings tab, and Voice recognition moved to the Settings tab, which gets the `Pipeline` and `zoneOf` for it.
- The Settings tab is now called General, and the Speaker tab (#206) sits between it and STT; `createSpeaker` builds it only with a voice analysis server, and without one its header is hidden. It took the Voice recognition, Stored users and Introduce sections from the General tab, and with them `introduceByHand`, the `Pipeline` and the voice mode; the Who is speaking dropdown is gone. The tab headers are as wide as their labels and spread over the row, since six equal ones do not fit.
- The diagram also shows the classes the #104 diagram left out (the tabs' helpers, the sources they read).

From the diagram approved in #81, still true:

- The tabs and the settings window take what they build into, and how they reach the rest, as constructor parameters: `SpeakerTab` (until #206 the Settings tab) gets `introduceByHand` (the conversation coordinator's `textModeAvailable`, #91); `AffectTab` gets the interaction mode.
- Introduce and Discard, which lived in the IMGUI panel, are a section of the Speaker tab (until #206 the Settings tab) on the desktop only (#91).
- Removed, as planned: `EmotionSliderGUI`, `ImguiDropdown`, `MicrophoneInput.DrawPanel`, and the IMGUI drawing of `OpenClawChatGUI` (now `ConversationCoordinator`).
