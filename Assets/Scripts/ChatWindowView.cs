using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The panel of the <see cref="ChatWindow"/> (#277), in UI Toolkit (<c>Assets/UI/ChatWindow.uxml</c>, prefab <c>ChatWindow</c>): the log, one
/// <c>ChatMessage.uxml</c> per message, and, with text input, the Text/Voice button, the input field, Send and Clear. It finds its
/// elements by name and draws what <see cref="ChatWindow"/> tells it; it knows nothing of the pipeline. The hints are the tooltips in the
/// UXML (<see cref="PanelHint"/>). Hiding the window deactivates it, which drops the panel's tree; on reopening it binds the new tree and
/// shows again what it showed, the text typed but not sent included.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class ChatWindowView : MonoBehaviour
{
    /// <summary>The size of the window, which is the surface, in panel pixels (<see cref="UiKit.WindowSize"/>).</summary>
    public const float WindowWidth = 400, WindowHeight = 500;
    /// <summary>The room below the window in the panel for the hint of a button of the bottom row: three lines.</summary>
    public const float HintRoom = 60;

    /// <summary>The names of the elements the code looks up in the UXML.</summary>
    public const string SurfaceName = "Surface", LogName = "Log", ModeName = "Mode", InputName = "Input", SendName = "Send", ClearName = "Clear",
        PreviewName = "Preview", PreviewImageName = "PreviewImage", PreviewCaptionName = "PreviewCaption";

    /// <summary>The states of an element whose hint changes with them: the hint of each is a hidden label of the element in the UXML.</summary>
    public static readonly (string element, string[] states)[] HintStates =
    {
        (ModeName, new[] { "text" }),
    };

    /// <summary>Every element name the code looks up; each must exist in the UXML (checked by a test).</summary>
    public static string[] ElementNames
    {
        get
        {
            var names = new List<string> { SurfaceName, LogName, ModeName, InputName, SendName, ClearName, PreviewName, PreviewImageName, PreviewCaptionName, PanelHint.HintName };
            foreach (var (element, states) in HintStates)
                foreach (var state in states)
                    names.Add(element + "." + state);
            return names.ToArray();
        }
    }

    static readonly string[] TextInputNames = { ModeName, InputName, SendName, ClearName };

    /// <summary>The name of the label of a message in its template (<c>ChatMessage.uxml</c>).</summary>
    public const string MessageName = "Message";
    /// <summary>The names of the elements of a look in its template (<c>ChatLook.uxml</c>).</summary>
    public const string LookName = "Look", LookImageName = "LookImage", LookCaptionRowName = "LookCaptionRow", LookIconName = "LookIcon", LookCaptionName = "LookCaption";

    /// <summary>One row of the log: a message (rich text), or a look (its JPEG and the caption "Look · time").</summary>
    public sealed class LogItem
    {
        public string Text { get; private set; }
        public byte[] Jpeg { get; private set; }
        public string Caption { get; private set; }
        public string PreviewCaption { get; private set; }
        public bool IsLook => Jpeg != null;

        public static LogItem Message(string text) => new LogItem { Text = text };
        public static LogItem Look(byte[] jpeg, string caption, string previewCaption) =>
            new LogItem { Jpeg = jpeg, Caption = caption, PreviewCaption = previewCaption };
    }

    // The texture of a look row, to destroy when the row goes or the tree is dropped.
    sealed class LookState
    {
        public byte[] Jpeg;
        public Texture2D Texture;
    }

    [SerializeField] VisualTreeAsset messageTemplate;
    [SerializeField] VisualTreeAsset lookTemplate;

    /// <summary>The template of one message, for the tests.</summary>
    public VisualTreeAsset MessageTemplate => messageTemplate;
    /// <summary>The template of one look, for the tests.</summary>
    public VisualTreeAsset LookTemplate => lookTemplate;

    VisualElement root;
    ScrollView log;
    TextField input;
    Label mode;
    VisualElement preview;
    Image previewImage;
    Label previewCaption;
    Texture2D previewTexture;
    PanelHint hints;
    // What the panel shows, to show again in a new tree.
    readonly List<LogItem> items = new List<LogItem>();
    readonly HashSet<Texture2D> textures = new HashSet<Texture2D>();
    string modeText = "", draft = "";
    bool textInput = true;
    readonly HashSet<string> disabled = new HashSet<string>();

    /// <summary>The root element of the loaded UXML; null until <see cref="Ready"/>.</summary>
    public VisualElement Root => root;

    /// <summary>The element named <paramref name="name"/>, or null.</summary>
    public VisualElement Find(string name) => root?.Q(name);

    /// <summary>The rectangle of the element named <paramref name="name"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect Bounds(string name) => PanelHint.BoundsIn(root, root.Q(name));

    /// <summary>The world position of a point of the panel, in panel pixels from its upper left corner; the panel's pivot is its middle.</summary>
    public Vector3 WorldPoint(Vector2 pixel) => PanelPixels.WorldPoint(GetComponent<UIDocument>(), pixel);

    /// <summary>True once the UXML is loaded and the elements are found.</summary>
    public bool Ready => root != null;

    /// <summary>The Text/Voice button, Send or Clear was clicked; Send also by Enter in the input field.</summary>
    public event Action ModeClicked, SendClicked, ClearClicked;

    /// <summary>The state of an element, by its name, for its hint; null for the usual one.</summary>
    public Func<string, string> HintState;

    /// <summary>The hint shown now; null while none is.</summary>
    public string Hint => hints?.Text;

    /// <summary>Whether the large preview is shown over the log.</summary>
    public bool PreviewOpen => preview != null && preview.ClassListContains("preview--shown");

    /// <summary>Shows <paramref name="item"/> large over the chat window; the next click on it closes it again.</summary>
    public void ShowPreview(LogItem item)
    {
        if (preview == null || previewImage == null || item.Jpeg == null)
            return;
        if (previewTexture != null)
            UnityEngine.Object.Destroy(previewTexture);
        previewTexture = Decode(item.Jpeg);
        if (previewTexture == null)
            return;
        previewImage.image = previewTexture;
        previewImage.scaleMode = ScaleMode.ScaleAndCrop;
        previewCaption.text = item.PreviewCaption;
        preview.EnableInClassList("preview--shown", true);
    }

    /// <summary>Closes the large preview, if it is open.</summary>
    public void ClosePreview()
    {
        preview?.EnableInClassList("preview--shown", false);
        if (previewTexture != null)
            UnityEngine.Object.Destroy(previewTexture);
        previewTexture = null;
        if (previewImage != null)
            previewImage.image = null;
    }

    /// <summary>The text in the input field.</summary>
    public string InputText
    {
        get => input != null ? input.value : draft;
        set
        {
            draft = value;
            input?.SetValueWithoutNotify(value);
            ShowEmpty();
        }
    }

    // The panel's size comes from here, not from the prefab: the window and the room for the hint below it.
    void Awake() => GetComponent<UIDocument>().worldSpaceSize = new Vector2(WindowWidth, WindowHeight + HintRoom);

    // The document builds its tree while it enables, in no fixed order against this component, and builds a new one each time it is
    // enabled again: bind on the first frame each tree is there.
    void Update() => Bind();

    // The document drops its tree when it is disabled: until the next one is bound, nothing is there to show.
    void OnDisable()
    {
        root = null;
        log = null;
        input = null;
        mode = null;
        preview = null;
        previewImage = null;
        previewCaption = null;
        hints = null;
        ClosePreview();
        foreach (var texture in textures)
            UnityEngine.Object.Destroy(texture);
        textures.Clear();
    }

    /// <summary>Binds the elements of the panel's tree, if it is new; the window calls it on reopening, so that it shows at once.</summary>
    public void Bind()
    {
        var rootElement = GetComponent<UIDocument>().rootVisualElement;
        if (rootElement == root || rootElement?.Q(LogName) == null)
            return;
        root = rootElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        log = root.Q<ScrollView>(LogName);
        // The log is at its end whenever it is laid out anew: a message came or grew, or the window was reopened.
        log.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => ScrollToEnd());
        log.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => ScrollToEnd());
        input = root.Q<TextField>(InputName);
        mode = root.Q<Label>(ModeName);
        preview = root.Q(PreviewName);
        previewImage = root.Q<Image>(PreviewImageName);
        previewCaption = root.Q<Label>(PreviewCaptionName);
        Click(PreviewName, ClosePreview);
        if (!textInput)
            RemoveTextInput();
        else
        {
            Click(ModeName, () => ModeClicked?.Invoke());
            Click(SendName, () => SendClicked?.Invoke());
            Click(ClearName, () => ClearClicked?.Invoke());
            input.SetValueWithoutNotify(draft);
            input.RegisterValueChangedCallback(e =>
            {
                draft = e.newValue;
                ShowEmpty();
            });
            // Enter sends, as Send does; the field keeps the text until the window empties it (MessageSent).
            input.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter && Interactable(SendName))
                    SendClicked?.Invoke();
            }, TrickleDown.TrickleDown);
            ShowEmpty();
            mode.text = modeText;
            foreach (var name in TextInputNames)
                ApplyInteractable(name);
        }
        hints = new PanelHint(root, root.Q(SurfaceName)) { StateOf = element => HintState?.Invoke(element.name) };
        ShowLog(items);
    }

    // A click works while the button is interactable; a disabled button still shows its hint.
    void Click(string name, Action action) => root.Q(name).RegisterCallback<ClickEvent>(_ =>
    {
        if (Interactable(name))
            action();
    });

    /// <summary>Removes the Text/Voice button, the input field, Send and Clear: the window only shows the log.</summary>
    public void WithoutTextInput()
    {
        textInput = false;
        if (root != null)
            RemoveTextInput();
    }

    void RemoveTextInput()
    {
        foreach (var name in TextInputNames)
            root.Q(name)?.RemoveFromHierarchy();
        input = null;
        mode = null;
    }

    /// <summary>Whether the element <paramref name="name"/> takes clicks or typing.</summary>
    public bool Interactable(string name) => !disabled.Contains(name);

    /// <summary>Lets the element <paramref name="name"/> take clicks or typing, or not (a button is dimmed).</summary>
    public void SetInteractable(string name, bool interactable)
    {
        if (interactable)
            disabled.Remove(name);
        else
            disabled.Add(name);
        ApplyInteractable(name);
    }

    void ApplyInteractable(string name)
    {
        var element = root?.Q(name);
        if (element == null)
            return;
        if (element == input)
            input.SetEnabled(Interactable(name));
        else
            element.EnableInClassList("chip--disabled", !Interactable(name));
    }

    /// <summary>Labels the Text/Voice button with the mode.</summary>
    public void ShowMode(string text)
    {
        modeText = text;
        if (mode != null)
            mode.text = text;
    }

    /// <summary>The mode the Text/Voice button says.</summary>
    public string ModeText => modeText;

    /// <summary>
    /// Shows <paramref name="entries"/>, one message or look each, and keeps the log at its end. The rows already shown are reused, so a
    /// reply that streams in changes the text of one row, and a look keeps its thumbnail.
    /// </summary>
    public void ShowLog(IReadOnlyList<LogItem> entries)
    {
        if (!ReferenceEquals(entries, items))
        {
            items.Clear();
            items.AddRange(entries);
        }
        if (log == null)
            return;
        var rows = log.contentContainer;
        while (rows.childCount > items.Count)
            RemoveRow(rows, rows.childCount - 1);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (i == rows.childCount)
            {
                AddRow(rows, item, -1);
                continue;
            }
            var row = rows[i];
            if (row.userData is LookState state)
            {
                if (!item.IsLook || !ReferenceEquals(state.Jpeg, item.Jpeg))
                {
                    RemoveRow(rows, i);
                    AddRow(rows, item, i);
                }
                continue;
            }
            if (item.IsLook)
            {
                RemoveRow(rows, i);
                AddRow(rows, item, i);
                continue;
            }
            var label = row.Q<Label>(MessageName);
            if (label != null && label.text != item.Text)
                label.text = item.Text;
        }
        ScrollToEnd();
    }

    // Adds the row of an item, at index or at the end, and fills it in.
    void AddRow(VisualElement parent, LogItem item, int index)
    {
        if (item.IsLook)
            lookTemplate.CloneTree(parent);
        else
            messageTemplate.CloneTree(parent);
        var row = parent[parent.childCount - 1];
        if (index >= 0)
        {
            row.RemoveFromHierarchy();
            parent.Insert(index, row);
        }
        if (!item.IsLook)
        {
            row.Q<Label>(MessageName).text = item.Text;
            return;
        }
        var texture = Decode(item.Jpeg);
        if (texture != null)
            textures.Add(texture);
        row.userData = new LookState { Jpeg = item.Jpeg, Texture = texture };
        var image = row.Q<Image>(LookImageName);
        image.image = texture;
        image.scaleMode = ScaleMode.ScaleAndCrop;
        row.Q<Label>(LookCaptionName).text = item.Caption;
        row.RegisterCallback<ClickEvent>(_ => ShowPreview(item));
        hints?.Watch(row);
    }

    void RemoveRow(VisualElement parent, int index)
    {
        var row = parent[index];
        row.RemoveFromHierarchy();
        if (row.userData is LookState state && state.Texture != null)
        {
            textures.Remove(state.Texture);
            UnityEngine.Object.Destroy(state.Texture);
        }
    }

    // A thumbnail from the JPEG of a look; null if the bytes are not an image.
    static Texture2D Decode(byte[] jpeg)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (texture.LoadImage(jpeg))
            return texture;
        UnityEngine.Object.Destroy(texture);
        return null;
    }

    /// <summary>Scrolls the log to its end as far as it is laid out; it is laid out again, and scrolled again, in the panel's next update.</summary>
    public void ScrollToEnd()
    {
        if (log != null)
            log.verticalScroller.value = log.verticalScroller.highValue;
    }

    /// <summary>Gives the input field the keyboard focus.</summary>
    public void FocusInput() => input?.Focus();

    /// <summary>Whether the input field has the keyboard focus, for the tests.</summary>
    public bool InputFocused => input?.panel?.focusController?.focusedElement is VisualElement focused && (focused == input || input.Contains(focused));

    // The placeholder is italic and grey; typed text is not.
    void ShowEmpty() => input?.EnableInClassList("input--empty", string.IsNullOrEmpty(input.value));
}
