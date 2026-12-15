using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The hint of a UI Toolkit panel (#276): a box that explains the element the pointer is over (a mouse now, a controller ray or a
/// hand in the headset), shown just below it. It shows once the pointer has been on the
/// element for 1 s, or 0.1 s while the user skims (within 0.5 s of the last hint), and hides when the pointer leaves or presses; after a
/// press the element gets no hint until the pointer enters again (#270). All windows share this timing, so at most one hint shows. The text is not in C#: it is the
/// <c>tooltip</c> of the element in the UXML, which is the hint of its usual state. Another state has its own hidden label below
/// the element (beside it, for a <see cref="Label"/>: one with children is not sized to its text), named <c>element.state</c> and of class <see cref="VariantClass"/>, whose text replaces the tooltip, or, of class
/// <see cref="PrefixClass"/> too, stands in front of it. <see cref="StateOf"/> says which state an element is in now.
/// A window shows the hint with a <see cref="Label"/> named <see cref="HintName"/> in its UXML, which the panel makes big enough.
/// </summary>
public class PanelHint
{
    /// <summary>The name of the label that shows the hint.</summary>
    public const string HintName = "Hint";
    /// <summary>The class of a hidden label that holds the hint of a state.</summary>
    public const string VariantClass = "hint-variant";
    /// <summary>The class of a variant that stands in front of the tooltip instead of replacing it.</summary>
    public const string PrefixClass = "hint-prefix";

    /// <summary>Seconds the pointer is on an element before its hint shows (#270).</summary>
    public const float Delay = 1;
    const float SkimDelay = 0.1f;   // instead, while the user skims from hint to hint
    const float SkimTime = 0.5f;   // skimming ends this long after the last hint hid

    const float Width = 300;
    const float Margin = 10;   // from the window's edges
    const float Gap = 4;   // below the element

    readonly VisualElement root;
    readonly VisualElement area;
    readonly Label label;
    VisualElement owner;   // the element whose hint is shown; null while none is

    /// <summary>The time in seconds that the delays are measured with; a test steps its own.</summary>
    internal static Func<float> Clock = () => Time.unscaledTime;

    // The timing state, shared by all windows, so that at most one hint shows in the scene.
    static PanelHint shown;   // null while no hint shows
    static PanelHint pendingIn;   // the one that shows the hint of pending, at due
    static VisualElement pending;   // null while no hint is about to show
    static float due;
    static float skimUntil;

    /// <summary>Forgets the timing state; for tests.</summary>
    internal static void Reset()
    {
        shown = null;
        pending = null;
        skimUntil = 0;
    }

    /// <summary>Shows the pending hint if its delay is over; the panel calls it every frame while one is pending.</summary>
    internal static void Tick()
    {
        if (pending == null || Clock() < due)
            return;
        var element = pending;
        pending = null;
        pendingIn.Show(element);
    }

    /// <summary>
    /// Shows hints in <paramref name="root"/>, a panel's root, for every element below it that has a tooltip, within the width of
    /// <paramref name="area"/>, its window.
    /// </summary>
    public PanelHint(VisualElement root, VisualElement area)
    {
        this.root = root;
        this.area = area;
        label = root.Q<Label>(HintName);
        Watch(root);
        root.RegisterCallback<PointerDownEvent>(_ => Press(), TrickleDown.TrickleDown);
        root.RegisterCallback<DetachFromPanelEvent>(_ => Hide());   // the window closed
    }

    /// <summary>Shows the hints of the elements with a tooltip in <paramref name="subtree"/>: the panel's tree, or a row added to it later from a template (#278).</summary>
    public void Watch(VisualElement subtree) =>
        subtree.Query<VisualElement>().Where(e => !string.IsNullOrEmpty(e.tooltip)).ForEach(element =>
        {
            element.RegisterCallback<PointerEnterEvent>(e =>
            {
                if (e.pressedButtons == 0)   // else another element is being used: a slider dragged over this one
                    Enter(element);
            });
            element.RegisterCallback<PointerLeaveEvent>(e =>
            {
                Hide(element);
                // The pointer may still be on an element around this one (a row around its button), which gets no new enter event; if
                // it left that too, the leave event of that one follows.
                var outer = element.parent;
                while (outer != null && string.IsNullOrEmpty(outer.tooltip))
                    outer = outer.parent;
                if (outer != null && e.pressedButtons == 0)
                    Enter(outer);
            });
        });

    void Enter(VisualElement element)
    {
        pendingIn = this;
        pending = element;
        due = Clock() + (shown != null || Clock() < skimUntil ? SkimDelay : Delay);
        root.schedule.Execute(Tick).Every(0).Until(() => pending == null);
    }

    // Something is used: no hint shows until the pointer enters an element again, and that one takes the full delay.
    static void Press()
    {
        pending = null;
        shown?.Hide();
        skimUntil = 0;
    }

    /// <summary>The rectangle of <paramref name="element"/> in the pixels of <paramref name="root"/>, from its upper left corner (<c>worldBound</c> of a world-space panel is in meters).</summary>
    public static Rect BoundsIn(VisualElement root, VisualElement element) => element.parent.ChangeCoordinatesTo(root, element.layout);

    /// <summary>The state an element is in now, or null or empty for the usual one; asked for each time a hint shows.</summary>
    public Func<VisualElement, string> StateOf;

    /// <summary>The hint shown now; null while none is.</summary>
    public string Text => owner != null ? label.text : null;

    /// <summary>The hint of <paramref name="element"/> in <paramref name="state"/>: the text of its variant label, else its tooltip.</summary>
    public string Hint(VisualElement element, string state)
    {
        if (!string.IsNullOrEmpty(state) && (element.parent ?? element).Q<Label>(element.name + "." + state) is { } variant)
            return variant.ClassListContains(PrefixClass) ? variant.text + " " + element.tooltip : variant.text;
        return element.tooltip;
    }

    /// <summary>Shows the hint of <paramref name="element"/> just below it, now, and hides the one of another window.</summary>
    public void Show(VisualElement element)
    {
        Show(element, Hint(element, StateOf?.Invoke(element)));
    }

    /// <summary>Shows <paramref name="text"/> as the hint just below <paramref name="element"/>, now; the URL of a link in a note (#336).</summary>
    public void Show(VisualElement element, string text)
    {
        if (shown != this)
            shown?.Hide();
        shown = this;
        owner = element;
        label.text = text;
        // The element's lower edge and middle, and the window's edges, in the panel's pixels from its upper left corner.
        var bounds = BoundsIn(root, element);
        var window = BoundsIn(root, area);
        var x = window.width - 2 * Margin >= Width
            ? Mathf.Clamp(bounds.center.x - Width / 2, window.xMin + Margin, window.xMax - Margin - Width)
            : window.xMin + (window.width - Width) / 2;
        label.style.left = x;
        label.style.top = bounds.yMax + Gap;
        label.style.display = DisplayStyle.Flex;
    }

    /// <summary>Hides the hint, pending or shown, whichever element it is for: an element that is hidden gets no pointer leave event.</summary>
    public void Hide()
    {
        if (pendingIn == this)
            pending = null;
        if (owner != null)
            Hide(owner);
    }

    /// <summary>Hides the hint of <paramref name="element"/>, if it is the one pending or shown.</summary>
    public void Hide(VisualElement element)
    {
        if (element == pending)
            pending = null;
        if (element != owner)
            return;
        owner = null;
        shown = null;
        skimUntil = Clock() + SkimTime;
        label.style.display = DisplayStyle.None;
    }
}
