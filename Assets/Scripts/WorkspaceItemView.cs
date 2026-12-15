using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The framing of a <see cref="WorkspaceItem"/> in UI Toolkit (#283): the window card, the top bar with the title and the item type, and
/// the content, from a UXML template per item type: <c>Assets/UI/TextItem.uxml</c> (a scrolling text) or <c>Assets/UI/WebsiteItem.uxml</c>
/// (Back, Forward, Reload and a hole for the page of <see cref="WebContentView"/>), on the child "Frame" of the prefab
/// <c>WorkspaceItem</c>. It finds its elements by name and shows what the item tells it, also before its tree is there; the item's
/// content itself (the page of a website item) is not part of it. The hints are the tooltips in the UXML (<see cref="PanelHint"/>).
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class WorkspaceItemView : MonoBehaviour
{
    public const string PanelName = "Panel", TitleName = "Title", TypeName = "Type", ContentName = "Content", BodyName = "Body",
        MarkdownName = "Markdown", BackName = "Back", ForwardName = "Forward", ReloadName = "Reload", PageHintName = "PageHint", NoticeName = "Notice";
    public const string FrameClass = "frame", TopBarClass = "top-bar", NavDisabledClass = "nav--disabled";

    /// <summary>Every element name the code looks up in the text item's UXML; each must exist there (checked by a test).</summary>
    public static readonly string[] TextElementNames = { PanelName, TitleName, TypeName, ContentName, BodyName, NoticeName, PanelHint.HintName };
    /// <summary>Every element name the code looks up in the website item's UXML; each must exist there (checked by a test).</summary>
    public static readonly string[] WebsiteElementNames = { PanelName, TitleName, TypeName, BackName, ForwardName, ReloadName, PageHintName, PanelHint.HintName };

    [SerializeField] VisualTreeAsset websiteTree;

    VisualElement root;
    PanelHint hints;
    bool web;
    string title = "", type = "", body = "", pageHint, notice;
    bool markdown;
    readonly MarkdownNoteBody noteBody = new MarkdownNoteBody();
    readonly HashSet<string> disabledNav = new HashSet<string>();

    /// <summary>The website item's template; the document's own is the text item's.</summary>
    public VisualTreeAsset WebsiteTree => websiteTree;

    /// <summary>A pointer entered or left the panel's elements that take it, by its id.</summary>
    public event Action<int> PointerEntered, PointerLeft;

    /// <summary>An <c>https://</c> link in a rendered note was clicked, with its URL (#341); other links do nothing.</summary>
    public event Action<string> LinkClicked;

    /// <summary>Back, Forward or Reload was clicked while it was enabled.</summary>
    public event Action BackClicked, ForwardClicked, ReloadClicked;

    /// <summary>The root element of the loaded UXML; null until <see cref="Ready"/>.</summary>
    public VisualElement Root => root;

    /// <summary>True once the UXML is loaded and the elements are found.</summary>
    public bool Ready => root != null;

    /// <summary>The element named <paramref name="name"/>, or null.</summary>
    public VisualElement Find(string name) => root?.Q(name);

    /// <summary>The rectangle of the element named <paramref name="name"/> in panel pixels, from the panel's upper left corner.</summary>
    public Rect Bounds(string name) => PanelHint.BoundsIn(root, root.Q(name));

    /// <summary>The hint shown now; null while none is.</summary>
    public string Hint => hints?.Text;

    /// <summary>The size of the window, which is the panel, in panel pixels.</summary>
    public Vector2 Size => GetComponent<UIDocument>().worldSpaceSize;

    /// <summary>The world position of a point of the panel, in panel pixels from its upper left corner; the panel's pivot is its middle.</summary>
    public Vector3 WorldPoint(Vector2 pixel) => PanelPixels.WorldPoint(GetComponent<UIDocument>(), pixel);

    /// <summary>Shows the website item's template instead of the text item's.</summary>
    public void UseWebsiteTree()
    {
        web = true;
        root = null;
        GetComponent<UIDocument>().visualTreeAsset = websiteTree;
        Bind();
    }

    /// <summary>Sizes the window, which is the panel, in panel pixels.</summary>
    public void SetSize(Vector2 pixels) => GetComponent<UIDocument>().worldSpaceSize = pixels;

    /// <summary>The title in the top bar (a website item's: the page address).</summary>
    public string Title
    {
        get => title;
        set { title = value ?? ""; ShowTexts(); }
    }

    /// <summary>The item type at the right of the top bar.</summary>
    public string Type
    {
        get => type;
        set { type = value ?? ""; ShowTexts(); }
    }

    /// <summary>The text of a text item; it scrolls in the content card, and keeps its scroll position as far as it can when it changes.</summary>
    public string Body
    {
        get => body;
        set { body = value ?? ""; ShowTexts(); }
    }

    /// <summary>Sets the text of a text item; a Markdown note (#332) shows as formatted blocks (<see cref="MarkdownRenderer"/>), and as raw text when building them fails.</summary>
    public void SetBody(string text, bool asMarkdown)
    {
        body = text ?? "";
        markdown = asMarkdown;
        ShowTexts();
    }

    /// <summary>Raised when the user clicks a task item of a markdown note (#342): its index among the note's task items, the state the click asks for, and its box.</summary>
    public event Action<int, bool, VisualElement> TaskClicked;

    /// <summary>The box of the <paramref name="index"/>th task item of the note that is shown now, or null (#342).</summary>
    public VisualElement TaskBox(int index) => noteBody.Shown?.Query(className: MarkdownRenderer.TaskClass).ToList().ElementAtOrDefault(index);

    /// <summary>The line at the foot of the window that tells the user what went wrong with a click (#342); null hides it.</summary>
    public string Notice
    {
        get => notice;
        set { notice = value; ShowTexts(); }
    }

    /// <summary>The hint that covers the page of a website item; null hides it.</summary>
    public string PageHint
    {
        get => pageHint;
        set { pageHint = value; ShowTexts(); }
    }

    /// <summary>Whether Back, Forward or Reload (<paramref name="name"/>) takes clicks; a disabled one has a dimmed icon.</summary>
    public bool NavEnabled(string name) => !disabledNav.Contains(name);

    /// <summary>Lets Back, Forward or Reload (<paramref name="name"/>) take clicks, or dims it.</summary>
    public void SetNavEnabled(string name, bool enabled)
    {
        if (enabled)
            disabledNav.Remove(name);
        else
            disabledNav.Add(name);
        root?.Q(name)?.EnableInClassList(NavDisabledClass, !enabled);
    }

    // The document builds its tree while it enables, in no fixed order against this component: bind on the first frame the tree is there.
    void Update() => Bind();

    void OnDisable()
    {
        root = null;
        hints = null;
    }

    /// <summary>Binds the elements of the panel's tree, if it is new; the item calls it at once, so a new item shows its content without waiting a frame.</summary>
    public void Bind()
    {
        var rootElement = GetComponent<UIDocument>().rootVisualElement;
        if (rootElement == null || rootElement == root || rootElement.Q(TitleName) == null || (rootElement.Q(BackName) != null) != web)
            return;
        root = rootElement;
        root.style.unityFontDefinition = PanelFont.Regular;
        foreach (var area in root.Query(className: FrameClass).ToList())
            Track(area);
        foreach (var area in root.Query(className: TopBarClass).ToList())
            Track(area);
        if (root.Q(ContentName) is VisualElement content)
            Track(content);
        if (web)
        {
            // A click works while the button is enabled; a disabled button still shows its hint.
            PanelWiring.OnClick(root, BackName, () => NavEnabled(BackName), () => BackClicked?.Invoke());
            PanelWiring.OnClick(root, ForwardName, () => NavEnabled(ForwardName), () => ForwardClicked?.Invoke());
            PanelWiring.OnClick(root, ReloadName, () => NavEnabled(ReloadName), () => ReloadClicked?.Invoke());
            foreach (var name in disabledNav)
                root.Q(name)?.AddToClassList(NavDisabledClass);
        }
        hints = new PanelHint(root, root.Q(PanelName));
        ShowTexts();
    }

    // The raw text stays in the Body label, which a rendered note hides; a note that cannot be built shows it (#332).
    void ShowBody(Label label) => noteBody.Update(label, body, markdown, built =>
    {
        MarkdownRenderer.WireLinks(built, (linkLabel, url) => hints?.Show(linkLabel, url), linkLabel => hints?.Hide(linkLabel),
            url => { if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) LinkClicked?.Invoke(url); });
        MarkdownRenderer.WireTasks(built, (index, isChecked, box) => TaskClicked?.Invoke(index, isChecked, box));
    });

    void Track(VisualElement area) => PanelWiring.TrackPointer(area, id => PointerEntered?.Invoke(id), id => PointerLeft?.Invoke(id));

    void ShowTexts()
    {
        if (root == null)
            return;
        root.Q<Label>(TitleName).text = title;
        root.Q<Label>(TypeName).text = type;
        if (root.Q<Label>(BodyName) is Label label)
            ShowBody(label);
        if (root.Q<Label>(NoticeName) is Label noticeLabel)
        {
            noticeLabel.text = notice ?? "";
            noticeLabel.style.display = notice != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
        if (root.Q<Label>(PageHintName) is Label hint)
        {
            hint.text = pageHint ?? "";
            hint.style.display = pageHint != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
