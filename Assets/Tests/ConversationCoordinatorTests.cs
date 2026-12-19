using System;
using System.Text.RegularExpressions;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.TestTools.Utils;
using ClickEvent = UnityEngine.UIElements.ClickEvent;
using Label = UnityEngine.UIElements.Label;
using PointerLeaveEvent = UnityEngine.UIElements.PointerLeaveEvent;
using VisualElement = UnityEngine.UIElements.VisualElement;
using DisplayStyle = UnityEngine.UIElements.DisplayStyle;
using TextField = UnityEngine.UIElements.TextField;
using ScrollView = UnityEngine.UIElements.ScrollView;
using ScrollerVisibility = UnityEngine.UIElements.ScrollerVisibility;
using UIDocument = UnityEngine.UIElements.UIDocument;
using PanelRenderMode = UnityEngine.UIElements.PanelRenderMode;

public partial class ConversationCoordinatorTests
{
    FakeGateway gateway;
    GameObject hub;   // the conversation hub, as in OpenClawChat.prefab
    GameObject go;   // the conversation coordinator, as in ConversationCoordinator.prefab
    FakeSpeechToText speechToText;
    FakeUtteranceSource utterances;
    string originalToken;
    bool runsOpenAtEnd;   // destroying the client fails the runs that are still open, which logs errors
    XrClawConfig originalConfig;   // the developer's xrclaw.json, which the tests neither read nor write

