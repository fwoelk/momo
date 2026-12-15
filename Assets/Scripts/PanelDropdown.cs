using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A dropdown of the settings window's panel (#278): the button "Dropdown" at the right of a section shows the option picked, and opens the floating card
/// "<c>&lt;section&gt;Options/Card</c>" of all options, the picked one a highlighted pill, over the whole window. A click on an option
/// calls <c>onPick</c> with its index and closes the card; it does not pick it (<see cref="Show"/> does). A click beside the card closes
/// it. The options are rows from a template, named after their option, and are made again only when the options change.
/// </summary>
public class PanelDropdown
{
    /// <summary>The suffix of the name of a dropdown's floating card, after its section's name.</summary>
    public const string OptionsSuffix = "Options";
    /// <summary>The paths the code looks up in a section and in its floating card.</summary>
    public static readonly string[] SectionPaths = { "Dropdown", "Dropdown/Sizer", "Dropdown/Value" };
    public static readonly string[] OptionsPaths = { "Shadow", "Card" };
    /// <summary>The name of the label of an option in its template.</summary>
    public const string LabelName = "Label";
    const string OpenClass = "options--open", SelectedClass = "option--selected";
    const float Below = 6, Floor = 8, ShadowOffset = 3;   // the card below the dropdown, above the window's lower edge; its shadow below it
    const float InputColumn = 44;   // the fixed icon column and the gap after it, in the options and in the chip

    readonly VisualElement dropdown, sizer, options, shadow, card;
    readonly VisualElement chipInputs;   // the icon column of the chip; null for a dropdown without inputs
    readonly Label value;
    readonly VisualTreeAsset optionTemplate;
    readonly Action<int> onPick;
    readonly Action<VisualElement> watchHints;
    string[] shown;
    ModelInputs[] shownDeclaredInputs;

    /// <summary>
    /// The dropdown of <paramref name="section"/>, whose floating card is <paramref name="optionsCard"/>; each option a
    /// <paramref name="optionTemplate"/>. With <paramref name="inputs"/>, its model options and its chip show the inputs a model
    /// declares in a fixed column left of the name; <paramref name="watchHints"/> gets each option made, for the hints of its icons.
    /// </summary>
    public PanelDropdown(VisualElement section, VisualElement optionsCard, VisualTreeAsset optionTemplate, Action<int> onPick,
        bool inputs = false, Action<VisualElement> watchHints = null)
    {
        this.optionTemplate = optionTemplate;
        this.onPick = onPick;
        this.watchHints = watchHints;
        dropdown = SettingsWindowView.FindIn(section, "Dropdown");
        sizer = SettingsWindowView.FindIn(dropdown, "Sizer");
        value = (Label)SettingsWindowView.FindIn(dropdown, "Value");
        chipInputs = inputs ? SettingsWindowView.FindIn(dropdown, "Inputs") : null;
        options = optionsCard;
        shadow = SettingsWindowView.FindIn(options, "Shadow");
        card = SettingsWindowView.FindIn(options, "Card");
        SettingsWindowView.OnClick(dropdown, Open);
        // A click beside the card, on the blocker, closes it; one on the card's own padding does not.
        options.RegisterCallback<ClickEvent>(e =>
        {
            if (e.target == options)
                Close();
        });
        card.RegisterCallback<GeometryChangedEvent>(_ => Place());
    }

    /// <summary>Whether the floating card is open.</summary>
    public bool IsOpen => options.ClassListContains(OpenClass);

