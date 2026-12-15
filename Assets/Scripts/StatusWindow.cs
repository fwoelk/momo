using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// The status window: a small world-space window below Momo's face, a little wider than the head, with three rows (#104, #112),
/// and below its lower edge the <see cref="TitleBarView"/> (#125), whose close button closes the app (#112, #143). The window is one UI Toolkit
/// panel (<see cref="StatusWindowView"/>, #276, #275); the title bar is another, so that it can sit in its fixed slot, and the handle is
/// a third (<see cref="HandleLook"/>). The hints are the tooltips in the UXML (<see cref="PanelHint"/>).
/// <list type="number">
/// <item>Buttons, left to right as the windows lie around Momo: the gear opens and closes the <see cref="SettingsWindow"/>; the
/// mic button mutes the microphone (<see cref="IUtteranceSource.Muted"/>, #88), its icon crossed out while muted, with a thin
/// bar for the microphone level (−80…0 dBFS, the scale of the meter of the <see cref="VadTab"/>), red while an utterance runs; the chat window button opens and closes the
/// <see cref="ChatWindow"/>. In text mode the mic button stays, disabled, without a level.</item>
/// <item>The status line, left-aligned, says what failed, in red, or else a backlog, dim (<see cref="PipelineStatus.Line"/>,
/// #136); otherwise it is empty, except that the microphone can be muted or missing (<see cref="IUtteranceSource.State"/>,
/// #54). It wraps to two lines at most, then ends in "…". The status window always has room for two lines, so it never
/// changes its size, and the buttons don't move, when the status changes.</item>
/// <item>Five component icons show what the conversation is doing (<see cref="PipelineComponent"/>, <see cref="PipelineStatus.StateOf"/>):
/// listening, then transcribing and analysing one above the other, the agent run, speaking. Each is grey, pulsing while it
/// works, or red after a failure, and several can work at once. The icon of the agent run shows what the agent does
/// (<see cref="AgentActivity"/>), also the one that failed (#124). A <c>›</c> in front of each component but the first stands
/// for the queue that feeds it; a number sits on it while entries wait (<see cref="PipelineStatus.WaitingBefore"/>).</item>
/// </list>
public class StatusWindow
{
    const float Width = StatusWindowView.WindowWidth;   // a little wider than the head
    const float TwoLinesEstimate = 32;   // two lines of the status line until the panel has loaded and can measure them

    // Tints of the white mic icon while listening and while muted (where it is also crossed out).
    static readonly Color MicOnIconColor = UiKit.Colors.Failed;
    static readonly Color MicOffIconColor = UiKit.Colors.TextDim;
    // Tints of the white component icons by state.
    static readonly Color ComponentIdleColor = UiKit.Colors.TextDim;
    static readonly Color ComponentFailedColor = UiKit.Colors.Failed;
    // The level bar while no utterance runs and while one does.
    static readonly Color LevelBelowColor = UiKit.Colors.TextDim;
    static readonly Color LevelAboveColor = UiKit.Colors.LevelHot;
    static readonly Color StatusDoingColor = UiKit.Colors.TextDim;   // the status line while it says what Momo or the microphone does

    // Icons (in Resources) of the components; their hints are the tooltips in the UXML. Material Symbols "graphic_eq", "notes", "psychology"
    // and "volume_up" (filled), Apache License 2.0, github.com/google/material-design-icons; white, so they can be
    // tinted. The icon of voice analysis, a face, is drawn for this project.
    // Icon (in Resources) of the working component by AgentActivity; what it says is the variant label "Agent.<activity>" in the UXML.
    // Material Symbols "psychology", "travel_explore", "menu_book" and "photo_camera" (filled), Apache License 2.0.
    // Looking is the red camera (#295).
    static readonly string[] ActivityIcons = { "ThinkingIcon", "LookingUpIcon", "RememberingIcon", "CameraIcon" };

    /// <summary>What the status line says while the turn has nothing to say and the microphone cannot be used (#54, #124).</summary>
    public const string MutedStatus = "Muted";
    public const string LookingStatus = "Momo is looking.";
    public const string SwitchingStatus = "Switching mode: Momo finishes first";
    public const string NoMicrophoneStatus = "No microphone found";

