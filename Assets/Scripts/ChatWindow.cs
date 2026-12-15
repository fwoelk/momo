using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// The chat window: a world-space window with the log of what the user and the agent say (<see cref="Pipeline.Log"/>).
/// With <c>textInput</c> (the desktop) it also has the Text/Voice button, labelled with the current mode, the input
/// field, whose placeholder (in <c>ChatWindow.uxml</c>) never changes, Send and Clear: Enter or Send hands the text to
/// <c>send</c>, Text/Voice calls <c>switchMode</c>, Clear empties the log. One can type in text mode only, and not while a mode switch lasts or a sequential turn is under way (<see cref="Pipeline.InputClosed"/>); the Text/Voice button waits for it too. While <c>locked</c> says so (the model or thinking level changes, #65) all its controls are.
/// It is open at every start; closing it only hides it. The window is a UI Toolkit panel (<see cref="ChatWindowView"/>, #277); the
/// hints and the placeholder are in its UXML (<see cref="PanelHint"/>).
/// </summary>
public class ChatWindow
{
    /// <summary>The start of a look's caption in the log and its preview (#296).</summary>
    public const string LookCaptionPrefix = "Look · ";

    /// <summary>The caption of a look taken at <paramref name="at"/>: "Look · time", in local time.</summary>
    public static string LookCaption(DateTime at) => LookCaptionPrefix + at.ToLocalTime().ToString("HH:mm");

    readonly Pipeline pipeline;
    readonly Func<bool> locked;
    readonly bool textInput;
    readonly ChatWindowView view;
    int shownLog = -1;   // the version of the log shown
    bool wasLocked, wasTyping, wasSwitchable;   // as last shown

    /// <summary>Builds the window, open, in <paramref name="parent"/>.</summary>
    public ChatWindow(Transform parent, Pipeline pipeline, Func<bool> locked, bool textInput, Action<string> send, Action switchMode)
    {
        this.pipeline = pipeline;
        this.locked = locked;
        this.textInput = textInput;
        // The prefab's root is placed by the middle of the window, as the canvas was.
        var window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("ChatWindow"), parent, false);
        window.name = "ChatWindow";
        Root = window.transform;
        view = window.GetComponentInChildren<ChatWindowView>();
        // The hint of the Text/Voice button in text mode is the variant label "Mode.text" in the UXML.
        view.HintState = name => name == ChatWindowView.ModeName && pipeline.Mode == InteractionMode.Text ? "text" : null;
        if (!textInput)
        {
            view.WithoutTextInput();
            return;
        }
        view.ShowMode(pipeline.Mode.ToString());
        view.ModeClicked += switchMode;
        view.SendClicked += () => send(view.InputText);
        view.ClearClicked += () =>
        {
            view.ClosePreview();
            pipeline.Clear();
            Refresh();
        };
    }

    /// <summary>The window, placed by its middle.</summary>
    public Transform Root { get; }

    /// <summary>The window's panel, for the tests and for the input checks.</summary>
    public ChatWindowView View => view;

    /// <summary>
    /// Whether the window is shown; hiding it changes nothing else. A hidden panel has no tree: on reopening the view binds the new one
    /// at once, the log scrolls to its end and the input field, if it works, takes the focus.
    /// </summary>
    public bool Open
    {
        get => Root.gameObject.activeSelf;
        set
        {
            if (value == Open)
                return;
            Root.gameObject.SetActive(value);
            if (!value)
                return;
            view.Bind();
            // Refresh focuses the field when it becomes usable, which does nothing while the window is hidden.
            if (textInput && view.Interactable(ChatWindowView.InputName))
                view.FocusInput();
        }
    }

    /// <summary>The hint shown in this window now; null while none is.</summary>
    public string Hint => view.Hint;

    /// <summary>Shows the log and the mode, if they have changed.</summary>
    public void Refresh()
    {
        if (shownLog != pipeline.Log.Version)
        {
            shownLog = pipeline.Log.Version;
            view.ShowLog(pipeline.Log.Entries.Select(Item).ToList());
        }
        if (!textInput)
            return;
        var mode = pipeline.Mode.ToString();
        if (view.ModeText != mode)
            view.ShowMode(mode);
        // Typing works in text mode, once a switch has run through; the Mode button waits for that too.
        var typing = !locked() && pipeline.Mode == InteractionMode.Text && !pipeline.InputClosed;
        var switchable = !locked() && !pipeline.Switching;
        if (wasLocked == locked() && wasTyping == typing && wasSwitchable == switchable)
            return;
        wasLocked = locked();
        wasTyping = typing;
        wasSwitchable = switchable;
        view.SetInteractable(ChatWindowView.InputName, typing);
        view.SetInteractable(ChatWindowView.SendName, typing);
        view.SetInteractable(ChatWindowView.ClearName, !wasLocked);
        view.SetInteractable(ChatWindowView.ModeName, switchable);
        if (typing)
            view.FocusInput();
    }

    /// <summary>Empties the input field: whatever is sent, it starts empty again.</summary>
    public void MessageSent()
    {
        if (textInput)
            view.InputText = "";
    }

    // One row of the log: a message (the speaker in bold, then the text) or a look with its caption.
    static ChatWindowView.LogItem Item(ConversationLog.Entry entry)
    {
        if (!entry.IsLook)
            return ChatWindowView.LogItem.Message($"<b>{entry.Who}:</b> {entry.Text}");
        var caption = LookCaption(entry.At);
        return ChatWindowView.LogItem.Look(entry.Look, caption, caption);
    }
}
