using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>The tabs of the <see cref="SettingsWindow"/>.</summary>
public enum SettingsWindowTab { General, Speaker, Stt, Tts, Vad, Affect }

/// <summary>
/// The settings window: a world-space window of its own on Momo's left, opened and closed only by the gear of the
/// status window (#81, #89, #104). It has six tabs: General (<see cref="GeneralTab"/>, until #206 called Settings), Speaker (<see cref="SpeakerTab"/>, #206), STT (<see cref="SttTab"/>, #361), TTS (<see cref="TtsTab"/>),
/// VAD (<see cref="VadTab"/>, #196) and Affect (<see cref="AffectTab"/>, #252, #255). It is closed at start and opens on General.
/// Its text is as large as the chat window's. While <c>locked</c> says so (the model or thinking level changes, #65), none of its
/// controls can be used.
/// The window, its tab headers and its six tabs are a UI Toolkit panel (<see cref="SettingsWindowView"/>, #278, #279–#281), whose
/// hints are in its UXML; only the Affect tab's PAD cube is 3D geometry in front of it.
/// </summary>
public class SettingsWindow
{
    public static readonly string[] TabLabels = { "General", "Speaker", "STT", "TTS", "VAD", "Affect" };

    readonly Func<bool> locked;
    readonly GeneralTab settings;
    readonly SttTab stt;
    readonly TtsTab tts;
    readonly VadTab vad;
    readonly AffectTab affect;
    readonly SpeakerTab speaker;
    SettingsWindowTab tab;

    /// <summary>
    /// Builds the settings window, closed, in <paramref name="parent"/>; each factory builds its tab into the panel it is given. A tab
    /// without a factory (null) is left out, but for Settings; the Speaker tab's header too, as there is no speaker recognition.
    /// </summary>
    public SettingsWindow(Transform parent, Func<bool> locked, Func<SettingsWindowView, GeneralTab> createGeneral,
        Func<SettingsWindowView, TtsTab> createTts, Func<SettingsWindowView, VadTab> createVad, Func<SettingsWindowView, AffectTab> createAffect,
        Func<SettingsWindowView, SttTab> createStt = null, Func<SettingsWindowView, SpeakerTab> createSpeaker = null)
    {
        this.locked = locked;
        // The prefab's root is the middle of the window, where the coordinator places it.
        var window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"), parent, false);
        window.name = "SettingsWindow";
        Root = window.transform;
        View = window.GetComponentInChildren<SettingsWindowView>();
        View.TabClicked += index => Tab = (SettingsWindowTab)index;
        View.Bind();
        settings = createGeneral(View);
        stt = createStt?.Invoke(View);
        tts = createTts?.Invoke(View);
        vad = createVad?.Invoke(View);
        affect = createAffect?.Invoke(View);
        speaker = createSpeaker?.Invoke(View);
        if (speaker == null)
        {
            View.Bound += HideSpeakerTab;
            HideSpeakerTab();
        }
        Tab = SettingsWindowTab.General;
        window.SetActive(false);
    }

    void HideSpeakerTab() => View.Find(SettingsWindowView.TabName(SettingsWindowTab.Speaker)).style.display = DisplayStyle.None;

    /// <summary>The window, placed by its middle.</summary>
    public Transform Root { get; }

    /// <summary>The window's panel: the tab headers and the tabs.</summary>
    public SettingsWindowView View { get; }

    /// <summary>The Affect tab; null without one.</summary>
    public AffectTab Affect => affect;

    /// <summary>The hint shown in this window now; null while none is.</summary>
    public string Hint => View.Hint;

    /// <summary>Whether the settings window is shown. It opens on General.</summary>
    public bool Open
    {
        get => Root.gameObject.activeSelf;
        set
        {
            if (value == Open)
                return;
            Root.gameObject.SetActive(value);
            if (!value)
            {
                vad?.Stop();
                return;
            }
            // A hidden panel has no tree: bind the new one at once, so that it shows on this frame.
            View.Bind();
            Tab = SettingsWindowTab.General;
            Refresh();
        }
    }

    /// <summary>The tab shown.</summary>
    public SettingsWindowTab Tab
    {
        get => tab;
        set
        {
            if (tab == SettingsWindowTab.Vad && value != tab)
                vad?.Stop();
            if (value != SettingsWindowTab.Affect)
                affect?.Hide();
            tab = value;
            View.ShowTab((int)value);
        }
    }

    /// <summary>Shows what has changed in the tab shown; call every frame while the settings window is open.</summary>
    public void Refresh()
    {
        View.SetLocked(locked());
        if (tab == SettingsWindowTab.General)
            settings?.Refresh();
        else if (tab == SettingsWindowTab.Stt)
            stt?.Refresh();
        else if (tab == SettingsWindowTab.Tts)
            tts?.Refresh();
        else if (tab == SettingsWindowTab.Vad)
            vad?.Refresh();
        else if (tab == SettingsWindowTab.Affect)
            affect?.Refresh();
        else
            speaker?.Refresh();
    }
}