    readonly Pipeline pipeline;
    readonly IUtteranceSource utterances;
    readonly Func<bool> locked;
    readonly StatusWindowView view;   // the window: buttons, mic level, status line, component icons, queue markers and hint, in UI Toolkit
    readonly TitleBarView titleBar;
    readonly Texture2D[] activityIcons;
    string shownStatus;   // as last shown, before it was shortened
    bool shownLooking;   // as last shown: the camera icon stands in the status line (#295)
    Color statusColor = ComponentFailedColor;   // as last shown
    string shownText = "";   // the status line as shown, after it was shortened
    float twoLines;   // the height of two lines of the status line, in panel pixels; measured once the panel has loaded, 0 before
    float statusHeight;   // the height of the window's status line part now: twoLines, or its estimate before that
    float windowHeight = StatusWindowView.Top + StatusWindowView.Bottom + TwoLinesEstimate;
    bool muted;   // as last shown

    /// <summary>
    /// Builds the status window in <paramref name="parent"/>; its buttons open and close the two windows and
    /// <paramref name="closeApp"/>.
    /// </summary>
    public StatusWindow(Transform parent, Pipeline pipeline, IUtteranceSource utterances, Func<bool> locked,
        ChatWindow chatWindow, SettingsWindow settingsWindow, Action closeApp)
    {
        this.pipeline = pipeline;
        this.utterances = utterances;
        this.locked = locked;
        // The prefab's root is placed by the window's lower edge, level with the other windows'; the window grows upwards from it.
        var window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("StatusWindow"), parent, false);
        window.name = "StatusWindow";
        Root = window.transform;
        view = window.GetComponentInChildren<StatusWindowView>();
        activityIcons = ActivityIcons.Select(icon => Resources.Load<Texture2D>(icon)).ToArray();

        // Button row, left to right: the gear, the mic and the chat window, as the windows lie around Momo. Material Symbols "chat" (filled),
        // "mic" (filled) and "settings" (filled), Apache License 2.0, github.com/google/material-design-icons; white, so they can be tinted.
        view.GearClicked += () => settingsWindow.Open = !settingsWindow.Open;
        view.ChatClicked += () => chatWindow.Open = !chatWindow.Open;
        view.MicClicked += () =>
        {
            if (utterances != null)
                utterances.Muted = !utterances.Muted;
            Refresh();
        };
        // The state of an element, for the variant of its hint in the UXML; null while it is in its usual one.
        view.HintState = name => name switch
        {
            StatusWindowView.GearName => settingsWindow.Open ? "open" : null,
            StatusWindowView.ChatName => chatWindow.Open ? "open" : null,
            StatusWindowView.MicName => Mode == InteractionMode.Text ? "text" : utterances == null ? "none" : locked() ? "locked" : Muted ? "muted" : null,
            nameof(PipelineComponent.Agent) => pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Busy ? pipeline.Status.Activity.ToString().ToLowerInvariant() : null,
            _ => null,
        };

