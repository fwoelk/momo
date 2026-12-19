using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Serialization;
using UnityEngine.XR.ARFoundation;
using AgentMotion;

/// <summary>
/// Shows the conversation of the <see cref="OpenClawClient"/> of the conversation hub (<see cref="client"/>, the
/// OpenClawChat prefab, #97) in three windows around <see cref="anchor"/> (the steady part of Momo), each facing the
/// camera: the <see cref="ChatWindow"/> on Momo's right, the <see cref="SettingsWindow"/> on its left, and the
/// <see cref="StatusWindow"/> below its face, whose buttons open and close the other two (#104).
/// The conversation itself runs in the <see cref="Pipeline"/>, which this coordinator builds from its fields and the
/// hub's <see cref="OpenClawClient.Workspace"/> (#220, #232, ADR 0021) and updates every frame; the windows show its
/// <see cref="PipelineStatus"/> and <see cref="ConversationLog"/>. If an <see cref="ISpeechToText"/> and an
/// <see cref="IUtteranceSource"/> component sit on the hub next to the client, every utterance goes to it; a typed
/// message discards an utterance in progress. Closing the chat window only hides it: the conversation goes on.
/// The settings window's General tab selects the LLM the agent uses, among those the gateway offers, and its
/// thinking level, among those the gateway offers for the model (<see cref="ModelSettings"/>), and who is speaking, and
/// on the desktop introduces or discards an unknown voice by hand (#91). Its Affect tab shows and steers the affect engine
/// (#252), with the Emotional reaction switch and the voice emotion of the last utterance.
/// While the model or thinking level is changed, the controls are disabled (#65), all but the chat window button.
/// If <see cref="agentVoice"/> is set, replies are also spoken.
/// With a <see cref="VoiceAnalysisServer"/>, the Speaker tab shows what it recognized of the last utterance, and the stored users
/// as <see cref="UserRecognition"/> lists them, with a button to delete one, with their user memory on the gateway
/// (#34, #52).
/// On the desktop the chat window's Text/Voice button switches the <see cref="InteractionMode"/> (issue #32): in text
/// mode the microphone is closed. Without <see cref="textModeAvailable"/> (the headset) there is no Text/Voice button,
/// input field, Send or Clear, and the mode stays voice (#88).
/// On the headset (<see cref="lockWindowsToAnchor"/>) the chat window and the settings window are locked to Momo, who
/// moves (#100): beside her, facing the way she does, level, whatever her mode is, and the General tab gets a switcher
/// for her mode (<see cref="motion"/>). The status window takes the same orientation and hangs straight below her, so
/// like the windows it does not turn with the user's head.
/// </summary>
// After the motion controller (order 100) has moved Momo, so the windows do not lag a frame behind her.
[DefaultExecutionOrder(200)]
public class ConversationCoordinator : MonoBehaviour
{
    [Tooltip("The conversation hub (OpenClawChat prefab): its GameObject also holds the speech-to-text and the utterance source, if any.")]
    [SerializeField] OpenClawClient client;
    [SerializeField] Transform anchor;
    [Tooltip("Offset of the chat window (right) and the settings window (left) from the anchor along the camera's right axis, " +
        "or Momo's with Lock Windows To Anchor, in meters.")]
    [SerializeField] float sideOffset = 0.55f;
    [Tooltip("The headset: the chat window and the settings window stay beside the anchor (Momo), facing the way she does, " +
        "level, instead of facing the camera.")]
    [SerializeField] bool lockWindowsToAnchor;
    [Tooltip("Optional: Momo's motion; adds a switcher for her mode to the General tab of the settings window.")]
    [SerializeField] AgentMotionController motion;
    [Tooltip("Optional: recognizes the emotion and the user of each utterance; shown in the settings window.")]
    [SerializeField, FormerlySerializedAs("voiceEmotion"), FormerlySerializedAs("voiceServer")] VoiceAnalysisServer voiceAnalysisServer;
    [Tooltip("Optional: speaks OpenClaw's replies.")]
    [SerializeField] AgentVoice agentVoice;
    [Tooltip("Optional: the emotion input of the virtual embodiment's face, whose emotion model the Affect tab of the settings window uses.")]
    [SerializeField] EmotionInput emotionInput;
    [Tooltip("Start with the settings window open on its Affect tab.")]
    [SerializeField, FormerlySerializedAs("diagnosticsAtStart"), FormerlySerializedAs("emotionTabAtStart")] bool affectTabAtStart;
    [Tooltip("Whether the user can type: a Text/Voice button, the input field, Send and Clear. Off on the headset, where the mode stays voice.")]
    [SerializeField] bool textModeAvailable = true;
    [Tooltip("One turn at a time, as before the parallel pipeline: listening, then transcribing and analysing, the agent, speaking, and only then listening again. The microphone is closed and typing refused until the reply has been spoken, so no queue holds more than one entry. The value at the start; the Sequential workflow dropdown of the Settings window changes it while the application runs.")]
    [SerializeField] bool sequentialTurns = true;
    [Tooltip("How many of the last messages of the agent session are shown in the chat at the start. 0: none.")]
    [SerializeField] int restoredMessages = 2;
    [Tooltip("At the start, Momo opens the conversation by itself, after the last messages are shown.")]
    [SerializeField] bool openAtStart = true;
    [Tooltip("Minutes of silence since the last message or reply after which the next message starts a conversation.")]
    [SerializeField] float conversationStartMinutes = 5;