    /// <summary>
    /// Shows <paramref name="items"/>, made again if they or <paramref name="inputs"/> changed, with <paramref name="selected"/> picked
    /// (-1 for none), clickable or dimmed; <paramref name="inputs"/> is the declared inputs of each item for a dropdown with icons.
    /// </summary>
    public void Show(IReadOnlyList<string> items, int selected, bool interactable, IReadOnlyList<ModelInputs> inputs = null)
    {
        var declaredInputs = chipInputs != null ? inputs : null;
        if (shown == null || !shown.SequenceEqual(items) || !InputsEqual(shownDeclaredInputs, declaredInputs))
            Build(items, declaredInputs);
        for (var i = 0; i < card.childCount; i++)
            card[i].EnableInClassList(SelectedClass, i == selected);
        var text = selected >= 0 && selected < shown.Length ? shown[selected] : "–";
        if (value.text != text)
            value.text = text;
        ShowInputs(chipInputs, selected >= 0 && declaredInputs != null && selected < declaredInputs.Count ? declaredInputs[selected] : ModelInputs.None);
        dropdown.EnableInClassList(SettingsWindowView.DisabledClass, !interactable);
        options.EnableInClassList(SettingsWindowView.DisabledClass, !interactable);
    }

    static bool InputsEqual(IReadOnlyList<ModelInputs> a, IReadOnlyList<ModelInputs> b) =>
        a == null ? b == null : b != null && a.SequenceEqual(b);

    void Build(IReadOnlyList<string> items, IReadOnlyList<ModelInputs> declaredInputs)
    {
        shown = items.ToArray();
        shownDeclaredInputs = declaredInputs?.ToArray();
        card.Clear();
        sizer.Clear();
        for (var i = 0; i < shown.Length; i++)
        {
            var index = i;
            var option = optionTemplate.Instantiate().Q(className: "option");
            option.name = shown[i];
            option.Q<Label>(LabelName).text = shown[i];
            var iconColumn = SettingsWindowView.FindIn(option, "Inputs");
            if (shownDeclaredInputs == null)
            {
                if (iconColumn != null)
                    iconColumn.RemoveFromHierarchy();
            }
            else
            {
                option.AddToClassList("option--inputs");
                ShowInputs(iconColumn, i < declaredInputs.Count ? declaredInputs[i] : ModelInputs.None);
                watchHints?.Invoke(option);
            }
            card.Add(option);
            SettingsWindowView.OnClick(option, () =>
            {
                Close();
                onPick(index);
            });
            // The button is as wide as its widest option; with icons, its column too.
            var sizerLabel = new Label(shown[i]) { pickingMode = PickingMode.Ignore };
            if (shownDeclaredInputs != null)
                sizerLabel.style.marginLeft = InputColumn;
            sizer.Add(sizerLabel);
        }
    }

    // Shows the icons of the inputs a model declares; the column keeps its width so that text-only names still line up.
    static void ShowInputs(VisualElement column, ModelInputs inputs)
    {
        if (column == null)
            return;
        ShowIcon(SettingsWindowView.FindIn(column, "Image"), (inputs & ModelInputs.Image) != 0);
        ShowIcon(SettingsWindowView.FindIn(column, "Video"), (inputs & ModelInputs.Video) != 0);
    }

    static void ShowIcon(VisualElement icon, bool shown) =>
        icon.style.visibility = shown ? Visibility.Visible : Visibility.Hidden;

    void Open()
    {
        options.AddToClassList(OpenClass);
        options.BringToFront();
        Place();
    }

    void Close() => options.RemoveFromClassList(OpenClass);

    // Puts the card just below the button, its right edge with the button's, and keeps it inside the window; the shadow 3 below it.
    void Place()
    {
        if (!IsOpen || float.IsNaN(options.layout.height))
            return;
        var button = dropdown.parent.ChangeCoordinatesTo(options, dropdown.layout);
        // The card's size is known once it is laid out, after the first open; until then it hangs below the button.
        var sized = !float.IsNaN(card.layout.height) && card.layout.height > 0;
        var top = sized ? Mathf.Min(button.yMax + Below, options.layout.height - Floor - card.layout.height) : button.yMax + Below;
        var right = options.layout.width - button.xMax;
        card.style.top = top;
        card.style.right = right;
        if (!sized)
            return;
        var height = card.layout.height;
        shadow.style.top = top + ShadowOffset;
        shadow.style.right = right;
        shadow.style.width = card.layout.width;
        shadow.style.height = height;
    }
}