        // The title bar below the window; its close button closes the app (#112, #143).
        var bar = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("StatusTitleBar"), Root, false);
        bar.name = "TitleBar";
        bar.transform.localPosition = new Vector3(0, -TitleBarView.PanelOffset, bar.transform.localPosition.z);
        titleBar = bar.GetComponent<TitleBarView>();
        titleBar.CloseClicked += closeApp;
        ShowStatus("");
    }

    /// <summary>The status window's height in meters; it stays the same whatever the status line says.</summary>
    public float Height => windowHeight * UiKit.MetersPerPixel;

    /// <summary>The title bar in the slot below the status window's lower edge, where the handle hangs from.</summary>
    public TitleBarView TitleBar => titleBar;

    /// <summary>The status window, placed by the middle of its lower edge.</summary>
    public Transform Root { get; }

    /// <summary>The window's panel, for the tests and for the input checks.</summary>
    public StatusWindowView View => view;

    /// <summary>The hint shown in this status window now, or on its title bar; null while none is.</summary>
    public string Hint => view.Hint ?? titleBar.Hint;

    InteractionMode Mode => pipeline.Mode;
    bool Muted => utterances != null && utterances.Muted;
    // While the agent's look tool runs (#295).
    bool Looking => pipeline.Status.StateOf(PipelineComponent.Agent) == ComponentState.Busy && pipeline.Status.Activity == AgentActivity.Looking;

    /// <summary>Shows the components, the status line and the state of the buttons; call every frame.</summary>
    public void Refresh()
    {
        if (!view.Ready)
            return;
        // What the pipeline says; while it says nothing, in voice mode, that the microphone is muted or missing (#54).
        // A look shows what the agent does (#295), but an error or backlog stays visible ahead of it.
        var (line, failed) = pipeline.Status.Line;
        var looking = Looking;
        var status = line.Length > 0 ? line
            : looking ? LookingStatus
            : pipeline.Switching ? SwitchingStatus
            : utterances == null || Mode == InteractionMode.Text ? ""
            : utterances.State switch
            {
                ListeningState.NoMicrophone => NoMicrophoneStatus,
                ListeningState.Muted => MutedStatus,
                _ => "",
            };
        if (shownStatus != status || shownLooking != looking)
            ShowStatus(status);
        // Once the panel has loaded: its line height is known, so the status line is cut to two lines.
        if (twoLines == 0)
            ShowStatus(status);
        statusColor = failed ? ComponentFailedColor : StatusDoingColor;
        view.ShowStatus(shownText, statusColor);
        // The mic button works on any microphone in voice mode, including while input is closed during speech.
        view.SetInteractable(StatusWindowView.MicName, utterances != null && Mode == InteractionMode.Voice && !locked());
        view.SetInteractable(StatusWindowView.GearName, !locked());
        if (muted != Muted)
        {
            muted = Muted;
            view.ShowMic(muted, muted ? MicOffIconColor : MicOnIconColor);
        }
        ShowComponents();
    }

    // Tints the component icons, the busy ones pulsing, shows what the agent does in the agent run, shows the queue numbers,
    // and sets the level bar of the mic button.
    void ShowComponents()
    {
        var status = pipeline.Status;
        var activity = activityIcons[status.StateOf(PipelineComponent.Agent) != ComponentState.Idle ? (int)status.Activity : 0];
        var pulse = 0.55f + 0.45f * Mathf.Sin(Time.realtimeSinceStartup * 6);
        foreach (PipelineComponent component in Enum.GetValues(typeof(PipelineComponent)))
        {
            var busyColor = component == PipelineComponent.Agent && status.Activity == AgentActivity.Looking ? ComponentFailedColor : UiKit.Colors.Accent;
            view.ShowComponent(component, status.StateOf(component) switch
            {
                ComponentState.Idle => ComponentIdleColor,
                ComponentState.Busy => UiKit.Colors.Fade(busyColor, pulse),
                _ => ComponentFailedColor,
            }, component == PipelineComponent.Agent ? activity : null);
            if (component != PipelineComponent.Vad)
                view.ShowQueue(component, status.WaitingBefore(component), ComponentIdleColor);
        }
        var showLevel = utterances != null && Mode == InteractionMode.Voice;
        if (!showLevel)
        {
            view.ShowLevel(false, 0, LevelBelowColor);
            return;
        }
        // Empty while muted.
        // The scale of the meter of the VAD tab; red for as long as an utterance runs (#196).
        var history = utterances.History;
        view.ShowLevel(true, Muted ? 0 : Mathf.InverseLerp(VadTimeline.MinDb, 0, history.CurrentLevelDb), history.UtteranceRunning ? LevelAboveColor : LevelBelowColor);
    }

    // Shows the status line, shortened to two lines with "…". The status window is always as high as two lines need, so it
    // keeps its size whatever the line says. Before the panel has loaded, nothing can be measured: the line is shown whole in
    // an estimated height, and Refresh shows it again once the panel has loaded.
    void ShowStatus(string status)
    {
        shownStatus = status;
        var looking = Looking;
        shownLooking = looking;
        if (view.Ready)
            twoLines = 2 * TextHeight("A", looking); // measured each time: the first measure is before the font has its line height
        var shown = status;
        if (twoLines > 0 && TextHeight(shown, looking) > twoLines)
        {
            // The longest text that fits: the height grows with the cut, so halve the range of cuts. "…" alone always fits.
            int fits = 0, tooLong = status.Length;
            while (tooLong - fits > 1)
            {
                var cut = (fits + tooLong) / 2;
                if (TextHeight(status.Substring(0, cut).TrimEnd() + "…", looking) > twoLines)
                    tooLong = cut;
                else
                    fits = cut;
            }
            shown = status.Substring(0, fits).TrimEnd() + "…";
        }
        shownText = shown;
        statusHeight = twoLines > 0 ? twoLines : TwoLinesEstimate;
        windowHeight = StatusWindowView.Top + StatusWindowView.Bottom + statusHeight;
        view.Resize(windowHeight);
        view.ShowLook(looking, statusHeight);
        view.ShowStatus(shownText, statusColor);
    }

    // The height of a text on the status line, wrapped at its width, in panel pixels; the camera icon leaves less width while looking (#295).
    float TextHeight(string value, bool looking) =>
        view.TextHeight(value, Width - (looking ? StatusWindowView.LookInset : StatusWindowView.TextInset) - 8);
}