    /// <summary>How far the settings window's centre is from Momo: its inner edge is where the chat window's is, though it is wider.</summary>
    public static float SettingsSideOffset(float sideOffset) => sideOffset + (UiKit.SettingsWindowSize.x - UiKit.WindowSize.x) * UiKit.MetersPerPixel / 2;

    /// <summary>How far the lower edges of the three windows lie below the anchor, in meters: half a window's height (#125).</summary>
    public static float LowerEdgeOffset => UiKit.WindowSize.y * UiKit.MetersPerPixel / 2;

    /// <summary>The chat window, with the log and, on the desktop, the input; open at every start.</summary>
    public ChatWindow ChatWindow { get; private set; }

    /// <summary>The status window below Momo's face: stages, status line, and the buttons.</summary>
    public StatusWindow StatusWindow { get; private set; }

    /// <summary>The settings window on Momo's left, which the gear of the status window opens and closes (#89).</summary>
    public SettingsWindow SettingsWindow { get; private set; }

    /// <summary>What the status window's close button does; tests replace it. Ends the app by default (#112).</summary>
    public Action CloseApp { get; set; } = () => AppQuit.Quit();

    /// <summary>The conversation of the user and the agent, which this coordinator shows.</summary>
    public Pipeline Pipeline { get; private set; }

    /// <summary>
    /// Voice or text mode; voice at every start (<see cref="Pipeline.Mode"/>), and always without
    /// <see cref="textModeAvailable"/>. Switching also discards an utterance in progress; the microphone is closed in
    /// text mode and while the switch lasts (<see cref="Pipeline.Switching"/>) or a sequential turn (<see cref="Pipeline.TurnRunning"/>).
    /// </summary>
    public InteractionMode Mode
    {
        get => Pipeline.Mode;
        set
        {
            if (value == Pipeline.Mode || !textModeAvailable)
                return;
            Pipeline.Mode = value;
            utterances?.DiscardUtterance();
            OpenMicrophone();
            ShowTurn();
        }
    }

    // The microphone is open in voice mode, and not while the mode is being switched or a sequential turn is under way.
    void OpenMicrophone()
    {
        if (utterances is Behaviour source && source.enabled != (Mode == InteractionMode.Voice && !Pipeline.InputClosed))
            source.enabled = !source.enabled;
    }

    UserRecognition UserRecognition => Pipeline.UserRecognition;

    IUtteranceSource utterances;
    Camera cam;
    Quaternion level = Quaternion.identity;   // Momo's last yaw, with the headset's locked windows

