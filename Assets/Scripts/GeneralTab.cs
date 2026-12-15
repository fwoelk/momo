using System;
using UnityEngine.UIElements;

/// <summary>
/// The General tab of the <see cref="SettingsWindow"/> (#89; called Settings until #206), in sections:
/// <list type="bullet">
/// <item>Model: the LLM the agent uses, among the models the gateway offers (<see cref="ModelSettings.Models"/>), each with an
/// icon for the inputs it declares (<see cref="ModelSettings.Inputs"/>, #298); empty while the gateway is not connected.</item>
/// <item>Thinking: its thinking level, among those the gateway offers for the model (<see cref="ModelSettings"/>);
/// disabled while none can be chosen.</item>
/// <item>Sequential workflow: On or Off, one turn at a time instead of the parallel pipeline (<see cref="Pipeline.SequentialTurns"/>).</item>
/// <item>Play waiting snippets: On or Off, the short sounds while the agent thinks (<see cref="AgentVoice"/>).</item>
/// <item>Camera: On or Off, whether the agent may take looks through the headset camera (<see cref="Pipeline.Camera"/>, #294).</item>
/// <item>Movement, only where Momo moves (the headset, #100): how she moves, among <see cref="MotionModeLabels"/>, the
/// modes of the motion system. It is the only way to change the mode.</item>
/// </list>
/// Speaker recognition has a tab of its own (<see cref="SpeakerTab"/>, #206). The tab is drawn in the panel of the settings window (<see cref="SettingsWindowView"/>, #278): its sections are
/// in <c>SettingsWindow.uxml</c>, and the tab removes those it does not have. It draws into each new tree of the panel again.
/// </summary>
public class GeneralTab
{
    /// <summary>The titles of the sections, as the UXML has them.</summary>
    public const string ModelTitle = "Model";
    public const string ThinkingTitle = "Thinking";
    public const string SequentialTitle = "Sequential workflow";
    public const string SnippetsTitle = "Play waiting snippets";
    public const string CameraTitle = "Camera";
    public const string MotionTitle = "Movement";
    /// <summary>The labels of the motion modes, in the order of the motion system's <c>MotionMode</c>.</summary>
    public static readonly string[] MotionModeLabels = { "Fixed", "Relative to user", "Intelligent" };

    /// <summary>The sections with a dropdown, by their names in the UXML, in their order.</summary>
    public static readonly string[] DropdownSections = { "Model", "Thinking", "Sequential", "Snippets", "Camera", "Motion" };
    /// <summary>The icon column of the selected model in the Model dropdown (#298).</summary>
    public static readonly string[] ModelInputPaths = { "Model/Dropdown/Inputs", "Model/Dropdown/Inputs/Image", "Model/Dropdown/Inputs/Video" };

    static readonly string[] OnOff = { "On", "Off" };

    readonly SettingsWindowView view;
    readonly ModelSettings settings;
    readonly Func<int> motionMode;   // null where Momo does not move
    readonly Action<int> selectMotionMode;
    readonly Func<bool> sequentialTurns;   // null where there is no such setting
    readonly Action<bool> selectSequentialTurns;
    readonly Func<bool> waitingSnippets;   // null where there is no such setting
    readonly Action<bool> selectWaitingSnippets;
    readonly Func<bool> camera;   // null where there is no such setting
    readonly Action<bool> selectCamera;
    // The elements of the tree bound now; null until one is.
    PanelDropdown modelDropdown, thinkingDropdown, sequentialDropdown, snippetDropdown, cameraDropdown, motionDropdown;
    string loggedModelState;