    [SetUp]
    public void SetUp()
    {
        originalToken = Environment.GetEnvironmentVariable(TestUtil.TokenEnvVar);
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, "test-token");
        gateway = new FakeGateway { AutoReply = "Hi!" };
        originalConfig = XrClawConfig.Current;
        XrClawConfig.Current = new XrClawConfig();
    }

    [TearDown]
    public void TearDown()
    {
        LogAssert.ignoreFailingMessages = runsOpenAtEnd;
        UnityEngine.Object.Destroy(go);
        UnityEngine.Object.Destroy(hub);
        UnityEngine.Object.Destroy(eyes);
        UnityEngine.Object.Destroy(momoObject);
        foreach (var eventSystem in UnityEngine.Object.FindObjectsByType<EventSystem>())
            UnityEngine.Object.Destroy(eventSystem.gameObject);
        gateway.Dispose();
        LogAssert.ignoreFailingMessages = false;
        runsOpenAtEnd = false;
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, originalToken);
        XrClawConfig.Current = originalConfig;
    }

    void CreateChat(bool withSpeechToText = false, int restoredMessages = 0, bool openAtStart = false, float conversationStartMinutes = 5,
        bool textModeAvailable = true, bool? sequentialTurns = null, AgentVoice agentVoice = null, VoiceAnalysisServer voiceAnalysisServer = null, EmotionInput emotionInput = null,
        Transform anchor = null, bool lockWindowsToAnchor = false, bool affectTabAtStart = false)
    {
        // Configure the components while inactive so Awake sees the test setup. Composed as in the scenes: the hub
        // (OpenClawChat.prefab) holds the client and the speech services, the conversation coordinator (ConversationCoordinator.prefab) refers to it.
        hub = new GameObject("OpenClawChat");
        hub.SetActive(false);
        var client = hub.AddComponent<OpenClawClient>();
        TestUtil.SetField(client, "baseUrl", gateway.Url);
        // The gateway's events in TestUtil were recorded from the xrclaw agent's session.
        TestUtil.SetField(client, "environment", AppEnvironment.Demo);
        if (withSpeechToText)
        {
            speechToText = hub.AddComponent<FakeSpeechToText>();
            utterances = hub.AddComponent<FakeUtteranceSource>();
        }
        go = new GameObject("ConversationCoordinator");
        go.SetActive(false);
        var chat = go.AddComponent<ConversationCoordinator>();
        TestUtil.SetField(chat, "client", client);
        TestUtil.SetField(chat, "restoredMessages", restoredMessages);
        TestUtil.SetField(chat, "openAtStart", openAtStart);
        TestUtil.SetField(chat, "conversationStartMinutes", conversationStartMinutes);
        TestUtil.SetField(chat, "textModeAvailable", textModeAvailable);
        if (sequentialTurns != null)
            TestUtil.SetField(chat, "sequentialTurns", sequentialTurns.Value);
        if (agentVoice != null)
            TestUtil.SetField(chat, "agentVoice", agentVoice);
        if (voiceAnalysisServer != null)
            TestUtil.SetField(chat, "voiceAnalysisServer", voiceAnalysisServer);
        if (emotionInput != null)
            TestUtil.SetField(chat, "emotionInput", emotionInput);
        if (anchor != null)
            TestUtil.SetField(chat, "anchor", anchor);
        TestUtil.SetField(chat, "lockWindowsToAnchor", lockWindowsToAnchor);
        TestUtil.SetField(chat, "affectTabAtStart", affectTabAtStart);
        hub.SetActive(true);
        go.SetActive(true);
    }

    [Test]
    public async Task Start_ShowsTheLastMessagesOfTheSession()
    {
        gateway.History = TestUtil.SessionHistory;
        CreateChat(restoredMessages: 2);

        await TestUtil.WaitUntil(() => Log.Length > 0);

        Assert.That(Log, Is.EqualTo("<b>You:</b> What time is it?\n\n<b>Momo:</b> It is noon.\n\n"));
    }

    // A voice analysis server that talks to server; the test destroys it.
    static VoiceAnalysisServer CreateVoiceAnalysisServer(FakeHttpServer server)
    {
        var serverObject = new GameObject("VoiceAnalysisServer");
        serverObject.SetActive(false);
        var voiceAnalysisServer = serverObject.AddComponent<VoiceAnalysisServer>();
        TestUtil.SetField(voiceAnalysisServer, "baseUrl", server.Url + "/");
        return voiceAnalysisServer;
    }

    // A part of one of the windows: "ChatWindow/…", "StatusWindow/…" or "SettingsWindow/…".
    Transform Find(string path) => go.transform.Find(path);

    // The title bar below the status window is a UI Toolkit panel of its own (#276); the close button lies in its pill, which the pointer must be over (#125).
    TitleBarView TitleBarPanel => Chat.StatusWindow.TitleBar;
    Task TitleBarReady() => TestUtil.WaitUntil(() => TitleBarPanel.Ready);
    async Task ShowTitleBar()
    {
        await TitleBarReady();
        TitleBarPanel.Hover.Enter();
        TitleBarPanel.Hover.Advance(HoverProgress.Widen);
    }
    async Task ClickClose()
    {
        await TitleBarReady();
        TestUtil.Send<ClickEvent>(TitleBarPanel.Find(TitleBarView.CloseName));
    }
    // The chat window is a UI Toolkit panel (#277); it loads on the frame after it is made.
    ChatWindowView ChatPanel => Chat.ChatWindow.View;
    Task ChatReady() => TestUtil.WaitUntil(() => ChatPanel.Ready);
    VisualElement ChatElement(string name) => ChatPanel.Find(name);
    TextField Input => (TextField)ChatElement(ChatWindowView.InputName);
    // The log as the old single text showed it: each message, then a blank line.
    string Log => ChatPanel.Ready ? string.Concat(UnityEngine.UIElements.UQueryExtensions.Query<Label>(ChatPanel.Root, ChatWindowView.MessageName).ToList().Select(m => m.text + "\n\n")) : "";
    async Task ClickChat(string name)
    {
        await ChatReady();
        TestUtil.Send<ClickEvent>(ChatElement(name));
    }
    // The reply is shown while it streams (#30); the turn is over when the agent run has ended.
    bool Replied => Log.Contains("Momo:") && Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) != ComponentState.Busy;
    // Typing works in text mode only.
    async Task TextMode()
    {
        Chat.Mode = InteractionMode.Text;
        await TestUtil.WaitUntil(() => ChatPanel.Ready && Input.enabledSelf);
    }

    string Placeholder => Input.textEdition.placeholder;
    // The placeholder as the UXML of the chat window has it, in a tree of its own.
    static string UxmlPlaceholder => UnityEngine.UIElements.UQueryExtensions.Q<TextField>(
        Resources.Load<GameObject>("ChatWindow").GetComponentInChildren<UIDocument>().visualTreeAsset.Instantiate(), ChatWindowView.InputName).textEdition.placeholder;
    // The status window is a UI Toolkit panel (#276, #275); it loads on the frame after it is made.
    StatusWindowView StatusPanel => Chat.StatusWindow.View;
    Task StatusReady() => TestUtil.WaitUntil(() => StatusPanel.Ready);
    VisualElement Element(string name) => StatusPanel.Find(name);
    Label Status => (Label)Element(StatusWindowView.StatusName);
    string StatusLine => StatusPanel.Ready ? Status.text : null;
    Color StatusColor => Status.style.color.value;
    Color ComponentColor(string component) => Element(component).style.unityBackgroundImageTintColor.value;
    string AgentRunIcon
    {
        get
        {
            var icon = StatusPanel.Ready ? Element("Agent").style.backgroundImage.value.texture : null;
            return icon != null ? icon.name : null;
        }
    }
    bool CrossShown => Element(StatusWindowView.CrossName).ClassListContains("shown");
    bool LevelShown => !Element(StatusWindowView.LevelName).ClassListContains("hidden");
    float LevelFraction => Element(StatusWindowView.FillName).style.width.value.value / 100;
    Color LevelColor => Element(StatusWindowView.FillName).style.backgroundColor.value;
    // The hint texts are in the UXML: the tooltip of an element, and the text of the hidden label of a state.
    string Tooltip(string name) => Element(name).tooltip;
    string Variant(string name) => ((Label)Element(name)).text;
    // The pointer enters or leaves an element of the panel, or clicks it.
    void PointerEnter(string name) => TestUtil.PointAt(Element(name));
    void PointerLeave(string name) => TestUtil.Send<PointerLeaveEvent>(Element(name));
    async Task Click(string name)
    {
        await StatusReady();
        TestUtil.Send<ClickEvent>(Element(name));
    }
    // The window of the status window panel: its surface, in pixels from its lower left corner, y up.
    Rect WindowRect => new Rect(0, 0, StatusWindowView.WindowWidth, StatusPanel.WindowHeight);
    // The bounds of an element of the panel in the window's pixels, y up from its lower edge.
    Rect WindowBounds(string name)
    {
        var surface = StatusPanel.Bounds(StatusWindowView.SurfaceName);
        var bounds = StatusPanel.Bounds(name);
        return Rect.MinMaxRect(bounds.xMin - surface.xMin, surface.yMax - bounds.yMax, bounds.xMax - surface.xMin, surface.yMax - bounds.yMin);
    }
    string LastMessage => gateway.Messages[gateway.Messages.Count - 1];
    string[] Models => gateway.Received.FindAll(f => (string)f["method"] == "sessions.patch").ConvertAll(f => (string)f.SelectToken("params.model")).ToArray();

    [Test]
    public async Task WhileTheThinkingLevelChanges_AllControlsOfTheChatWindowAreDisabled()
    {
        CreateChat();
        await TextMode();
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable && ChatPanel.Interactable("Clear"));
        gateway.HoldPatch = new TaskCompletionSource<bool>();

        var change = settings.SelectThinking(2);
        await TestUtil.WaitUntil(() => !ChatPanel.Interactable("Clear"));
        Assert.That(new[] { Input.enabledSelf, ChatPanel.Interactable("Send"), ChatPanel.Interactable("Mode") }, Is.All.False);

        gateway.HoldPatch.SetResult(true);
        await change;
        await TestUtil.WaitUntil(() => ChatPanel.Interactable("Clear"));
        Assert.That(new[] { Input.enabledSelf, ChatPanel.Interactable("Send"), ChatPanel.Interactable("Mode") }, Is.All.True);
    }

    // Windows locked to Momo (#100)

    GameObject eyes;   // the camera of the user
    GameObject momoObject;

    GameObject Momo(Vector3 position, Quaternion rotation)
    {
        momoObject = new GameObject("Momo");
        momoObject.transform.SetPositionAndRotation(position, rotation);
        return momoObject;
    }

    void CreateLockedChat(GameObject momo)
    {
        eyes = new GameObject("Eyes", typeof(Camera)) { tag = "MainCamera" };
        CreateChat(anchor: momo.transform, lockWindowsToAnchor: true);
    }

    [Test]
    public async Task TheLowerEdgesOfTheChatWindow_TheSettingsWindow_AndTheStatusWindowAlign()
    {
        var momo = Momo(new Vector3(1, 1.6f, 2), Quaternion.Euler(0, 30, 0));
        CreateLockedChat(momo);
        await Awaitable.NextFrameAsync();

        var half = UiKit.WindowSize.y * UiKit.MetersPerPixel / 2;
        var statusBottom = Find("StatusWindow").position.y;   // the status window hangs from its lower edge
        Assert.That(Find("ChatWindow").position.y - half, Is.EqualTo(statusBottom).Within(1e-4f));
        Assert.That(Find("SettingsWindow").position.y - half, Is.EqualTo(statusBottom).Within(1e-4f));
    }

    [Test]
    public async Task TheSettingsWindow_IsWiderThanTheChatWindow_AndItsInnerEdgeIsAsFarFromMomoAsTheChatWindows()
    {
        var momo = Momo(new Vector3(1, 1.6f, 2), Quaternion.Euler(0, 30, 0));
        CreateLockedChat(momo);
        await Awaitable.NextFrameAsync();

        await ChatReady();
        await TestUtil.WaitUntil(() => ChatPanel.Bounds(ChatWindowView.SurfaceName).width > 0);
        var chat = Find("ChatWindow");
        var chatSize = ChatPanel.Bounds(ChatWindowView.SurfaceName).size;   // in panel pixels, which are the canvas pixels
        var settings = Find("SettingsWindow");
        SettingsWindow.Open = true;
        await TestUtil.WaitUntil(() => SettingsPanel.Bounds(SettingsWindowView.SurfaceName).width > 0);
        var settingsSize = SettingsPanel.Bounds(SettingsWindowView.SurfaceName).size;
        Assert.That(settingsSize.x, Is.GreaterThan(chatSize.x));
        Assert.That(settingsSize.y, Is.EqualTo(chatSize.y).Within(0.01f), "the lower edges still align");
        var chatInner = Vector3.Distance(chat.position, momo.transform.position) - chatSize.x * UiKit.MetersPerPixel / 2;
        var settingsInner = Vector3.Distance(settings.position, momo.transform.position) - settingsSize.x * UiKit.MetersPerPixel / 2;
        Assert.That(settingsInner, Is.EqualTo(chatInner).Within(0.001f));
    }

    [Test]
    public async Task LockedToMomo_TheChatWindowIsOnTheUsersRight_AndTheSettingsWindowOnTheLeft_ReadableFromMomosFront()
    {
        // Momo faces +X, and her +Z axis points at the user.
        var momo = Momo(new Vector3(1, 1.6f, 2), Quaternion.Euler(0, 30, 0));
        CreateLockedChat(momo);
        await Awaitable.NextFrameAsync();

        var chat = Find("ChatWindow");
        var settings = Find("SettingsWindow");
        var sideOffset = 0.55f;   // the default
        Assert.That(chat.position, Is.EqualTo(momo.transform.position - momo.transform.right * sideOffset).Using(Vector3EqualityComparer.Instance));
        Assert.That(settings.position, Is.EqualTo(momo.transform.position + momo.transform.right * ConversationCoordinator.SettingsSideOffset(sideOffset)).Using(Vector3EqualityComparer.Instance));
        // A canvas reads from its back: its forward points away from whoever reads it, here the user in front of Momo.
        Assert.That(chat.forward, Is.EqualTo(-momo.transform.forward).Using(Vector3EqualityComparer.Instance));
        Assert.That(settings.forward, Is.EqualTo(-momo.transform.forward).Using(Vector3EqualityComparer.Instance));
    }

    [Test]
    public async Task LockedToMomo_TheWindowsFollowHer_AndStayLevelWhenSheTilts()
    {
        var momo = Momo(Vector3.zero, Quaternion.identity);
        CreateLockedChat(momo);
        await Awaitable.NextFrameAsync();

        momo.transform.SetPositionAndRotation(new Vector3(-2, 1, 3), Quaternion.Euler(20, 140, 0));
        await Awaitable.NextFrameAsync();

        var chat = Find("ChatWindow");
        var level = Quaternion.Euler(0, 140, 0);
        Assert.That(chat.position, Is.EqualTo(momo.transform.position - level * Vector3.right * 0.55f).Using(Vector3EqualityComparer.Instance));
        Assert.That(chat.right.y, Is.EqualTo(0).Within(1e-4f), "roll");
        Assert.That(chat.up.y, Is.EqualTo(1).Within(1e-4f), "upright although Momo is pitched");
    }

    [Test]
    public async Task LockedToMomo_WhenSheLooksStraightUpOrDown_TheWindowsKeepTheirLastYaw()
    {
        var momo = Momo(new Vector3(0, 1.6f, 2), Quaternion.Euler(0, 140, 0));
        CreateLockedChat(momo);
        await Awaitable.NextFrameAsync();
        var chat = Find("ChatWindow");
        var status = Find("StatusWindow");
        var rotation = chat.rotation;

        foreach (var pitch in new[] { 90f, -90f })
        {
            momo.transform.rotation = Quaternion.Euler(pitch, 140, 0);
            await Awaitable.NextFrameAsync();

            Assert.That(chat.rotation, Is.EqualTo(rotation).Using(new QuaternionEqualityComparer(1e-3f)), "pitch " + pitch);
            Assert.That(status.rotation, Is.EqualTo(rotation).Using(new QuaternionEqualityComparer(1e-3f)), "pitch " + pitch);
        }
    }

    [Test]
    public async Task LockedToMomo_TheStatusWindowTakesTheWindowsOrientation_AndDoesNotTurnWithTheHead()
    {
        var momo = Momo(new Vector3(0, 1.6f, 2), Quaternion.Euler(20, 140, 0));
        CreateLockedChat(momo);
        eyes.transform.rotation = Quaternion.Euler(0, 70, 0);
        await Awaitable.NextFrameAsync();

        var status = Find("StatusWindow");
        Assert.That(status.rotation, Is.EqualTo(Find("ChatWindow").rotation).Using(QuaternionEqualityComparer.Instance));
        Assert.That(status.forward, Is.EqualTo(Quaternion.Euler(0, 320, 0) * Vector3.forward).Using(Vector3EqualityComparer.Instance),
            "readable from Momo's front, with only her yaw");
        Assert.That(status.up.y, Is.EqualTo(1).Within(1e-4f), "upright although Momo is pitched");
        Assert.That(status.position, Is.EqualTo(momo.transform.position - Vector3.up * ConversationCoordinator.LowerEdgeOffset).Using(Vector3EqualityComparer.Instance));

        eyes.transform.rotation = Quaternion.Euler(30, -100, 0);
        await Awaitable.NextFrameAsync();

        Assert.That(status.forward, Is.EqualTo(Quaternion.Euler(0, 320, 0) * Vector3.forward).Using(Vector3EqualityComparer.Instance),
            "the user turning the head does not turn it");
    }

    [Test]
    public async Task NotLocked_TheWindowsAndTheStatusWindowFaceTheCamera_AsOnTheDesktop()
    {
        var momo = Momo(new Vector3(0, 1.6f, 2), Quaternion.Euler(0, 90, 0));
        eyes = new GameObject("Eyes", typeof(Camera)) { tag = "MainCamera" };
        eyes.transform.rotation = Quaternion.Euler(0, 20, 0);
        CreateChat(anchor: momo.transform);
        await Awaitable.NextFrameAsync();

        Assert.That(Find("ChatWindow").rotation, Is.EqualTo(eyes.transform.rotation).Using(QuaternionEqualityComparer.Instance));
        Assert.That(Find("ChatWindow").position, Is.EqualTo(momo.transform.position + eyes.transform.right * 0.55f).Using(Vector3EqualityComparer.Instance));
        Assert.That(Find("StatusWindow").rotation, Is.EqualTo(eyes.transform.rotation).Using(QuaternionEqualityComparer.Instance));
    }

    [Test]
    public async Task Awake_BuildsAWorldSpacePanelAndAnEventSystem()
    {
        CreateChat();
        await ChatReady();

        Assert.That(Find("ChatWindow").GetComponentInChildren<UIDocument>().panelSettings.renderMode, Is.EqualTo(PanelRenderMode.WorldSpace));
        Assert.That(ChatElement("Send"), Is.Not.Null);
        Assert.That(ChatElement("Clear"), Is.Not.Null);
        Assert.That(ChatElement("Log"), Is.InstanceOf<ScrollView>());
        Assert.That(((ScrollView)ChatElement("Log")).verticalScrollerVisibility, Is.EqualTo(ScrollerVisibility.Auto), "the scroller shows only while the log is longer than the window");
        Assert.That(((ScrollView)ChatElement("Log")).touchScrollBehavior, Is.EqualTo(ScrollView.TouchScrollBehavior.Clamped), "a drag stops at the ends, as the clamped ScrollRect did");
        Assert.That(EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null);
    }

    [Test]
    public async Task TheModeButtonIsLeftOfTheInput_AndClearSetApartFromSend()
    {
        CreateChat(withSpeechToText: true);
        await ChatReady();
        await TestUtil.WaitUntil(() => ChatPanel.Bounds("Clear").width > 0);

        Rect Bounds(string name) => ChatPanel.Bounds(name);
        Assert.That(Bounds("Mode").xMin, Is.EqualTo(Bounds("Surface").xMin + 16).Within(0.01f));
        Assert.That(Bounds("Input").xMin, Is.EqualTo(Bounds("Mode").xMax + 8).Within(0.01f));
        Assert.That(Bounds("Input").xMax, Is.EqualTo(Bounds("Send").xMin - 8).Within(0.01f));
        Assert.That(Bounds("Clear").xMin, Is.EqualTo(Bounds("Send").xMax + 16).Within(0.01f));
    }

    ConversationCoordinator Chat => go.GetComponent<ConversationCoordinator>();
    bool ChatWindowOpen => Find("ChatWindow").gameObject.activeSelf;

    [Test]
    public async Task Mode_IsVoiceAtStartAndTheTextVoiceButtonSwitchesItAndTheMicrophone()
    {
        CreateChat(withSpeechToText: true);
        await ChatReady();
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Voice));
        Assert.That(((Label)ChatElement("Mode")).text, Is.EqualTo("Voice"));

        await ClickChat("Mode");
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Text));
        Assert.That(utterances.enabled, Is.False);
        Assert.That(utterances.Discarded, Is.EqualTo(1));
        Assert.That(((Label)ChatElement("Mode")).text, Is.EqualTo("Text"));
        Assert.That(utterances.Muted, Is.False, "switching the mode does not mute");
        Assert.That(ChatPanel.Interactable("Mode"), Is.False, "the button waits until the switch is over");
        Assert.That(Input.enabledSelf, Is.False, "and so does typing");
        await Awaitable.NextFrameAsync();
        Assert.That(ChatPanel.Interactable("Mode"), Is.True);
        Assert.That(Input.enabledSelf, Is.True, "text mode: typing works");

        await ClickChat("Mode");
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Voice));
        Assert.That(utterances.enabled, Is.False, "closed while the switch lasts");
        await Awaitable.NextFrameAsync();
        Assert.That(utterances.enabled, Is.True);
    }

    [Test]
    public async Task TitleBar_ShowsTheAppNameAndVersion_InItsPill()
    {
        CreateChat();
        await TitleBarReady();

        Assert.That(((Label)TitleBarPanel.Find(TitleBarView.VersionName)).text, Is.EqualTo(AppVersion.Title));
    }

    [Test]
    public async Task MicButton_MutesAndUnmutesTheUtteranceSource()
    {
        CreateChat(withSpeechToText: true);
        Assert.That(utterances.Muted, Is.False);

        await Click("Mic");
        await Awaitable.NextFrameAsync();
        Assert.That(utterances.Muted, Is.True);
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Voice), "muting keeps the mode");
        Assert.That(StatusLine, Is.EqualTo(StatusWindow.MutedStatus));
        Assert.That(CrossShown, Is.True, "crossed out");
        Assert.That(LevelShown, Is.True, "the level bar stays");

        await Click("Mic");
        await Awaitable.NextFrameAsync();
        Assert.That(utterances.Muted, Is.False);
        Assert.That(StatusLine, Is.Empty, "the line is blank while idle with a working microphone");
        Assert.That(CrossShown, Is.False);
    }

    [Test]
    public async Task Sequential_MicButtonCanMuteAndUnmuteWhileMomoIsSpeaking()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out _, out var tts, out var voice);
        try
        {
            tts.Hold = true;
            CreateChat(withSpeechToText: true, agentVoice: voice);
            speechToText.Transcript = "Hello";
            utterances.Detect(new float[16000], 16000);

            await TestUtil.WaitUntil(() => voice.IsSpeaking);
            Assert.That(Chat.Pipeline.InputClosed, Is.True, "speaking is under way");

            await StatusReady();
            Assert.That(StatusPanel.Interactable("Mic"), Is.True, "mic button is enabled while speaking");
            Assert.That(((MonoBehaviour)utterances).enabled, Is.False, "recording capture remains deferred while speaking");

            await Click("Mic");
            await Awaitable.NextFrameAsync();
            Assert.That(utterances.Muted, Is.True);
            Assert.That(CrossShown, Is.True);
            Assert.That(StatusLine, Is.EqualTo(StatusWindow.MutedStatus));

            await Click("Mic");
            await Awaitable.NextFrameAsync();
            Assert.That(utterances.Muted, Is.False);
            Assert.That(CrossShown, Is.False);
            Assert.That(StatusLine, Is.Empty);
            Assert.That(((MonoBehaviour)utterances).enabled, Is.False, "unmuting during speech does not start capture early");

            tts.Hold = false;
            tts.Finish(0);
            await TestUtil.WaitUntil(() => !Chat.Pipeline.TurnRunning);
            await Awaitable.NextFrameAsync();
            Assert.That(((MonoBehaviour)utterances).enabled, Is.True, "recording capture resumes once speaking finishes");
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task Sequential_MutedWhileSpeaking_RemainsMutedWhenSpeakingFinishes()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out _, out var tts, out var voice);
        try
        {
            tts.Hold = true;
            CreateChat(withSpeechToText: true, agentVoice: voice);
            speechToText.Transcript = "Hello";
            utterances.Detect(new float[16000], 16000);

            await TestUtil.WaitUntil(() => voice.IsSpeaking);
            await Click("Mic");
            await Awaitable.NextFrameAsync();
            Assert.That(utterances.Muted, Is.True);

            tts.Hold = false;
            tts.Finish(0);
            await TestUtil.WaitUntil(() => !Chat.Pipeline.TurnRunning);
            await Awaitable.NextFrameAsync();

            Assert.That(utterances.Muted, Is.True, "remains muted after speech ends");
            Assert.That(CrossShown, Is.True);
            Assert.That(StatusLine, Is.EqualTo(StatusWindow.MutedStatus));
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task LevelBar_IsEmptyWhileMuted()
    {
        CreateChat(withSpeechToText: true);
        utterances.History.AddFrame(new VadFrame(0.1f, 0.01f, true, true));

        await Click("Mic");
        await Awaitable.NextFrameAsync();

        Assert.That(LevelFraction, Is.EqualTo(0));
    }

    [Test]
    public async Task WithoutTextMode_ThereIsNoTextVoiceButtonInputSendOrClear_AndTheModeStaysVoice()
    {
        CreateChat(withSpeechToText: true, textModeAvailable: false);
        await StatusReady();

        await ChatReady();
        Assert.That(new[] { ChatElement("Mode"), ChatElement("Input"), ChatElement("Send"), ChatElement("Clear") }, Is.All.Null);
        Assert.That(Element("Mic"), Is.Not.Null);
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Voice));
        await Click("Mic");
        Assert.That(utterances.Muted, Is.True);
        Chat.Mode = InteractionMode.Text;
        Assert.That(Chat.Mode, Is.EqualTo(InteractionMode.Voice), "not even from code");
    }

    [Test]
    public async Task WithoutTextMode_TheMicButtonIsDisabledWhileASettingChanges()
    {
        CreateChat(textModeAvailable: false);
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable && !Chat.SettingsChanging);
        gateway.HoldPatch = new TaskCompletionSource<bool>();

        var change = settings.SelectThinking(2);
        await TestUtil.WaitUntil(() => Chat.SettingsChanging);
        await Awaitable.NextFrameAsync();
        Assert.That(StatusPanel.Interactable("Mic"), Is.False);

        gateway.HoldPatch.SetResult(true);
        await change;
    }

    [Test]
    public async Task TextMode_TheStatusLineShowsNoMicrophoneState()
    {
        CreateChat(withSpeechToText: true);

        Chat.Mode = InteractionMode.Text;
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.Empty);
        Assert.That(Placeholder, Is.EqualTo(UxmlPlaceholder));
        Assert.That(StatusPanel.Interactable("Mic"), Is.False, "mic button is disabled in text mode");
    }

    [Test]
    public async Task Utterance_IsTranscribedAndSent()
    {
        CreateChat(withSpeechToText: true);
        speechToText.Transcript = "Hello Momo";

        utterances.Detect(new float[16000], 16000);
        await TestUtil.WaitUntil(() => Replied);

        StringAssert.Contains("<b>unknown voice:</b> Hello Momo\n", Log);
        Assert.That(LastMessage, Is.EqualTo("cue: {\"speaker\":\"unknown voice\",\"agent_mood\":{\"category\":\"trust\",\"pleasure\":0.56,\"arousal\":-0.17,\"dominance\":0.49},\"camera\":\"off\"}\nHello Momo"));
    }

    [Test]
    public async Task Send_DiscardsTheUtteranceInProgress()
    {
        CreateChat(withSpeechToText: true);
        await TextMode();
        Input.value = "Hello";

        await ClickChat("Send");
        await TestUtil.WaitUntil(() => Replied);

        Assert.That(utterances.Discarded, Is.EqualTo(2), "once by the switch to text mode, once by the message");
    }

    // In voice mode the status line is blank while idle, except for a muted or missing microphone; the input field only
    // asks for a message (#54, #124, #136).
    [TestCase(ListeningState.Listening, "")]
    [TestCase(ListeningState.HearingSpeech, "")]
    [TestCase(ListeningState.AgentSpeaking, "")]
    [TestCase(ListeningState.Muted, StatusWindow.MutedStatus)]
    [TestCase(ListeningState.NoMicrophone, StatusWindow.NoMicrophoneStatus)]
    public async Task StatusLine_ShowsWhatTheMicrophoneIsDoing(ListeningState state, string status)
    {
        CreateChat(withSpeechToText: true);

        utterances.State = state;
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.EqualTo(status));
        Assert.That(Placeholder, Is.EqualTo(UxmlPlaceholder));
    }

    [Test]
    public async Task WithoutSpeechToText_TheStatusLineShowsNoMicrophoneState()
    {
        CreateChat();
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.Empty);
        Assert.That(Placeholder, Is.EqualTo(UxmlPlaceholder));
    }

    [Test]
    public async Task StatusLine_ShowsAFailureInRed_AlsoWhileTheMicrophoneListens()
    {
        LogAssert.Expect(LogType.Error, new Regex("Speech recognition: "));
        CreateChat(withSpeechToText: true);
        speechToText.Transcript = null;

        utterances.Detect(new float[16000], 16000);
        await TestUtil.WaitUntil(() => StatusLine == PipelineStatus.TranscriptionFailed);
        await Awaitable.NextFrameAsync();

        Assert.That(utterances.State, Is.EqualTo(ListeningState.Listening));
        Assert.That(StatusLine, Is.EqualTo(PipelineStatus.TranscriptionFailed));
        Assert.That(StatusColor, Is.EqualTo(UiKit.Colors.Failed));
    }

    [Test]
    public async Task StatusLine_SaysInGreyThatNothingWasUnderstood_ForAnEmptyTranscript_AndTranscribingFallsBack()
    {
        CreateChat(withSpeechToText: true);
        speechToText.Transcript = "";

        utterances.Detect(new float[16000], 16000);
        await TestUtil.WaitUntil(() => speechToText.Requests == 1 && Chat.Pipeline.Status.StateOf(PipelineComponent.SpeechToText) == ComponentState.Idle);
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.EqualTo(PipelineStatus.NotUnderstood));
        Assert.That(StatusColor, Is.Not.EqualTo(UiKit.Colors.Failed), "grey, not red: not a failure");
        Assert.That(gateway.Messages, Is.Empty, "nothing is sent");
    }

    // #124: the microphone texts show only while the microphone is muted or missing, and only in voice mode.
    [TestCase(ListeningState.Listening, InteractionMode.Voice, "")]
    [TestCase(ListeningState.AgentSpeaking, InteractionMode.Voice, "")]
    [TestCase(ListeningState.Muted, InteractionMode.Voice, StatusWindow.MutedStatus)]
    [TestCase(ListeningState.NoMicrophone, InteractionMode.Voice, StatusWindow.NoMicrophoneStatus)]
    [TestCase(ListeningState.Muted, InteractionMode.Text, "")]
    [TestCase(ListeningState.NoMicrophone, InteractionMode.Text, "")]
    public async Task StatusLine_MicrophoneTextsShowOnlyWhenTheyOccur(ListeningState state, InteractionMode mode, string expected)
    {
        CreateChat(withSpeechToText: true);
        Chat.Mode = mode;

        utterances.State = state;
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.EqualTo(expected));
    }

    // #124: a failed agent run shows the icon of the activity that failed, red, until a few seconds have passed.
    [TestCase(null, "ThinkingIcon", PipelineStatus.ThinkingFailed)]
    [TestCase("web_search", "LookingUpIcon", PipelineStatus.WorkingFailed)]
    [TestCase("read", "RememberingIcon", PipelineStatus.RememberingFailed)]
    public async Task AgentRun_Failure_ShowsTheIconOfTheActivityThatFailed_UntilTheRedClears(string tool, string icon, string text)
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        gateway.AutoReply = null;
        CreateChat(withSpeechToText: true);
        await TextMode();
        Input.value = "Weather?";
        await ClickChat("Send");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;
        gateway.Send(TestUtil.RunEvent("start", run));
        await TestUtil.WaitUntil(() => Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Busy && Chat.Pipeline.Status.Activity == AgentActivity.Thinking);
        if (tool != null)
        {
            gateway.Send(TestUtil.ToolEvent("start", tool, runId: run));
            await TestUtil.WaitUntil(() => AgentRunIcon == icon);
        }

        gateway.Send(TestUtil.ChatError(run, "boom"));
        await TestUtil.WaitUntil(() => StatusLine == text);
        await Awaitable.NextFrameAsync();

        Assert.That(AgentRunIcon, Is.EqualTo(icon));
        Assert.That(ComponentColor("Agent"), Is.EqualTo(UiKit.Colors.Failed));
        Assert.That(StatusColor, Is.EqualTo(UiKit.Colors.Failed));

        Chat.Pipeline.Update(PipelineStatus.FailureSeconds);
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.Empty);
        Assert.That(StatusColor, Is.Not.EqualTo(UiKit.Colors.Failed));
        Assert.That(AgentRunIcon, Is.EqualTo("ThinkingIcon"));
        foreach (var component in new[] { "SpeechToText", "VoiceAnalysis", "Agent" })
            Assert.That(ComponentColor(component), Is.EqualTo(UiKit.Colors.TextDim), component + " is grey");
    }

    // #295: while the agent's look tool runs, the agent-run icon is the red camera and the status line says so; afterwards both are as before.
    [Test]
    public async Task WhileMomoLooks_TheAgentRunIconIsTheRedCamera_AndTheStatusLineSaysMomoIsLooking()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        // The session shows Looking only when the cue line says the camera is on (AgentSessionLookTests); the window follows that model.
        Chat.Pipeline.Status.Start(PipelineComponent.Agent);
        Chat.Pipeline.Status.SetActivity(AgentActivity.Looking);
        await TestUtil.WaitUntil(() => AgentRunIcon == "CameraIcon");
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.EqualTo(StatusWindow.LookingStatus));
        Assert.That(StatusColor, Is.EqualTo(UiKit.Colors.TextDim));
        Assert.That(Element(StatusWindowView.LookName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the camera in the status line");
        Assert.That(ComponentColor("Agent").r, Is.GreaterThan(0.7f), "the agent-run icon is red");
        Assert.That(ComponentColor("Agent").g, Is.LessThan(0.3f), "the agent-run icon is red");

        Chat.Pipeline.Status.SetActivity(AgentActivity.Thinking);
        Chat.Pipeline.Status.Finish(PipelineComponent.Agent);
        await TestUtil.WaitUntil(() => AgentRunIcon == "ThinkingIcon");
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.Empty);
        Assert.That(Element(StatusWindowView.LookName).resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "the camera in the status line is gone");
    }

    // #295: the looking note must not hide an error or a backlog in the status line.
    [Test]
    public async Task WhileMomoLooks_AnErrorInTheStatusLine_StaysAheadOfTheLookingNote()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        Chat.Pipeline.Status.Start(PipelineComponent.Agent);
        Chat.Pipeline.Status.SetActivity(AgentActivity.Looking);
        await TestUtil.WaitUntil(() => Chat.Pipeline.Status.Activity == AgentActivity.Looking);
        await Awaitable.NextFrameAsync();

        Chat.Pipeline.Status.Fail(PipelineComponent.Tts, PipelineStatus.SpeakingFailed);
        await Awaitable.NextFrameAsync();

        Assert.That(StatusLine, Is.EqualTo(PipelineStatus.SpeakingFailed), "the error wins over the looking note");
        Assert.That(StatusColor, Is.EqualTo(UiKit.Colors.Failed));
        Assert.That(Element(StatusWindowView.LookName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the camera stays");
    }

    [Test]
    public async Task Send_ShowsMessageAndReplyAndClearsInput()
    {
        CreateChat();
        await TextMode();
        Input.value = "  Hello  ";

        await ClickChat("Send");
        await TestUtil.WaitUntil(() => Replied);

        StringAssert.Contains("<b>guest:</b> Hello\n", Log);
        StringAssert.Contains("<b>Momo:</b> Hi!", Log);
        Assert.That(Input.value, Is.Empty);
        await TestUtil.WaitUntil(() => Input.enabledSelf);   // not while the preselected model is set (#65)
        Assert.That(LastMessage, Is.EqualTo("cue: {\"speaker\":\"guest\",\"agent_mood\":{\"category\":\"trust\",\"pleasure\":0.56,\"arousal\":-0.17,\"dominance\":0.49},\"camera\":\"off\"}\nHello"));
    }

    [Test]
    public async Task EmotionalReactionOff_TheMessageToTheGatewayHasNoAgentMood()
    {
        CreateChat();
        await TextMode();
        Chat.Pipeline.EmotionalReaction = false;
        Input.value = "Hello";

        await ClickChat("Send");
        await TestUtil.WaitUntil(() => Replied);

        Assert.That(LastMessage, Is.EqualTo("cue: {\"speaker\":\"guest\",\"camera\":\"off\"}\nHello"));
    }

    [Test]
    public async Task Send_Refused_ShowsError()
    {
        LogAssert.Expect(LogType.Error, new Regex("OpenClaw: the agent's reply failed"));
        gateway.RefuseChat = "boom";
        CreateChat();
        await TextMode();
        Input.value = "Hello";

        await ClickChat("Send");
        await TestUtil.WaitUntil(() => Log.Contains("Error:"));

        StringAssert.Contains("boom", Log);
        await StatusReady();
        Assert.That(StatusLine, Is.EqualTo(PipelineStatus.SendingFailed));
        // The preselected model may still be set on the session; the controls are disabled until it is (#65).
        await TestUtil.WaitUntil(() => !go.GetComponent<ConversationCoordinator>().SettingsChanging);
        await Awaitable.NextFrameAsync();
        Assert.That(ChatPanel.Interactable("Send"), Is.True);
    }

    [Test]
    public async Task Stages_TheMicrophoneStartsTheListeningStage_WhichFallsBackWithoutAnUtterance()
    {
        CreateChat(withSpeechToText: true);

        utterances.State = ListeningState.HearingSpeech;
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        Assert.That(Chat.Pipeline.Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Busy));
        utterances.State = ListeningState.Listening;
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        Assert.That(Chat.Pipeline.Status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle));
    }

    // ADR 0014: the agent run follows the agent's run over the gateway's WebSocket, and the icon shows what the agent does.
    [Test]
    public async Task AgentRun_FollowsTheRun_AndShowsWhatTheAgentDoes_WhileTheStatusLineStaysBlank()
    {
        gateway.AutoReply = null;
        CreateChat(sequentialTurns: false);
        await TextMode();
        Input.value = "Weather?";
        await ClickChat("Send");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        var run = gateway.LastRun;

        gateway.Send(TestUtil.RunEvent("start", run));
        await TestUtil.WaitUntil(() => Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Busy);
        await Awaitable.NextFrameAsync();
        Assert.That(AgentRunIcon, Is.EqualTo("ThinkingIcon"));
        gateway.Send(TestUtil.ToolEvent("start", "web_search", runId: run));
        await TestUtil.WaitUntil(() => AgentRunIcon == "LookingUpIcon");
        PointerEnter("Agent");
        Assert.That(Chat.Hint, Does.StartWith("Momo is looking something up."));
        gateway.Send(TestUtil.ToolEvent("end", "web_search", runId: run));
        gateway.Send(TestUtil.ToolEvent("start", "read", runId: run));
        await TestUtil.WaitUntil(() => AgentRunIcon == "RememberingIcon");
        Assert.That(StatusLine, Is.Empty, "one message in work is normal");
        gateway.Send(TestUtil.ToolEvent("end", "read", runId: run));
        gateway.Send(TestUtil.ChatFinal(run, "Sunny."));
        await TestUtil.WaitUntil(() => Replied);

        await TestUtil.WaitUntil(() => Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Idle);
        await Awaitable.NextFrameAsync();
        Assert.That(AgentRunIcon, Is.EqualTo("ThinkingIcon"));
        Assert.That(StatusLine, Is.Empty);
    }

    // Messages that wait for the agent show as a number on the arrow in front of it, and as a backlog in the status line once
    // more than one waits.
    [Test]
    public async Task Queues_TheNumberOnTheArrowCountsTheMessagesThatWait_AndTheLineNamesABacklog()
    {
        gateway.AutoReply = null;
        CreateChat(sequentialTurns: false);
        await TextMode();
        Input.value = "One";
        await ClickChat("Send");
        await TestUtil.WaitUntil(() => gateway.LastRun != null);
        await StatusReady();
        Assert.That(Element("MessageQueueCount").ClassListContains("badge--shown"), Is.False);

        foreach (var text in new[] { "Two", "Three" })
        {
            Input.value = text;
            await ClickChat("Send");
        }
        await TestUtil.WaitUntil(() => StatusLine == string.Format(PipelineStatus.WaitingForMomo, 2));

        Assert.That(Element("MessageQueueCount").ClassListContains("badge--shown"), Is.True);
        Assert.That(((Label)Element("MessageQueueCount")).text, Is.EqualTo("2"));
        Assert.That(StatusColor, Is.Not.EqualTo(UiKit.Colors.Failed));
        runsOpenAtEnd = true;
    }

    [Test]
    public async Task Hints_ShowWhileThePointerIsOverAnIconOrTheMicButton()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();

        PointerEnter("Agent");
        Assert.That(Chat.Hint, Does.StartWith("Agent run"));
        PointerLeave("Agent");
        Assert.That(Chat.Hint, Is.Null);

        await ChatReady();
        TestUtil.PointAt(ChatElement("Mode"));
        Assert.That(Chat.Hint, Is.EqualTo(ChatElement("Mode").tooltip));
        Assert.That(Chat.Hint, Does.StartWith("Voice mode: Momo listens and speaks."));
        TestUtil.Send<PointerLeaveEvent>(ChatElement("Mode"));
        Chat.Mode = InteractionMode.Text;
        TestUtil.PointAt(ChatElement("Mode"));
        Assert.That(Chat.Hint, Is.EqualTo(((Label)ChatElement("Mode.text")).text));
        Assert.That(Chat.Hint, Does.StartWith("Text mode: type your messages"));
        TestUtil.Send<PointerLeaveEvent>(ChatElement("Mode"));
        Chat.Mode = InteractionMode.Voice;

        PointerEnter("Chat");
        Assert.That(Chat.Hint, Is.EqualTo(Variant("Chat.open")), "the chat window is open at start");
        PointerLeave("Chat");

        PointerEnter("Mic");
        Assert.That(Chat.Hint, Is.EqualTo(Tooltip("Mic")));
        Assert.That(Chat.Hint, Does.StartWith("Microphone: Momo hears you."));
        utterances.Muted = true;
        PointerEnter("Mic");
        Assert.That(Chat.Hint, Is.EqualTo(Variant("Mic.muted")));
        Assert.That(Chat.Hint, Does.StartWith("Muted: Momo doesn't hear you."));
        Chat.Mode = InteractionMode.Text;
        PointerEnter("Mic");
        Assert.That(Chat.Hint, Is.EqualTo(Variant("Mic.text")));
    }

    [Test]
    public async Task MicHint_SaysWhyTheButtonIsDisabled_WithoutMicrophone()
    {
        CreateChat(textModeAvailable: false);
        await StatusReady();

        PointerEnter("Mic");
        await Awaitable.NextFrameAsync();

        Assert.That(StatusPanel.Interactable("Mic"), Is.False);
        Assert.That(Chat.Hint, Is.EqualTo(Variant("Mic.none")));
    }

    [Test]
    public async Task MicHint_SaysWhyTheButtonIsDisabled_WhileTheThinkingLevelChanges()
    {
        CreateChat(withSpeechToText: true);
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await StatusReady();
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable && StatusPanel.Interactable("Mic"));
        gateway.HoldPatch = new TaskCompletionSource<bool>();

        var change = settings.SelectThinking(2);
        await TestUtil.WaitUntil(() => !StatusPanel.Interactable("Mic"));
        PointerEnter("Mic");

        Assert.That(Chat.Hint, Is.EqualTo(Variant("Mic.locked")));
        gateway.HoldPatch.SetResult(true);
        await change;
    }

    [Test]
    public async Task Hints_ExplainSendAndClear()
    {
        CreateChat();
        await ChatReady();

        TestUtil.PointAt(ChatElement("Send"));
        Assert.That(Chat.Hint, Is.EqualTo(ChatElement("Send").tooltip));
        Assert.That(Chat.Hint, Does.StartWith("Send your message to Momo."));
        TestUtil.Send<PointerLeaveEvent>(ChatElement("Send"));

        TestUtil.PointAt(ChatElement("Clear"));
        Assert.That(Chat.Hint, Is.EqualTo(ChatElement("Clear").tooltip));
        Assert.That(Chat.Hint, Does.StartWith("Clear the messages shown here."));
        TestUtil.Send<PointerLeaveEvent>(ChatElement("Clear"));
        Assert.That(Chat.Hint, Is.Null);
    }

    [Test]
    public async Task Hints_ShowBelowTheControlPointedAt_InTheChatWindow()
    {
        CreateChat(withSpeechToText: true);
        await ChatReady();
        await TestUtil.WaitUntil(() => ChatPanel.Bounds("Mode").height > 0);
        Chat.Mode = InteractionMode.Text;   // the longest hint of the bottom row

        TestUtil.PointAt(ChatElement("Mode"));
        await Awaitable.NextFrameAsync();   // the box is laid out with its text

        // In panel pixels, y down from the panel's top edge.
        var control = ChatPanel.Bounds("Mode");
        var box = ChatPanel.Bounds(PanelHint.HintName);
        Assert.That(ChatElement(PanelHint.HintName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(box.yMin, Is.GreaterThan(control.yMax));
        Assert.That(box.yMin, Is.LessThan(control.yMax + 10), "just below it");
        Assert.That(box.yMax, Is.LessThanOrEqualTo(ChatWindowView.WindowHeight + ChatWindowView.HintRoom), "within the panel, below the window");
    }

    // The hint of the status window is the panel's own (#276): just below the element pointed at, a component icon or a button.
    [TestCase("Agent")]
    [TestCase("Mic")]
    public async Task Hints_ShowBelowTheElementPointedAt_InTheStatusWindow(string name)
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        await Awaitable.NextFrameAsync();

        PointerEnter(name);
        await Awaitable.NextFrameAsync();

        var box = StatusPanel.Bounds(PanelHint.HintName);
        var element = StatusPanel.Bounds(name);
        Assert.That(Element(PanelHint.HintName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(box.yMin, Is.GreaterThan(element.yMax), "below it");
        Assert.That(box.yMin, Is.LessThan(element.yMax + 10), "just below it");
        var panel = StatusPanel.Bounds("Panel");
        Assert.That(box.xMin, Is.GreaterThanOrEqualTo(panel.xMin), "the box lies inside the panel, which has room for it");
        Assert.That(box.xMax, Is.LessThanOrEqualTo(panel.xMax));
        Assert.That(box.yMax, Is.LessThanOrEqualTo(panel.yMax));
    }

    // An element scrolled partly out of its page has its hint below the visible part, not below the clipped bottom.
    [Test]
    public async Task LevelBar_UsesTheMetersScale_TurnsRedWhileAnUtteranceRuns_AndIsHiddenInTextMode()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();

        // A room at -60 dBFS: the bar is not empty (the meter runs from -80 to 0 dBFS).
        utterances.History.AddFrame(new VadFrame(0.001f, 0.004f, false, false));
        await Awaitable.NextFrameAsync();
        Assert.That(LevelFraction, Is.EqualTo(0.25f).Within(0.001f));
        var quietColor = LevelColor;

        utterances.History.AddFrame(new VadFrame(0.1f, 0.004f, true, true));
        await Awaitable.NextFrameAsync();
        Assert.That(LevelFraction, Is.EqualTo(0.75f).Within(0.001f));
        Assert.That(LevelColor, Is.Not.EqualTo(quietColor));
        var hotColor = LevelColor;

        utterances.History.AddFrame(new VadFrame(0.001f, 0.004f, false, true));   // a pause inside the utterance
        await Awaitable.NextFrameAsync();
        Assert.That(LevelColor, Is.EqualTo(hotColor), "red for as long as the utterance runs");

        utterances.History.AddFrame(new VadFrame(0.001f, 0.004f, false, false));
        await Awaitable.NextFrameAsync();
        Assert.That(LevelColor, Is.EqualTo(quietColor));

        Chat.Mode = InteractionMode.Text;
        await Awaitable.NextFrameAsync();
        Assert.That(LevelShown, Is.False);
    }

    // A look (#296): the JPEG the headset took is a block of its own in the log, between the message and the reply, with its time;
    // Clicking it opens the large preview over the chat window, and the next click closes it.
    static byte[] Jpeg()
    {
        var texture = new Texture2D(4, 4, TextureFormat.RGB24, false);
        texture.SetPixels(Enumerable.Repeat(Color.red, 16).ToArray());
        texture.Apply();
        var jpeg = texture.EncodeToJPG();
        UnityEngine.Object.Destroy(texture);
        return jpeg;
    }

    [Test]
    public async Task Look_AppearsInTheChatWindow_AsAThumbnailBlockWithItsTime()
    {
        CreateChat();
        await ChatReady();
        var at = new DateTime(2026, 12, 3, 14, 2, 0, DateTimeKind.Local);
        Chat.Pipeline.Log.Add("guest", "What kind of plant is this on my desk?");
        Chat.Pipeline.Log.AddLook(Jpeg(), at);
        Chat.Pipeline.Log.Add("Momo", "That is a golden pothos.");

        await TestUtil.WaitUntil(() => ChatPanel.Find(ChatWindowView.LookName) != null);
        await Awaitable.NextFrameAsync();

        var block = ChatPanel.Find(ChatWindowView.LookName);
        Assert.That(block.tooltip, Is.EqualTo("The look Momo took for this reply. Click to enlarge."));
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<Label>(block, ChatWindowView.LookCaptionName).text, Is.EqualTo(ChatWindow.LookCaption(at)));
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Image>(block, ChatWindowView.LookImageName).image, Is.Not.Null, "the thumbnail is made from the JPEG");
        var rows = ((ScrollView)ChatElement("Log")).contentContainer;
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<Label>(rows[0], ChatWindowView.MessageName).text, Does.Contain("What kind of plant"));
        Assert.That(rows[1], Is.EqualTo(block), "between the message and the reply");
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<Label>(rows[2], ChatWindowView.MessageName).text, Does.Contain("golden pothos"));
    }

    [Test]
    public async Task Look_ClickingTheThumbnail_OpensTheLargePreview_AndTheNextClickClosesIt()
    {
        CreateChat();
        await ChatReady();
        var at = new DateTime(2026, 12, 3, 14, 2, 0, DateTimeKind.Local);
        Chat.Pipeline.Log.AddLook(Jpeg(), at);
        await TestUtil.WaitUntil(() => ChatPanel.Find(ChatWindowView.LookName) != null);
        await Awaitable.NextFrameAsync();
        var block = ChatPanel.Find(ChatWindowView.LookName);
        var preview = ChatPanel.Find(ChatWindowView.PreviewName);
        Assert.That(preview.ClassListContains("preview--shown"), Is.False, "closed until the thumbnail is clicked");

        TestUtil.Send<ClickEvent>(block);
        await Awaitable.NextFrameAsync();

        Assert.That(preview.ClassListContains("preview--shown"), Is.True);
        var image = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Image>(preview, ChatWindowView.PreviewImageName);
        Assert.That(image.image, Is.Not.Null, "the large preview is made from the same JPEG");
        Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<Label>(preview, ChatWindowView.PreviewCaptionName).text,
            Is.EqualTo(ChatWindow.LookCaption(at)));
        var opened = ChatPanel.Bounds(ChatWindowView.PreviewName);
        var log = ChatPanel.Bounds(ChatWindowView.LogName);
        Assert.That(opened.xMin, Is.EqualTo(log.xMin).Within(0.01f), "over the log");
        Assert.That(opened.yMin, Is.EqualTo(log.yMin).Within(0.01f));
        Assert.That(opened.width, Is.EqualTo(log.width).Within(0.01f));
        Assert.That(opened.height, Is.EqualTo(log.height).Within(0.01f));
        Assert.That(ChatPanel.Bounds(ChatWindowView.PreviewImageName).width, Is.GreaterThan(ChatPanel.Bounds(ChatWindowView.LookImageName).width), "larger than the thumbnail");

        TestUtil.Send<ClickEvent>(preview);
        Assert.That(preview.ClassListContains("preview--shown"), Is.False);
    }

    [Test]
    public async Task Clear_EmptiesTheLog()
    {
        CreateChat();
        await TextMode();
        Input.value = "First";
        await ClickChat("Send");
        await TestUtil.WaitUntil(() => Replied);

        await ClickChat("Clear");

        Assert.That(Log, Is.Empty);
    }

    // The status window (#104)

    [Test]
    public async Task ChatWindowButton_HidesAndShowsTheChatWindow_AndRepliesStillArriveWhileItIsHidden()
    {
        CreateChat(withSpeechToText: true);
        speechToText.Transcript = "Hello Momo";
        Assert.That(ChatWindowOpen, Is.True, "open at start");

        await Click("Chat");
        Assert.That(ChatWindowOpen, Is.False);
        Assert.That(Find("StatusWindow").gameObject.activeSelf, Is.True, "the status window stays");
        utterances.Detect(new float[16000], 16000);
        await TestUtil.WaitUntil(() => RepliedWhileHidden);
        await Awaitable.NextFrameAsync();
        Assert.That(ChatWindowOpen, Is.False, "a reply does not reopen it");

        await Click("Chat");
        Assert.That(ChatWindowOpen, Is.True);
        StringAssert.Contains("<b>Momo:</b> Hi!", Log);
    }

    // The reply has come, though a hidden chat window shows nothing (its panel has no tree).
    bool RepliedWhileHidden => Chat.Pipeline.Log.Entries.Any(e => e.Who == "Momo") && Chat.Pipeline.Status.StateOf(PipelineComponent.Agent) != ComponentState.Busy;

    // A panel that is hidden has no tree: a reply that arrives meanwhile must be at the end of the log on reopening.
    [Test]
    public async Task ChatWindow_ShowsTheNewestLines_WhenReopenedAfterAReplyArrivedWhileHidden()
    {
        gateway.AutoReply = string.Concat(System.Linq.Enumerable.Repeat("a line of the reply\n", 60));
        CreateChat();
        await TextMode();
        Input.value = "Hello";
        await ClickChat("Send");
        await Click("Chat");
        await TestUtil.WaitUntil(() => RepliedWhileHidden);
        await Awaitable.NextFrameAsync();

        await Click("Chat");
        await Awaitable.NextFrameAsync();   // laid out
        await Awaitable.NextFrameAsync();

        var log = (ScrollView)ChatElement("Log");
        Assert.That(log.contentContainer.layout.height, Is.GreaterThan(log.contentViewport.layout.height), "the log is longer than the window");
        Assert.That(log.verticalScroller.value, Is.EqualTo(log.verticalScroller.highValue).Within(0.5f), "at the end");
    }

    [Test]
    public async Task ChatWindow_FocusesTheInput_WhenReopenedWhileTheInputWorks()
    {
        CreateChat();
        await TextMode();
        Input.value = "Hello";
        await ClickChat("Send");
        await Click("Chat");
        await TestUtil.WaitUntil(() => RepliedWhileHidden);
        await Awaitable.NextFrameAsync();
        Assert.That(ChatPanel.InputFocused, Is.False, "the reply came while the window was hidden");

        await Click("Chat");
        await Awaitable.NextFrameAsync();

        Assert.That(ChatPanel.InputFocused, Is.True);
    }

    [Test]
    public async Task StatusWindow_KeepsTheSizeOfTwoLines_WhateverTheStatusLineSays()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        var show = typeof(StatusWindow).GetMethod("ShowStatus", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        void Show(string status) => show.Invoke(Chat.StatusWindow, new object[] { status });

        Show("");
        var size = Chat.StatusWindow.Height;
        Assert.That(size, Is.GreaterThan(0));

        foreach (var status in new[] { "Muted", "Transcription failed (STT error)", string.Concat(System.Linq.Enumerable.Repeat("a long message ", 30)) })
        {
            Show(status);
            Assert.That(Chat.StatusWindow.Height, Is.EqualTo(size), status);
        }
        Show("Transcription failed (STT error)");
        Assert.That(StatusLine, Does.Not.Contain("…"), "two lines fit");
        Show(string.Concat(System.Linq.Enumerable.Repeat("a long message ", 30)));
        Assert.That(StatusLine, Does.EndWith("…"));
    }

    // A long error must not cost a layout per character: the longest text that fits two lines is found in a few steps.
    [Test]
    public async Task StatusLine_OfAVeryLongError_IsShortenedToTheLongestTextThatFitsTwoLines_Quickly()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        var show = typeof(StatusWindow).GetMethod("ShowStatus", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var status = string.Concat(System.Linq.Enumerable.Repeat("a long error message ", 500));
        float Height(string value) => StatusPanel.TextHeight(value, 218);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        show.Invoke(Chat.StatusWindow, new object[] { status });
        watch.Stop();

        var twoLines = Height("A\nA");
        var shown = StatusLine;
        Assert.That(shown, Does.EndWith("…"));
        Assert.That(Height(shown), Is.LessThanOrEqualTo(twoLines), "fits");
        var longer = status.Substring(0, shown.Length).TrimEnd() + "…";
        Assert.That(Height(longer), Is.GreaterThan(twoLines), "one more character would not");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(100));
    }

    // The settings window (#89): a UI Toolkit panel with all its tabs (#278, #279, #280, #281).
    SettingsWindow SettingsWindow => Chat.SettingsWindow;
    SettingsWindowView SettingsPanel => SettingsWindow.View;
    VisualElement Page(string path) => SettingsWindowView.FindIn(SettingsPanel.GeneralPage, path);
    bool PageShown(SettingsWindowTab tab) => SettingsPanel.Find(tab.ToString()).style.display != DisplayStyle.None;
    void ClickTab(SettingsWindowTab tab) => TestUtil.Send<ClickEvent>(SettingsPanel.Find(SettingsWindowView.TabName(tab)));

    string[] Chips(string section) => SettingsPanel.Find(section + "Options/Card").Children().Select(o => UnityEngine.UIElements.UQueryExtensions.Q<Label>(o, PanelDropdown.LabelName).text).ToArray();

    // The value a dropdown of the General tab shows.
    string Text(string section) => ((Label)Page(section + "/Dropdown/Value")).text;

    // The option of a dropdown in a section of the General tab, by its label: an option such as a model may contain "/".
    VisualElement Chip(string section, string option) =>
        SettingsPanel.Find(section + "Options/Card").Children().FirstOrDefault(o => UnityEngine.UIElements.UQueryExtensions.Q<Label>(o, PanelDropdown.LabelName).text == option);
    void ClickChip(string section, string option) => TestUtil.Send<ClickEvent>(Chip(section, option));

    [Test]
    public void SequentialWorkflow_IsOnAtStart_AndTheSettingsDropdownSwitchesItOff()
    {
        CreateChat();
        SettingsWindow.Open = true;
        Assert.That(Chat.Pipeline.SequentialTurns, Is.True);
        Assert.That(Text("Sequential"), Is.EqualTo("On"));

        ClickChip("Sequential", "Off");
        SettingsWindow.Refresh();

        Assert.That(Chat.Pipeline.SequentialTurns, Is.False);
        Assert.That(Text("Sequential"), Is.EqualTo("Off"));
    }

    [Test]
    public void WaitingSnippets_AreOnAtStart_AndTheSettingsDropdownSwitchesThemOff()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out _, out _, out var voice);
        try
        {
            CreateChat(agentVoice: voice);
            SettingsWindow.Open = true;
            Assert.That(voice.PlayWaitingSnippets, Is.True);
            Assert.That(Text("Snippets"), Is.EqualTo("On"));

            ClickChip("Snippets", "Off");
            SettingsWindow.Refresh();

            Assert.That(voice.PlayWaitingSnippets, Is.False);
            Assert.That(Text("Snippets"), Is.EqualTo("Off"));
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public void WithoutAnAgentVoice_ThereIsNoWaitingSnippetsSetting()
    {
        CreateChat();
        SettingsWindow.Open = true;   // a closed panel has no tree (#278)

        Assert.That(Page("Snippets"), Is.Null);
        Assert.That(Page("Sequential"), Is.Not.Null);
    }

    [Test]
    public void TheSettingsWindowIsClosedAtStart_AndOpensOnSettings()
    {
        CreateChat();

        Assert.That(SettingsWindow.Open, Is.False);
        Assert.That(Find("SettingsWindow").gameObject.activeSelf, Is.False);
        Assert.That(Find("SettingsWindow").GetComponentInChildren<UIDocument>(true).panelSettings.renderMode, Is.EqualTo(PanelRenderMode.WorldSpace), "a window of its own");
        SettingsWindow.Open = true;
        Assert.That(SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.General));
        Assert.That(SettingsPanel.GeneralPageShown, Is.True);
        Assert.That(PageShown(SettingsWindowTab.Affect), Is.False);
    }

    // The gear's click opens the window, so every tab binds its new tree while an event is dispatched: a control that sent a
    // change event then would write its own value into the setting (#420).
    [Test]
    public async Task OpeningTheSettingsWindowByTheGear_AndShowingEveryTab_ChangesNoSetting()
    {
        var sphere = AgentVoiceTests.CreateVoice<FakeTextToSpeech>(out _, out _, out var voice);
        sphere.AddComponent<EmotionInput>();
        // The voice analysis server lists no stored users; nothing else is asked of it here.
        using var server = new FakeHttpServer { ResponseBody = "{\"users\":[]}" };
        var voiceAnalysisServer = CreateVoiceAnalysisServer(server);
        try
        {
            CreateChat(withSpeechToText: true, agentVoice: voice, voiceAnalysisServer: voiceAnalysisServer,
                emotionInput: sphere.GetComponent<EmotionInput>());
            // Away from the defaults and from the ends of the sliders, so that a control's own value shows.
            var config = XrClawConfig.Current;
            config.Tts.SelectModel(TtsSettings.Models[1]);
            config.Tts.SelectSpeaker("ryan");
            config.Tts.SelectLanguage("German");
            config.Tts.SetSpeakingStyleModifier("Warm.");
            config.Stt.SelectLanguage("French");
            config.Tts.SetSpeed(1.3f);
            config.Tts.SetTemperature(0.6f);
            config.Speaker.Set(0.7f, 0.4f);
            config.Pause.Set(1.5f);
            var affect = Chat.Pipeline.Affect;
            affect.Temperament = new Vector3(0.2f, -0.3f, 0.4f);
            affect.CurrentHalfLife = 30;
            affect.MoodHalfLife = 900;
            affect.Speed = 10;
            affect.Paused = true;
            Chat.Pipeline.EmotionalReaction = false;
            Chat.Pipeline.SequentialTurns = false;
            Chat.Pipeline.Camera = !Chat.Pipeline.Camera;
            voice.PlayWaitingSnippets = false;
            utterances.AutoReopen = false;
            string Settings() => string.Join("\n", config.Tts.ToJObject(), config.Stt.ToJObject(), config.Speaker.ToJObject(),
                config.Pause.ToJObject(), affect.Temperament, affect.CurrentHalfLife, affect.MoodHalfLife, affect.Speed, affect.Paused,
                utterances.AutoReopen, Models.Length, Chat.Pipeline.EmotionalReaction, Chat.Pipeline.SequentialTurns, Chat.Pipeline.Camera, voice.PlayWaitingSnippets);
            var before = Settings();

            await Click("Gear");
            foreach (SettingsWindowTab tab in Enum.GetValues(typeof(SettingsWindowTab)))
            {
                ClickTab(tab);
                SettingsWindow.Refresh();
                await Task.Yield();
                await Task.Yield();
            }

            Assert.That(PageShown(SettingsWindowTab.Affect), Is.True, "the tabs were gone through");
            Assert.That(Settings(), Is.EqualTo(before));
        }
        finally
        {
            UnityEngine.Object.Destroy(voiceAnalysisServer.gameObject);
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task Gear_OpensTheSettingsWindowOnSettings_AndClosesIt()
    {
        CreateChat();

        await Click("Gear");

        Assert.That(SettingsWindow.Open, Is.True);
        Assert.That(Find("SettingsWindow").gameObject.activeSelf, Is.True);
        Assert.That(SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.General));
        Assert.That(SettingsPanel.GeneralPageShown, Is.True);
        Assert.That(PageShown(SettingsWindowTab.Affect), Is.False);
        Assert.That(ChatWindowOpen, Is.True, "the chat window is not affected");
        await Click("Gear");
        Assert.That(SettingsWindow.Open, Is.False);
        Assert.That(Find("SettingsWindow").gameObject.activeSelf, Is.False);
    }

    [Test]
    public async Task CloseButton_ClosesTheApp_WhenClicked()
    {
        CreateChat();
        var closed = 0;
        Chat.CloseApp = () => closed++;

        await ShowTitleBar();
        await ClickClose();

        Assert.That(closed, Is.EqualTo(1));
    }

    [Test]
    public async Task TitleBar_AtRest_IsOnlyALine_AndTheCloseButtonIsInert()
    {
        CreateChat();
        var closed = 0;
        Chat.CloseApp = () => closed++;
        await TitleBarReady();
        await Awaitable.NextFrameAsync();

        Assert.That(TitleBarPanel.Expanded, Is.False);
        Assert.That(TitleBarPanel.Find(TitleBarView.LineName).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(TitleBarPanel.Find(TitleBarView.LineName).resolvedStyle.backgroundColor.a, Is.InRange(0.3f, 0.8f), "dimmed while not pointed at");
        Assert.That(TitleBarPanel.Find(TitleBarView.PillName).resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        await ClickClose();

        Assert.That(closed, Is.EqualTo(0));
    }

    [Test]
    public async Task TitleBar_WhilePointedAt_WidensToThePill_InAFewFramesAtMost()
    {
        CreateChat();
        await TitleBarReady();
        var hover = TitleBarPanel.Hover;
        float PillWidth() => TitleBarPanel.Find(TitleBarView.PillName).style.width.value.value;

        hover.Enter();
        hover.Advance(HoverProgress.Widen / 2);
        var half = PillWidth();
        Assert.That(TitleBarPanel.Expanded, Is.True);
        Assert.That(hover.Progress, Is.EqualTo(0.5f).Within(1e-4f));
        hover.Advance(HoverProgress.Widen);

        Assert.That(hover.Progress, Is.EqualTo(1));
        Assert.That(PillWidth(), Is.GreaterThan(half));
        Assert.That(PillWidth(), Is.EqualTo(TitleBarView.PillWidth));
    }

    [Test]
    public async Task TitleBar_CloseButtonIsInert_WhileThePillIsStillWidening()
    {
        CreateChat();
        var closed = 0;
        Chat.CloseApp = () => closed++;
        await TitleBarReady();
        TitleBarPanel.Hover.Enter();
        TitleBarPanel.Hover.Advance(HoverProgress.Widen / 2);

        await ClickClose();

        Assert.That(closed, Is.EqualTo(0));
    }

    [Test]
    public async Task TitleBar_CollapsesAboutAThirdOfASecond_AfterThePointerLeft()
    {
        CreateChat();
        await ShowTitleBar();
        var hover = TitleBarPanel.Hover;

        hover.Exit();
        hover.Advance(0.2f);
        Assert.That(TitleBarPanel.Expanded, Is.True, "still shown shortly after the pointer left");
        hover.Enter();
        hover.Advance(0.2f);
        Assert.That(hover.Hovered, Is.True, "back before it collapsed");

        hover.Exit();
        hover.Advance(0.2f);
        hover.Advance(0.2f);
        Assert.That(TitleBarPanel.Expanded, Is.False);
    }

    [Test]
    public async Task TitleBar_HangsBelowTheStatusWindow_InASlotThatDoesNotChange()
    {
        CreateChat();
        await TitleBarReady();
        await Awaitable.NextFrameAsync();
        var root = Chat.StatusWindow.Root;
        var slot = TitleBarView.Slot * UiKit.MetersPerPixel;
        var zone = TitleBarPanel.Zone;
        // The panel hangs from its top; its zone starts Above pixels below it, then is 26 pixels high.
        var top = TitleBarPanel.transform.position.y - TitleBarView.Above * UiKit.MetersPerPixel;
        var bottom = top - TitleBarView.PillHeight * UiKit.MetersPerPixel;

        Assert.That(top, Is.LessThan(root.position.y - 8 * UiKit.MetersPerPixel), "a gap below the window");
        Assert.That(bottom, Is.GreaterThanOrEqualTo(root.position.y - slot), "inside the slot");
        Assert.That(TitleBarPanel.transform.localPosition.y, Is.EqualTo(-0.006f).Within(1e-5f), "6 mm below lower edge");
        Assert.That(TitleBarPanel.transform.localPosition.z, Is.EqualTo(-0.003f).Within(1e-5f), "in front of the status window hint room");
        Assert.That(TitleBarPanel.transform.position.x, Is.EqualTo(root.position.x).Within(1e-4f), "centered below the window");
        Assert.That(zone.layout.width, Is.EqualTo(TitleBarView.PillWidth));
        Assert.That(zone.layout.height, Is.EqualTo(TitleBarView.PillHeight));
        var before = TitleBarPanel.Bounds(TitleBarView.CloseName);
        await ShowTitleBar();
        Assert.That(TitleBarPanel.Bounds(TitleBarView.CloseName), Is.EqualTo(before), "the zone and what is in it stay where they are");
        Assert.That(TitleBarPanel.Height, Is.EqualTo(slot));
    }

    [Test]
    public async Task TitleBar_HidesTheHintOfTheCloseButton_WhenThePillCollapsesUnderIt()
    {
        CreateChat();
        await ShowTitleBar();
        var document = TitleBarPanel.GetComponent<UnityEngine.UIElements.UIDocument>();
        Assert.That(document.worldSpaceSize.y / 2, Is.EqualTo(TitleBarPanel.ZoneBounds.center.y).Within(0.01f), "at rest the panel is centered on the line");
        TestUtil.PointAt(TitleBarPanel.Find(TitleBarView.CloseName));
        Assert.That(Chat.Hint, Is.EqualTo("Close XR Claw"));
        await Awaitable.NextFrameAsync();
        Assert.That(document.worldSpaceSize.y, Is.EqualTo(TitleBarView.Above + TitleBarView.PillHeight + TitleBarView.HintRoom), "room for the hint");

        var hover = TitleBarPanel.Hover;
        hover.Exit();
        hover.Advance(HoverProgress.Linger);
        hover.Advance(HoverProgress.Widen);

        Assert.That(TitleBarPanel.Expanded, Is.False);
        Assert.That(Chat.Hint, Is.Null, "the pill is gone, and so is its hint");
        await Awaitable.NextFrameAsync();
        Assert.That(document.worldSpaceSize.y / 2, Is.EqualTo(TitleBarPanel.ZoneBounds.center.y).Within(0.01f), "and the room for it");
    }

    [Test]
    public async Task CloseButton_WithoutACloseAction_DoesNotThrow()
    {
        CreateChat();
        Chat.CloseApp = null;
        await ShowTitleBar();

        Assert.DoesNotThrow(() => TestUtil.Send<ClickEvent>(TitleBarPanel.Find(TitleBarView.CloseName)));
    }

    [Test]
    public async Task StatusWindow_PutsTheButtonRow_ThenTheStatusLine_ThenTheStageIcons()
    {
        CreateChat();
        await StatusReady();
        await TitleBarReady();
        await Awaitable.NextFrameAsync();
        await ShowTitleBar();
        TestUtil.PointAt(TitleBarPanel.Find(TitleBarView.CloseName));
        Assert.That(Chat.Hint, Is.EqualTo(TitleBarPanel.Find(TitleBarView.CloseName).tooltip));
        Assert.That(Chat.Hint, Is.EqualTo("Close XR Claw"));

        var display = WindowRect;
        Rect Bounds(string child)
        {
            var bounds = WindowBounds(child);
            Assert.That(display.Contains(bounds.min) && display.Contains(bounds.max), Is.True, child + " lies inside the status window");
            return bounds;
        }
        var gear = Bounds("Gear");
        var mic = Bounds("Mic");
        var chat = Bounds("Chat");
        var status = Bounds("Status");
        var heard = Bounds("Vad");
        var spoken = Bounds("Tts");

        Assert.That(gear.yMax, Is.GreaterThan(display.yMax - 10), "the button row at the top edge");
        Assert.That(gear.xMax, Is.LessThanOrEqualTo(mic.xMin), "gear, then mic");
        Assert.That(mic.xMax, Is.LessThanOrEqualTo(chat.xMin), "mic, then chat");
        Assert.That(new[] { gear, mic, chat }.Select(b => b.y).Max() - new[] { gear, mic, chat }.Select(b => b.y).Min(), Is.LessThan(0.01f), "one row");
        Assert.That(status.yMax, Is.LessThanOrEqualTo(gear.yMin), "the status line is below the button row");
        Assert.That(heard.yMax, Is.LessThanOrEqualTo(status.yMin), "the component icons are below the status line");
        Assert.That(heard.y, Is.EqualTo(spoken.y).Within(0.01f), "one row");
        Assert.That(heard.xMin, Is.EqualTo(status.xMin).Within(0.5f), "the icon row and the status line are left-aligned");
        Assert.That((gear.xMin + chat.xMax) / 2, Is.EqualTo(display.center.x).Within(0.5f), "the button row is centred");
    }

    [Test]
    public void AffectTabAtStart_OpensTheSettingsWindowOnTheAffectTab()
    {
        CreateChat(affectTabAtStart: true);

        Assert.That(SettingsWindow.Open, Is.True);
        Assert.That(SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Affect));
    }

    [Test]
    public async Task Tabs_SwitchThePage_AndTheSettingsWindowReopensOnSettings()
    {
        CreateChat();
        await Click("Gear");

        ClickTab(SettingsWindowTab.Affect);

        Assert.That(SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Affect));
        Assert.That(PageShown(SettingsWindowTab.Affect), Is.True);
        Assert.That(SettingsPanel.GeneralPageShown, Is.False);
        await Click("Gear");
        await Click("Gear");
        Assert.That(SettingsWindow.Tab, Is.EqualTo(SettingsWindowTab.General));
    }

    [Test]
    public async Task ModelChip_SetsTheLlmOfTheAgentSession()
    {
        CreateChat();
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await Click("Gear");
        await TestUtil.WaitUntil(() => settings.ModelAvailable);
        await Awaitable.NextFrameAsync();
        Assert.That(Models, Is.Empty, "the session keeps the model it has until one is selected");
        Assert.That(settings.Models, Is.EqualTo(gateway.ModelList), "the gateway's models, in its order");

        ClickChip("Model", "litellm/gwdg-qwen3.8-27b");

        await TestUtil.WaitUntil(() => Models.Length == 1);
        Assert.That(Models[0], Is.EqualTo("litellm/gwdg-qwen3.8-27b"));
    }

    [Test]
    public async Task ThinkingChips_OfferTheGatewaysLevels_AndTheOnePickedIsWrittenIntoTheConfig()
    {
        CreateChat();
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await Click("Gear");
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        await Awaitable.NextFrameAsync();
        Assert.That(Chips("Thinking"), Is.EqualTo(new[] { "off", "low", "high" }), "no default chip");
        Assert.That(settings.ThinkingIndex, Is.EqualTo(-1), "none selected while nothing is configured");

        ClickChip("Thinking", "high");

        await TestUtil.WaitUntil(() => gateway.Received.Exists(f => (string)f["method"] == "config.patch") && !settings.Changing);
        Assert.That(ThinkingConfig.Resolve(gateway.Config, "xrclaw", "litellm/gwdg-deepseek-v4-flash"), Is.EqualTo("high"));
        Assert.That(settings.ThinkingText, Is.EqualTo("high"));
    }

    [Test]
    public async Task ThinkingChips_SelectTheLevelStoredOnTheSessionFirst_AndAPickClearsIt()
    {
        gateway.Session["thinkingLevel"] = "low";
        gateway.Config = Newtonsoft.Json.Linq.JObject.Parse("{agents: {defaults: {thinkingDefault: 'off'}}}");
        CreateChat();
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await Click("Gear");
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        Assert.That(settings.ThinkingText, Is.EqualTo("low"), "the session's own level, not the config's");

        ClickChip("Thinking", "high");

        await TestUtil.WaitUntil(() => gateway.Received.Exists(f => (string)f["method"] == "config.patch") && !settings.Changing);
        Assert.That(gateway.Session["thinkingLevel"].Type, Is.EqualTo(Newtonsoft.Json.Linq.JTokenType.Null), "so the configured level applies");
        Assert.That(settings.ThinkingText, Is.EqualTo("high"));
    }

    [Test]
    public void WithAVoiceAnalysisServer_TheSpeakerTabIsThere_AndWithoutOneItsHeaderIsHidden()
    {
        VisualElement SpeakerHeader() => SettingsPanel.Find(SettingsWindowView.TabName(SettingsWindowTab.Speaker));
        CreateChat();
        SettingsWindow.Open = true;   // a closed panel has no tree (#278)
        Assert.That(Page("Model"), Is.Not.Null);
        Assert.That(SpeakerHeader().style.display.value, Is.EqualTo(DisplayStyle.None));
        UnityEngine.Object.Destroy(go);
        UnityEngine.Object.Destroy(hub);

        // The voice analysis server lists no stored users; nothing else is asked of it here.
        using var server = new FakeHttpServer { ResponseBody = "{\"users\":[]}" };
        var voiceAnalysisServer = CreateVoiceAnalysisServer(server);
        try
        {
            CreateChat(voiceAnalysisServer: voiceAnalysisServer);
            SettingsWindow.Open = true;
            Assert.That(SpeakerHeader().style.display.value, Is.Not.EqualTo(DisplayStyle.None));
            SettingsWindow.Tab = SettingsWindowTab.Speaker;
            Assert.That(SettingsPanel.Find(SpeakerTab.PageName + "/Stored"), Is.Not.Null);
            Assert.That(new[] { Page("User"), Page("Stored") }, Is.All.Null, "moved to the Speaker tab (#206)");
        }
        finally
        {
            UnityEngine.Object.Destroy(voiceAnalysisServer.gameObject);
        }
    }

    EmotionSmiley CreateSmiley(out GameObject sphere, EmotionModel model = EmotionModel.Plutchik)
    {
        sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.SetActive(false);
        var smiley = sphere.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson", new TextAsset(System.IO.File.ReadAllText(
            System.IO.Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 256);
        TestUtil.SetField(smiley, "transitionTime", 0.05f);
        TestUtil.SetField(smiley, "emotionModel", model);
        sphere.AddComponent<EmotionInput>();
        sphere.SetActive(true);
        return smiley;
    }

    [Test]
    public async Task AffectEngine_AtStartTheSmileyHeadsForTrust()
    {
        var smiley = CreateSmiley(out var sphere);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("trust", out var trust));
            smiley.SetEmotion(-0.5f, 0.5f, -0.5f);

            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, trust) < 1e-3f);
            await TestUtil.WaitUntil(() => Vector3.Distance(new Vector3(smiley.Pleasure, smiley.Arousal, smiley.Dominance), trust) < 1e-2f);
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task AffectEngine_ADiagnosticsImpulseMovesTheDestination_AndItDecaysTowardsTheMood()
    {
        var smiley = CreateSmiley(out var sphere);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("anger", out var anger));
            await Awaitable.NextFrameAsync();

            Chat.Pipeline.Impulse(anger, 1, "test");
            await Awaitable.NextFrameAsync();

            Assert.That(Vector3.Distance(smiley.Destination, anger), Is.LessThan(0.05f), "heads for the impulse");
            var moodPull = Chat.Pipeline.Affect.Mood;
            Assert.That(moodPull, Is.Not.EqualTo(Chat.Pipeline.Affect.Temperament), "the mood is pulled");
            var first = Vector3.Distance(smiley.Destination, Chat.Pipeline.Affect.Mood);
            await Awaitable.WaitForSecondsAsync(0.5f);
            Assert.That(Vector3.Distance(smiley.Destination, Chat.Pipeline.Affect.Mood), Is.LessThan(first), "decays towards the mood");
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task AffectEngine_TheFaceFollowsTheSpedUpCurrentEmotion()
    {
        var smiley = CreateSmiley(out var sphere);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("anger", out var anger));
            await Awaitable.NextFrameAsync();
            Chat.Pipeline.Affect.Speed = 60;

            Chat.Pipeline.Impulse(anger, 1, "test");
            var start = Time.time;
            await Awaitable.WaitForSecondsAsync(0.5f);
            await Awaitable.NextFrameAsync();

            var affect = Chat.Pipeline.Affect;
            Assert.That(affect.Clock, Is.GreaterThan(60 * (Time.time - start) * 0.8f), "the engine's time runs 60× faster");
            Assert.That(Vector3.Distance(affect.Current, anger), Is.GreaterThan(Vector3.Distance(anger, affect.Mood) * 0.5f),
                "after 30 engine seconds and more, C has come more than half way back to the mood");
            Assert.That(Vector3.Distance(smiley.Destination, affect.Current), Is.LessThan(1e-3f), "the face heads for it");
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task EmotionalReaction_IsOnAtStart()
    {
        CreateChat();

        Assert.That(Chat.Pipeline.EmotionalReaction, Is.True);
    }

    [Test]
    public async Task AtStart_TheSavedEmotionalReactionTemperamentAndHalfLivesApply()
    {
        XrClawConfig.Current = XrClawConfig.Parse(
            "{ \"affect\": { \"temperament\": [0.5, -0.25, 0.1], \"moodHalfLife\": 120, \"emotionalReaction\": false } }", out _);

        CreateChat();

        Assert.That(Chat.Pipeline.EmotionalReaction, Is.False);
        Assert.That(Chat.Pipeline.Affect.Temperament, Is.EqualTo(new Vector3(0.5f, -0.25f, 0.1f)));
        Assert.That(Chat.Pipeline.Affect.Current, Is.EqualTo(Chat.Pipeline.Affect.Temperament));
        Assert.That(Chat.Pipeline.Affect.MoodHalfLife, Is.EqualTo(120));
    }

    [Test]
    public async Task EmotionalReactionOff_TheSmileyFollowsTheCurrentEmotionSetOnTheAffectTab_AndItDoesNotDecay()
    {
        var smiley = CreateSmiley(out var sphere);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());
            await Awaitable.NextFrameAsync();
            Chat.Pipeline.EmotionalReaction = false;
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("trust", out var trust));
            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, trust) < 1e-3f);
            await Awaitable.NextFrameAsync();   // the coordinator has seen the switch

            // The Current emotion sliders of the Affect tab set C (#264, #266); an impulse is ignored.
            SettingsWindow.Open = true;
            SettingsWindow.Tab = SettingsWindowTab.Affect;
            SettingsWindow.Refresh();
            UnityEngine.UIElements.Slider SliderOf(string axis) => (UnityEngine.UIElements.Slider)SettingsPanel.Find("Affect/Scroll/Temperament/" + axis + "/Slider");
            Assert.That(((Label)SettingsPanel.Find("Affect/Scroll/Temperament/Title")).text, Is.EqualTo("Current emotion"));
            var posed = new Vector3(-0.5f, 0.5f, -0.5f);
            SliderOf("Pleasure").value = posed.x;
            SliderOf("Arousal").value = posed.y;
            SliderOf("Dominance").value = posed.z;
            Assert.That(Chat.Pipeline.Affect.Current, Is.EqualTo(posed));
            Chat.Pipeline.Impulse(Vector3.one, 1, "test");
            await Awaitable.WaitForSecondsAsync(0.5f);

            Assert.That(Vector3.Distance(smiley.Destination, posed), Is.LessThan(1e-3f), "stays where the slider put it");
            Assert.That(Chat.Pipeline.Affect.Mood, Is.EqualTo(Chat.Pipeline.Affect.Temperament), "the engine is not pulled");
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task EmotionalReaction_SwitchingInEitherDirectionResetsMomoToTrust()
    {
        var smiley = CreateSmiley(out var sphere);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("trust", out var trust));
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("anger", out var anger));
            await Awaitable.NextFrameAsync();

            Chat.Pipeline.Impulse(anger, 1, "test");
            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, anger) < 0.05f);
            Chat.Pipeline.EmotionalReaction = false;
            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, trust) < 1e-3f);
            Assert.That(Chat.Pipeline.Affect.Mood, Is.EqualTo(trust), "the engine is reset too");

            smiley.SetEmotion(anger.x, anger.y, anger.z);
            Chat.Pipeline.EmotionalReaction = true;
            await TestUtil.WaitUntil(() => Vector3.Distance(smiley.Destination, trust) < 1e-3f);
            Assert.That(Chat.Pipeline.Affect.Current, Is.EqualTo(trust));
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task AffectEngine_WithRussellsModelTheSmileyShowsDominanceZero()
    {
        var smiley = CreateSmiley(out var sphere, EmotionModel.Russell);
        try
        {
            CreateChat(emotionInput: sphere.GetComponent<EmotionInput>());

            await TestUtil.WaitUntil(() => smiley.Pleasure > 0.5f);

            Assert.That(smiley.Dominance, Is.EqualTo(0));
            Assert.That(smiley.Destination.z, Is.EqualTo(0));
        }
        finally
        {
            UnityEngine.Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task AffectTab_TheSwitchsHintAppearsInTheSettingsWindow_AndTheSwitchSetsEmotionalReaction()
    {
        CreateChat(withSpeechToText: true);
        await StatusReady();
        await Click("Gear");
        ClickTab(SettingsWindowTab.Affect);
        var reaction = SettingsPanel.Find("Affect/" + AffectTab.ReactionPath);

        TestUtil.PointAt(reaction);

        Assert.That(Chat.Hint, Is.EqualTo(reaction.tooltip).And.StartWith("On:"));
        Assert.That(Chat.SettingsWindow.Hint, Is.EqualTo(Chat.Hint), "shown in the settings window");
        TestUtil.Send<PointerLeaveEvent>(reaction);
        TestUtil.Send<ClickEvent>(reaction);
        Assert.That(Chat.Pipeline.EmotionalReaction, Is.False);
        PointerEnter("Agent");
        Assert.That(StatusPanel.Hint, Is.Not.Null, "a hint of the status window is shown on it");
    }

    [Test]
    public async Task WhileTheThinkingLevelChanges_TheSettingsWindowAndTheGearAreDisabled()
    {
        CreateChat();
        var settings = hub.GetComponent<OpenClawClient>().Settings;
        await Click("Gear");
        await TestUtil.WaitUntil(() => settings.ThinkingAvailable);
        await Awaitable.NextFrameAsync();
        gateway.HoldPatch = new TaskCompletionSource<bool>();

        ClickChip("Thinking", "low");
        await TestUtil.WaitUntil(() => Chat.SettingsChanging);
        await Awaitable.NextFrameAsync();
        var controls = new Func<VisualElement>[]
        {
            () => Chip("Model", "ollama/gpt-oss:120b"), () => Page("Model/Dropdown"), () => SettingsPanel.Find(SettingsWindowView.TabName(SettingsWindowTab.Affect)),
        };
        Assert.That(Array.ConvertAll(controls, c => SettingsWindowView.Usable(c())), Is.All.False);
        Assert.That(SettingsWindowView.Usable(SettingsPanel.Find("Affect/" + AffectTab.ReactionPath)), Is.False, "nor the other tabs");
        Assert.That(StatusPanel.Interactable("Gear"), Is.False);
        Assert.That(StatusPanel.Interactable("Chat"), Is.True, "the chat window can still be opened and closed");

        gateway.HoldPatch.SetResult(true);
        await TestUtil.WaitUntil(() => !Chat.SettingsChanging);
        await Awaitable.NextFrameAsync();
        Assert.That(Array.ConvertAll(controls, c => SettingsWindowView.Usable(c())), Is.All.True);
        Assert.That(StatusPanel.Interactable("Gear"), Is.True);
    }

    // Low-road resonance (#246): an utterance is analysed by a voice analysis server that answers with body; no reply ever comes.
    async Task<(EmotionSmiley smiley, Vector3 trust)> SayWithAnalysis(string body, bool emotionalReaction = true)
    {
        using var server = new FakeHttpServer { ResponseBody = body };
        var voiceAnalysisServer = CreateVoiceAnalysisServer(server);
        var smiley = CreateSmiley(out var sphere);
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;   // the failed analysis logs an error
        try
        {
            CreateChat(withSpeechToText: true, voiceAnalysisServer: voiceAnalysisServer, emotionInput: sphere.GetComponent<EmotionInput>());
            speechToText.Transcript = "";   // nothing is sent to the agent, so no reply can come; the voice is analysed all the same
            Chat.Pipeline.EmotionalReaction = emotionalReaction;
            Assert.That(EmotionTranslations.Create(EmotionModel.Plutchik).TryToPad("trust", out var trust));
            await Awaitable.NextFrameAsync();
            utterances.Detect(new float[16000], 16000);
            await TestUtil.WaitUntil(() => Chat.Pipeline.LastRecognition != null || Chat.Pipeline.Status.StateOf(PipelineComponent.VoiceAnalysis) == ComponentState.Failed);
            await Awaitable.WaitForSecondsAsync(0.3f);
            return (smiley, trust);
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            UnityEngine.Object.Destroy(sphere);
            UnityEngine.Object.Destroy(voiceAnalysisServer.gameObject);
        }
    }

    const string ExcitedVoice = "{\"pleasure\":0.9,\"arousal\":0.8,\"dominance\":0.7,\"voiceprint\":[0.6,0.8]}";

    [Test]
    public async Task Resonance_ARecognizedVoiceEmotion_MovesTheSmileyDestination_BeforeAnyReplyArrives()
    {
        var (smiley, trust) = await SayWithAnalysis(ExcitedVoice);

        // Trust moves 30 %, 30 % and 15 % of the way to the voice emotion (#254).
        Assert.That(Vector3.Distance(smiley.Destination, new Vector3(0.662f, 0.1175f, 0.519375f)), Is.LessThan(0.05f));
    }

    [Test]
    public async Task Resonance_AFailedAnalysis_LeavesTheSmileyAtTrust()
    {
        var (smiley, trust) = await SayWithAnalysis("{}");

        Assert.That(Vector3.Distance(smiley.Destination, trust), Is.LessThan(0.05f));
    }

    [Test]
    public async Task Resonance_WithEmotionalReactionOff_LeavesTheSmileyAtTrust()
    {
        var (smiley, trust) = await SayWithAnalysis(ExcitedVoice, emotionalReaction: false);

        Assert.That(Vector3.Distance(smiley.Destination, trust), Is.LessThan(0.05f));
    }
}