    void Awake()
    {
        var speechToText = client.GetComponent<ISpeechToText>();
        if (speechToText != null)
            utterances = client.GetComponent<IUtteranceSource>();
        // A missing component is null for the interfaces too, not Unity's fake null.
        Pipeline = new Pipeline(client.Session, utterances != null ? speechToText : null, utterances,
            voiceAnalysisServer != null ? voiceAnalysisServer : null, agentVoice != null ? agentVoice : null,
            () => DateTime.UtcNow, TimeSpan.FromMinutes(conversationStartMinutes), restoredMessages, sequentialTurns,
            new EmptyTranscriptKeeper(Application.persistentDataPath), client.Workspace,
            new AffectLog(Application.persistentDataPath, () => DateTime.UtcNow, () => XrClawConfig.Current.LogAffect),
            HeadsetTakeLook(), XrClawConfig.Current.Stt,
            new LessonLanguage(XrClawConfig.Current.Stt, XrClawConfig.Current.Tts));
        XrClawConfig.Current.ApplyAffect(Pipeline);
        Pipeline.RecordAffectStart();
        Pipeline.MessageSent += OnMessageSent;
        Pipeline.AffectChanged += HeadForCurrentEmotion;
        Pipeline.GesturePlayed += PlayGesture;
        cam = Camera.main;
        BuildUI();
        // At every log level: tools/deploy-headset.sh waits for this line to tell a running app from one stuck at its start.
        Debug.Log($"{AppVersion.Title}: the scene has started");
        if (affectTabAtStart)
        {
            SettingsWindow.Open = true;
            SettingsWindow.Tab = SettingsWindowTab.Affect;
        }
        EnsureEventSystem();
        ShowTurn();
    }

    // After every Awake and OnEnable, so the agent session is connecting.
    void Start() => _ = Pipeline.StartAsync(openAtStart);

