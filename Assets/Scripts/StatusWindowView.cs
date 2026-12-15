using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The panel of the <see cref="StatusWindow"/> (#276, #275): its surface with the buttons (gear, mic with its level, chat), the status
/// line, the five component icons with the queue marker in front of each component but the first, and the hint, in UI Toolkit
/// (<c>Assets/UI/StatusWindow.uxml</c>, prefab <c>StatusWindow</c>). It finds its elements by name and draws what
/// <see cref="StatusWindow"/> tells it; it knows nothing of the pipeline. The hints are the tooltips in the UXML (<see cref="PanelHint"/>).
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class StatusWindowView : MonoBehaviour
{
    /// <summary>The width of the window, which is the surface, in panel pixels.</summary>
    public const float WindowWidth = 240;
    /// <summary>The width of the panel: wider than the window, so that the hint box (300 wide) fits.</summary>
    public const float PanelWidth = 320;
    /// <summary>The room below the window in the panel for the hint of a component icon: five lines of the longest hint.</summary>
    public const float HintRoom = 100;
    /// <summary>The height above the status line: 6 padding, the 30 button row and a 6 gap.</summary>
    public const float Top = 42;
    /// <summary>The height below the status line: an 8 gap, the two icon rows and an 8 padding.</summary>
    public const float Bottom = 64;
    /// <summary>The left edge of the status line and the icon row.</summary>
    public const float TextInset = 14;
    /// <summary>The left edge of the status line while the camera icon stands in front of it (#295).</summary>
    public const float LookInset = 36;

    public const string SurfaceName = "Surface", StatusName = "Status", ProbeName = "StatusProbe", GearName = "Gear", MicName = "Mic", ChatName = "Chat",
        CrossName = "Cross", LevelName = "Level", FillName = "Fill", LookName = "LookIcon";

    /// <summary>The name of the icon element of a component.</summary>
    public static string IconName(PipelineComponent component) => component.ToString();
    /// <summary>The name of the queue marker in front of a component, after the queue: the stt, analysis, message or TTS queue.</summary>
    public static string QueueName(PipelineComponent component) => component switch
    {
        PipelineComponent.SpeechToText => "SttQueue",
        PipelineComponent.VoiceAnalysis => "AnalysisQueue",
        PipelineComponent.Agent => "MessageQueue",
        PipelineComponent.Tts => "TtsQueue",
        _ => throw new ArgumentOutOfRangeException(nameof(component), component, "The VAD has no queue in front of it."),
    };
    /// <summary>The name of the number badge on the queue marker in front of a component.</summary>
    public static string QueueCountName(PipelineComponent component) => QueueName(component) + "Count";

    /// <summary>The states of an element whose hint changes with them: the hint of each is a hidden label of the element in the UXML.</summary>
    public static readonly (string element, string[] states)[] HintStates =
    {
        (GearName, new[] { "open" }),
        (MicName, new[] { "muted", "text", "none", "locked" }),
        (ChatName, new[] { "open" }),
        (IconName(PipelineComponent.Agent), new[] { "thinking", "lookingup", "remembering", "looking" }),
    };

    /// <summary>Every element name the code looks up; each must exist in the UXML (checked by a test).</summary>
    public static string[] ElementNames
    {
        get
        {
            var names = new List<string> { SurfaceName, StatusName, ProbeName, GearName, MicName, ChatName, CrossName, LevelName, FillName, LookName, PanelHint.HintName };
            foreach (PipelineComponent component in Enum.GetValues(typeof(PipelineComponent)))
            {
                names.Add(IconName(component));
                if (component != PipelineComponent.Vad)
                {
                    names.Add(QueueName(component));
                    names.Add(QueueCountName(component));
                }
            }
            foreach (var (element, states) in HintStates)
                foreach (var state in states)
                    names.Add(element + "." + state);
            return names.ToArray();
        }
    }

    VisualElement root;
    VisualElement surface;
    VisualElement look;   // the red camera in the status line while Momo looks (#295)
    Label status, probe;   // the probe measures text: measuring on the visible label left the measured "A" on it
    PanelHint hints;
    readonly VisualElement[] icons = new VisualElement[Enum.GetValues(typeof(PipelineComponent)).Length];
    readonly Label[] queues = new Label[Enum.GetValues(typeof(PipelineComponent)).Length];
    readonly Label[] counts = new Label[Enum.GetValues(typeof(PipelineComponent)).Length];
    float windowHeight = 106;

    /// <summary>The root element of the loaded UXML; null until <see cref="Ready"/>.</summary>
    public VisualElement Root => root;

    /// <summary>The element named <paramref name="name"/>, or null.</summary>
    public VisualElement Find(string name) => root?.Q(name);

    /// <summary>The rectangle of the element named <paramref name="name"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect Bounds(string name) => PanelHint.BoundsIn(root, root.Q(name));

    /// <summary>True once the UXML is loaded and the elements are found.</summary>
    public bool Ready => root != null;

    /// <summary>The gear, mic or chat button was clicked.</summary>
    public event Action GearClicked, MicClicked, ChatClicked;

    /// <summary>The state of an element, by its name, for its hint; null for the usual one.</summary>
    public Func<string, string> HintState;

    /// <summary>The hint shown now; null while none is.</summary>
    public string Hint => hints?.Text;

    // The document builds its tree while it enables, in no fixed order against this component: bind on the first frame it is there.
    void Update()
    {
        if (root == null)
            Bind(GetComponent<UIDocument>().rootVisualElement);
    }

    void Bind(VisualElement rootElement)
    {
        if (rootElement?.Q(StatusName) == null)
            return;
        root = rootElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        surface = root.Q(SurfaceName);
        look = root.Q(LookName);
        status = root.Q<Label>(StatusName);
        probe = root.Q<Label>(ProbeName);
        status.style.left = TextInset;
        status.style.top = Top;
        status.style.bottom = Bottom;
        foreach (PipelineComponent component in Enum.GetValues(typeof(PipelineComponent)))
        {
            var i = (int)component;
            icons[i] = root.Q(IconName(component));
            if (component == PipelineComponent.Vad) continue;
            queues[i] = root.Q<Label>(QueueName(component));
            counts[i] = root.Q<Label>(QueueCountName(component));
        }
        // A click works while the button is interactable; a disabled button still shows its hint.
        PanelWiring.OnClick(root, GearName, () => Interactable(GearName), () => GearClicked?.Invoke());
        PanelWiring.OnClick(root, MicName, () => Interactable(MicName), () => MicClicked?.Invoke());
        PanelWiring.OnClick(root, ChatName, () => Interactable(ChatName), () => ChatClicked?.Invoke());
        hints = new PanelHint(root, surface) { StateOf = element => HintState?.Invoke(element.name) };
        Resize(windowHeight);
    }

    /// <summary>Whether the button <paramref name="name"/> takes clicks.</summary>
    public bool Interactable(string name) => !root.Q(name).ClassListContains("button--disabled");

    /// <summary>Lets the button <paramref name="name"/> take clicks, or not (it is dimmed).</summary>
    public void SetInteractable(string name, bool interactable) => root.Q(name).EnableInClassList("button--disabled", !interactable);

    /// <summary>The height of the window (the surface) in panel pixels, as last set by <see cref="Resize"/>.</summary>
    public float WindowHeight => windowHeight;

    /// <summary>Sets the height of the window; its lower edge stays where it is, and the panel keeps the room for the hint below it.</summary>
    public void Resize(float height)
    {
        windowHeight = height;
        GetComponent<UIDocument>().worldSpaceSize = new Vector2(PanelWidth, height + HintRoom);
        if (surface != null)
            surface.style.height = height;
    }

    /// <summary>The world position of a point of the panel, in panel pixels from its upper left corner.</summary>
    public Vector3 WorldPoint(Vector2 pixel) => PanelPixels.WorldPoint(GetComponent<UIDocument>(), pixel);

    /// <summary>Tints the mic icon, and crosses it out while <paramref name="muted"/>.</summary>
    public void ShowMic(bool muted, Color tint)
    {
        root.Q("MicIcon").style.unityBackgroundImageTintColor = tint;
        root.Q(CrossName).EnableInClassList("shown", muted);
    }

    /// <summary>Shows the level bar of the mic button, filled to <paramref name="fraction"/> of its width, in <paramref name="color"/>.</summary>
    public void ShowLevel(bool visible, float fraction, Color color)
    {
        root.Q(LevelName).EnableInClassList("hidden", !visible);
        var fill = root.Q(FillName);
        fill.style.width = Length.Percent(fraction * 100);
        fill.style.backgroundColor = color;
    }

    /// <summary>Tints the icon of <paramref name="component"/>, and, if given, shows <paramref name="texture"/> on it.</summary>
    public void ShowComponent(PipelineComponent component, Color tint, Texture2D texture = null)
    {
        var icon = icons[(int)component];
        if (icon == null)
            return;
        icon.style.unityBackgroundImageTintColor = tint;
        if (texture != null)
            icon.style.backgroundImage = Background.FromTexture2D(texture);
    }

    /// <summary>Tints the queue marker in front of <paramref name="component"/> and shows the number of entries that wait; no badge for 0.</summary>
    public void ShowQueue(PipelineComponent component, int waiting, Color tint)
    {
        var queue = queues[(int)component];
        if (queue == null)
            return;
        queue.style.color = tint;
        var count = counts[(int)component];
        count.EnableInClassList("badge--shown", waiting > 0);
        count.text = waiting > 0 ? waiting.ToString() : "";
    }

    /// <summary>
    /// Shows the red camera in the status line while Momo looks (#295), centred on <paramref name="lineHeight"/>; the status line starts
    /// to the right of it. It shows the camera alone when hidden.
    /// </summary>
    public void ShowLook(bool shown, float lineHeight)
    {
        if (look == null || status == null)
            return;
        look.EnableInClassList("shown", shown);
        look.style.left = TextInset;
        look.style.top = Top + (lineHeight - 16) / 2;
        status.style.left = shown ? LookInset : TextInset;
    }

    /// <summary>Shows the status line in <paramref name="color"/>.</summary>
    public void ShowStatus(string text, Color color)
    {
        if (status == null)
            return;
        status.text = text;
        status.style.color = color;
    }

    /// <summary>
    /// The height of <paramref name="text"/> on the status line, wrapped at <paramref name="width"/>, in panel pixels; 0 while the
    /// UXML is not loaded.
    /// </summary>
    public float TextHeight(string text, float width)
    {
        return probe == null ? 0 : probe.MeasureTextSize(text, width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y;
    }
}
