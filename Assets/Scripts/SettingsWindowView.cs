using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The panel of the <see cref="SettingsWindow"/> (#278), in UI Toolkit (<c>Assets/UI/SettingsWindow.uxml</c>, prefab <c>SettingsWindow</c>): the
/// tab headers, the page of the General tab, which <see cref="GeneralTab"/> fills, and the floating option cards of its dropdowns
/// (<see cref="PanelDropdown"/>). It finds its elements by name and draws what the window tells it; the hints are the tooltips in the UXML
/// (<see cref="PanelHint"/>). Hiding the window deactivates it, which drops the panel's tree; on reopening it binds the new tree and tells
/// <see cref="Bound"/>, so that the window and the tab show again what they showed.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class SettingsWindowView : MonoBehaviour
{
    /// <summary>The size of the window, which is the surface, in panel pixels (<see cref="UiKit.SettingsWindowSize"/>).</summary>
    public const float WindowWidth = 540, WindowHeight = 500;
    /// <summary>The room below the window in the panel for the hint of an element near its lower edge: three lines.</summary>
    public const float HintRoom = 60;

    /// <summary>The names of the elements the code looks up in the UXML.</summary>
    public const string SurfaceName = "Surface", TabsName = "Tabs", GeneralPageName = "General", OverlayName = "Overlay";
    /// <summary>The class of an element that takes no clicks now: it, or what it lies in, is dimmed (<see cref="Usable"/>).</summary>
    public const string DisabledClass = "disabled";

    /// <summary>The name of the header of a tab: "GeneralTab", "SpeakerTab", "SttTab", "TtsTab", "VadTab", "AffectTab".</summary>
    public static string TabName(SettingsWindowTab tab) => tab + "Tab";

    /// <summary>The name of the page of a tab: "General", "Speaker", "Stt", "Tts", "Vad", "Affect".</summary>
    public static string PageName(SettingsWindowTab tab) => tab.ToString();


    /// <summary>Every element name the code looks up, a path of names for one inside a section; each must exist in the UXML (checked by a test).</summary>
    public static string[] ElementNames
    {
        get
        {
            var names = new List<string> { SurfaceName, TabsName, GeneralPageName, OverlayName, PanelHint.HintName };
            names.AddRange(Enum.GetValues(typeof(SettingsWindowTab)).Cast<SettingsWindowTab>().Select(TabName));
            names.AddRange(Enum.GetValues(typeof(SettingsWindowTab)).Cast<SettingsWindowTab>().Select(PageName));
            foreach (var (page, section) in GeneralTab.DropdownSections.Select(s => (GeneralPageName, s))
                         .Concat(SttTab.DropdownSections.Select(s => (SttTab.PageName, s)))
                         .Concat(TtsTab.DropdownSections.Select(s => (TtsTab.PageName, s))))
            {
                names.AddRange(PanelDropdown.SectionPaths.Select(p => page + "/" + section + "/" + p));
                names.AddRange(PanelDropdown.OptionsPaths.Select(p => OverlayName + "/" + section + PanelDropdown.OptionsSuffix + "/" + p));
            }
            names.AddRange(GeneralTab.ModelInputPaths.Select(p => GeneralPageName + "/" + p));
            names.AddRange(SttTab.ElementPaths.Select(p => SttTab.PageName + "/" + p));
            names.AddRange(TtsTab.ElementPaths.Select(p => TtsTab.PageName + "/" + p));
            names.AddRange(VadTab.ElementPaths.Select(p => VadTab.PageName + "/" + p));
            names.AddRange(AffectTab.ElementPaths.Select(p => AffectTab.PageName + "/" + p));
            names.AddRange(SpeakerTab.ElementPaths.Select(p => SpeakerTab.PageName + "/" + p));
            names.AddRange(AffectTab.DropdownSections.Select(s => OverlayName + "/" + s.Substring(s.LastIndexOf('/') + 1) + PanelDropdown.OptionsSuffix));
            return names.ToArray();
        }
    }

    [SerializeField] VisualTreeAsset optionTemplate, userTemplate, questionTemplate;

    /// <summary>The template of an option of a dropdown (<c>DropdownOption.uxml</c>).</summary>
    public VisualTreeAsset OptionTemplate => optionTemplate;
    /// <summary>The template of a stored user in the Speaker tab (<c>StoredUser.uxml</c>).</summary>
    public VisualTreeAsset UserTemplate => userTemplate;
    /// <summary>The template of the question before a stored user is deleted (<c>DeleteQuestion.uxml</c>).</summary>
    public VisualTreeAsset QuestionTemplate => questionTemplate;

    VisualElement root;
    PanelHint hints;
    int shownTab;
    bool locked;

    /// <summary>The root element of the loaded UXML; null until <see cref="Ready"/>.</summary>
    public VisualElement Root => root;

    /// <summary>True once the UXML is loaded and the elements are found.</summary>
    public bool Ready => root != null;

    /// <summary>A new tree is bound: whoever draws into it shows again what they showed.</summary>
    public event Action Bound;

    /// <summary>The header of a tab was clicked, with the index of the tab.</summary>
    public event Action<int> TabClicked;

    /// <summary>The page of the General tab, into which <see cref="GeneralTab"/> draws its sections.</summary>
    public VisualElement GeneralPage => root?.Q<ScrollView>(GeneralPageName);

    /// <summary>The element at <paramref name="path"/>, names separated by "/", each below the one before; null if there is none.</summary>
    public VisualElement Find(string path) => FindIn(root, path);

    /// <summary>The element at <paramref name="path"/> below <paramref name="from"/>, names separated by "/", each below the one before; null if there is none.</summary>
    public static VisualElement FindIn(VisualElement from, string path)
    {
        foreach (var name in path.Split('/'))
        {
            if (from == null)
                return null;
            var parent = from;
            from = parent.Query(name).Where(e => e != parent).First();
        }
        return from;
    }

    /// <summary>The rectangle of the element at <paramref name="path"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect Bounds(string path) => PanelHint.BoundsIn(root, Find(path));

    /// <summary>The world position of a point of the panel, in panel pixels from its upper left corner; the panel's pivot is its middle.</summary>
    public Vector3 WorldPoint(Vector2 pixel) => PanelPixels.WorldPoint(GetComponent<UIDocument>(), pixel);

    /// <summary>The hint shown now; null while none is.</summary>
    public string Hint => hints?.Text;

    /// <summary>The state of an element for its hint (<see cref="PanelHint.StateOf"/>): the Affect tab's Off and paused (#281).</summary>
    public Func<VisualElement, string> HintState;

    /// <summary>Hides the hint shown, if any: its element is about to go (a row made again).</summary>
    public void HideHint() => hints?.Hide();

    /// <summary>Shows the hints of the elements in <paramref name="subtree"/>, added after the tree was bound (a row from a template).</summary>
    public void WatchHints(VisualElement subtree) => hints?.Watch(subtree);

    // The panel's size comes from here, not from the prefab: the window and the room for the hint below it.
    void Awake() => GetComponent<UIDocument>().worldSpaceSize = new Vector2(WindowWidth, WindowHeight + HintRoom);

    // The document builds a new tree each time it is enabled: bind it on the first frame it is there, if the window has not already.
    void Update() => Bind();

    void OnDisable()
    {
        root = null;
        hints = null;
    }

    /// <summary>Binds the elements of the panel's tree, if it is new, and tells <see cref="Bound"/>; the window calls it on opening, so that it shows at once.</summary>
    public void Bind()
    {
        var rootElement = GetComponent<UIDocument>().rootVisualElement;
        if (rootElement == root || rootElement?.Q(GeneralPageName) == null)
            return;
        root = rootElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        var tabs = root.Q(TabsName);
        foreach (SettingsWindowTab tab in Enum.GetValues(typeof(SettingsWindowTab)))
        {
            var index = (int)tab;
            OnClick(tabs.Q(TabName(tab)), () => TabClicked?.Invoke(index));
        }
        hints = new PanelHint(root, root.Q(SurfaceName)) { StateOf = element => HintState?.Invoke(element) };
        ShowTab(shownTab);
        SetLocked(locked);
        Bound?.Invoke();
    }

    /// <summary>Highlights the header of tab <paramref name="index"/> and shows its page only.</summary>
    public void ShowTab(int index)
    {
        shownTab = index;
        if (root == null)
            return;
        foreach (SettingsWindowTab tab in Enum.GetValues(typeof(SettingsWindowTab)))
            root.Q(TabName(tab)).EnableInClassList("tab--selected", (int)tab == index);
        foreach (SettingsWindowTab tab in Enum.GetValues(typeof(SettingsWindowTab)))
            Find(PageName(tab)).style.display = (int)tab == index ? DisplayStyle.Flex : DisplayStyle.None;
        hints?.Hide();
    }

    /// <summary>Whether the page of the General tab is shown.</summary>
    public bool GeneralPageShown => GeneralPage?.style.display != DisplayStyle.None;

    /// <summary>While <paramref name="value"/>, nothing in the window takes clicks or typing; its buttons are dimmed (the settings change, #65).</summary>
    public void SetLocked(bool value)
    {
        locked = value;
        root?.Q(SurfaceName).EnableInClassList(DisabledClass, value);
    }

    /// <summary>Whether <paramref name="element"/> takes clicks: neither it nor what it lies in is <see cref="DisabledClass"/>.</summary>
    public static bool Usable(VisualElement element)
    {
        for (var e = element; e != null; e = e.parent)
            if (e.ClassListContains(DisabledClass))
                return false;
        return true;
    }

    /// <summary>Lets <paramref name="control"/> (a slider, a field) be dragged or typed into only while what it lies in is <see cref="Usable"/>.</summary>
    public static void EnableWhileUsable(VisualElement control)
    {
        var usable = Usable(control.parent);
        if (control.enabledSelf != usable)
            control.SetEnabled(usable);
    }

    /// <summary>Calls <paramref name="action"/> on a click on <paramref name="element"/> while it is <see cref="Usable"/>; a dimmed one still shows its hint.</summary>
    public static void OnClick(VisualElement element, Action action) => element.RegisterCallback<ClickEvent>(_ =>
    {
        if (Usable(element))
            action();
    });
}