    // Only the headset has a camera, so only there is a LookTaker built (#293, ADR 0025); the Editor and laptop stay silent.
    Func<Awaitable<byte[]>> HeadsetTakeLook()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var manager = FindAnyObjectByType<ARCameraManager>();
        if (manager != null)
        {
            lookCamera = new HeadsetLookCamera(manager);
            return lookCamera.TakeLookAsync;
        }
#endif
        return null;
    }

    HeadsetLookCamera lookCamera;

    // The headset closes the camera while it sleeps: start it again on wake (#432).
    void OnApplicationPause(bool paused)
    {
        if (!paused && lookCamera != null)
            _ = lookCamera.RestartAsync();
    }

    void OnDestroy()
    {
        Pipeline.MessageSent -= OnMessageSent;
        Pipeline.AffectChanged -= HeadForCurrentEmotion;
        Pipeline.GesturePlayed -= PlayGesture;
        Pipeline.Dispose();
    }

    // Also called when a signal moved the affect state, so the reply's first sentence is spoken as the new emotion (#247).
    void HeadForCurrentEmotion()
    {
        if (emotionInput != null)
        {
            var c = Pipeline.Affect.Current;
            emotionInput.Smiley.TransitionTo(c.x, c.y, c.z);
        }
    }

    // The agent's head gesture (#7) is played by the sphere, which adds it to its posture. A name that is no head gesture does nothing.
    void PlayGesture(string name)
    {
        if (emotionInput != null && emotionInput.Smiley.TryGetComponent<EmotionPosture>(out var posture))
            posture.Gestures.Play(name);
    }

    void Update()
    {
        Pipeline.Update(Time.deltaTime);
        // The affect engine's current emotion is the smiley's destination: face, posture and voice follow it (docs/adr/0022).
        // With Emotional reaction Off too: then the Affect tab sets the current emotion (#264).
        HeadForCurrentEmotion();
        OpenMicrophone();
        ShowTurn();
        if (SettingsWindow.Open)
            SettingsWindow.Refresh();
    }

    // Shows the chat window and the status window, if they have changed.
    void ShowTurn()
    {
        ChatWindow.Refresh();
        StatusWindow.Refresh();
    }

    void LateUpdate()
    {
        if (anchor == null)
            return;
        if (lockWindowsToAnchor)
        {
            // Momo's +Z axis points at the user, and the user reads a canvas from its back, so the windows turn their
            // forward away from Momo's. The windows take only her yaw, so they stay upright when she tilts.
            // Straight up or down she has no yaw: keep the last one instead of flipping the windows.
            var flat = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            if (flat.sqrMagnitude > 1e-6f)
                level = Quaternion.LookRotation(flat, Vector3.up);
            var facing = level * Quaternion.Euler(0, 180, 0);
            Place(ChatWindow.Root, anchor.position - level * Vector3.right * sideOffset, facing);
            Place(SettingsWindow.Root, anchor.position + level * Vector3.right * SettingsSideOffset(sideOffset), facing);
            Place(StatusWindow.Root, anchor.position - Vector3.up * LowerEdgeOffset, facing);
        }
        else if (cam != null)
        {
            Place(ChatWindow.Root, anchor.position + cam.transform.right * sideOffset);
            Place(SettingsWindow.Root, anchor.position - cam.transform.right * SettingsSideOffset(sideOffset));
            Place(StatusWindow.Root, anchor.position - cam.transform.up * LowerEdgeOffset);
        }
    }

    // Puts a window at a position, parallel to the camera's view, so it looks flat and upright on screen.
    void Place(Transform window, Vector3 position) => Place(window, position, cam.transform.rotation);

    static void Place(Transform window, Vector3 position, Quaternion rotation) => window.SetPositionAndRotation(position, rotation);

    /// <summary>Whether the model or the thinking level is changed now: all controls are disabled meanwhile.</summary>
    public bool SettingsChanging => client.Settings.Changing;

    void BuildUI()
    {
        ChatWindow = new ChatWindow(transform, Pipeline, () => SettingsChanging, textModeAvailable, Send,
            () => Mode = Mode == InteractionMode.Voice ? InteractionMode.Text : InteractionMode.Voice);
        Func<bool> voiceMode = () => Mode == InteractionMode.Voice;
        SettingsWindow = new SettingsWindow(transform, () => SettingsChanging,
            page => new GeneralTab(page, client.Settings,
                motion != null ? () => (int)motion.CurrentMode : null,
                motion != null ? index => motion.SetMode((MotionMode)index) : null,
                () => Pipeline.SequentialTurns, on => Pipeline.SequentialTurns = on,
                agentVoice != null ? () => agentVoice.PlayWaitingSnippets : null,
                agentVoice != null ? on => agentVoice.PlayWaitingSnippets = on : null,
                () => Pipeline.Camera, on => Pipeline.Camera = on),
            view => new TtsTab(view, XrClawConfig.Current.Tts,
                agentVoice != null ? agentVoice.GetComponent<QwenTtsServerTTS>() : null, () => XrClawConfig.Current.Save()),
            utterances != null
                ? view => new VadTab(view, utterances, voiceMode, agentVoice != null ? (Action)agentVoice.Stop : null,
                    XrClawConfig.Current.Pause, () => XrClawConfig.Current.Save())
                : (Func<SettingsWindowView, VadTab>)null,
            // A missing component is null here too, not Unity's fake null.
            view => new AffectTab(view, emotionInput != null ? emotionInput : null, Pipeline,
                voiceAnalysisServer != null ? voiceAnalysisServer.ZoneOf : null, voiceMode,
                () => XrClawConfig.Current.SaveAffect(Pipeline)),
            view => new SttTab(view, XrClawConfig.Current.Stt, () => XrClawConfig.Current.Save()),
            voiceAnalysisServer != null
                ? view => new SpeakerTab(view, UserRecognition, Pipeline, XrClawConfig.Current.Speaker, voiceMode, textModeAvailable,
                    () => XrClawConfig.Current.Save())
                : (Func<SettingsWindowView, SpeakerTab>)null);
        StatusWindow = new StatusWindow(transform, Pipeline, utterances, () => SettingsChanging, ChatWindow, SettingsWindow, () => CloseApp?.Invoke());
    }

    /// <summary>The hint shown, in whichever window (<see cref="PanelHint"/>); null while none is.</summary>
    public string Hint => ChatWindow.Hint ?? StatusWindow.Hint ?? SettingsWindow.Hint;

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
            return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    // Sends a typed message; it discards an utterance in progress.
    void Send(string text)
    {
        if (Pipeline.SendText(text))
            utterances?.DiscardUtterance();
        ShowTurn();
    }

    void OnMessageSent() => ChatWindow.MessageSent();
}