    /// <summary>
    /// Builds the tab into the General page of <paramref name="view"/>. <paramref name="motionMode"/> and <paramref name="selectMotionMode"/>, the index of the current
    /// mode among <see cref="MotionModeLabels"/> and the choice of one, keep the Movement section; they are null where
    /// Momo does not move. <paramref name="sequentialTurns"/> and <paramref name="selectSequentialTurns"/>, whether the
    /// turns are sequential and the choice of it, keep the Sequential workflow section; both or neither. The same goes
    /// for <paramref name="waitingSnippets"/> and <paramref name="selectWaitingSnippets"/>, the Play waiting snippets section,
    /// and for <paramref name="camera"/> and <paramref name="selectCamera"/>, the Camera section.
    /// </summary>
    public GeneralTab(SettingsWindowView view, ModelSettings settings, Func<int> motionMode = null, Action<int> selectMotionMode = null,
        Func<bool> sequentialTurns = null, Action<bool> selectSequentialTurns = null,
        Func<bool> waitingSnippets = null, Action<bool> selectWaitingSnippets = null,
        Func<bool> camera = null, Action<bool> selectCamera = null)
    {
        if ((motionMode == null) != (selectMotionMode == null))
            throw new ArgumentException("The mode and its selection come together: both, or neither.");
        if ((sequentialTurns == null) != (selectSequentialTurns == null))
            throw new ArgumentException("The setting and its selection come together: both, or neither.");
        if ((waitingSnippets == null) != (selectWaitingSnippets == null))
            throw new ArgumentException("The setting and its selection come together: both, or neither.");
        if ((camera == null) != (selectCamera == null))
            throw new ArgumentException("The setting and its selection come together: both, or neither.");
        this.view = view;
        this.settings = settings;
        this.motionMode = motionMode;
        this.selectMotionMode = selectMotionMode;
        this.sequentialTurns = sequentialTurns;
        this.selectSequentialTurns = selectSequentialTurns;
        this.waitingSnippets = waitingSnippets;
        this.selectWaitingSnippets = selectWaitingSnippets;
        this.camera = camera;
        this.selectCamera = selectCamera;
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    // Finds the sections in the new tree, removes those the tab does not have, and draws everything again on the next Refresh.
    void Bind()
    {
        var page = view.GeneralPage;
        var overlay = view.Find(SettingsWindowView.OverlayName);
        PanelDropdown Dropdown(string section, bool kept, Action<int> onPick, bool inputs = false)
        {
            var element = SettingsWindowView.FindIn(page, section);
            var options = SettingsWindowView.FindIn(overlay, section + PanelDropdown.OptionsSuffix);
            if (kept)
                return new PanelDropdown(element, options, view.OptionTemplate, onPick, inputs, view.WatchHints);
            element.RemoveFromHierarchy();
            options.RemoveFromHierarchy();
            return null;
        }
        modelDropdown = Dropdown("Model", true, index =>
        {
            if (index >= settings.Models.Count)   // the list shrank since the dropdown was drawn
                return;
            var model = settings.Models[index];
            AppLog.Log($"OpenClaw: model dropdown picked {index} = '{model}'");
            _ = settings.SelectModel(model);
        }, inputs: true);
        thinkingDropdown = Dropdown("Thinking", true, index =>
        {
            AppLog.Log($"OpenClaw: thinking dropdown picked {index}");
            _ = settings.SelectThinking(index);
        });
        sequentialDropdown = Dropdown("Sequential", sequentialTurns != null, index => selectSequentialTurns(index == 0));
        snippetDropdown = Dropdown("Snippets", waitingSnippets != null, index => selectWaitingSnippets(index == 0));
        cameraDropdown = Dropdown("Camera", camera != null, index => selectCamera(index == 0));
        motionDropdown = Dropdown("Motion", motionMode != null, index => selectMotionMode(index));
    }

    /// <summary>Shows what has changed; call every frame while the tab is shown.</summary>
    public void Refresh()
    {
        LogModelState();
        if (modelDropdown == null)
            return;
        modelDropdown.Show(settings.Models, settings.ModelIndex, settings.ModelAvailable, settings.DeclaredInputs);
        thinkingDropdown.Show(settings.ThinkingMenu, settings.ThinkingIndex, settings.ThinkingAvailable);
        sequentialDropdown?.Show(OnOff, sequentialTurns() ? 0 : 1, true);
        snippetDropdown?.Show(OnOff, waitingSnippets() ? 0 : 1, true);
        cameraDropdown?.Show(OnOff, camera() ? 0 : 1, true);
        motionDropdown?.Show(MotionModeLabels, motionMode(), true);
    }

    // Logs what the model and thinking sections show whenever it changes.
    void LogModelState()
    {
        if (!AppLog.LogEnabled)
            return;
        var model = settings.ModelIndex;
        var state = $"OpenClaw: settings tab shows model {(model >= 0 ? $"'{settings.Models[model]}'" : "none")} of {settings.Models.Count}, " +
            $"model controls enabled: {settings.ModelAvailable}, " +
            $"thinking {(settings.ThinkingIndex >= 0 ? settings.ThinkingText : "none")} of {settings.ThinkingMenu.Length} levels, " +
            $"thinking controls enabled: {settings.ThinkingAvailable}, changing: {settings.Changing}";
        if (state == loggedModelState)
            return;
        loggedModelState = state;
        AppLog.Log(state);
    }
}
