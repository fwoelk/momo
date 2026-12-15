using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A rename in UI Builder must fail a test, not the headset (#275): every element name that the code of a window looks up exists in
/// the UXML of its prefab.
/// </summary>
public class UiToolkitElementNamesTests
{
    // The prefab (in Resources) of each window, with the names its view looks up.
    static readonly (string prefab, string[] names)[] Windows =
    {
        ("StatusWindow", StatusWindowView.ElementNames),
        ("StatusTitleBar", TitleBarView.ElementNames),
        ("ChatWindow", ChatWindowView.ElementNames),
        ("SettingsWindow", SettingsWindowView.ElementNames),
        ("HandleLook", new[] { "Dot", "Bar" }),
        ("WorkspaceItem", WorkspaceItemView.TextElementNames),
        ("ItemTitleBar", TitleBarView.ItemElementNames),
    };

    // The windows with elements that take the pointer; the handle's look takes none, nor does a text item's window but to scroll (#283).
    static readonly (string prefab, string[] names)[] WindowsWithHints = Windows.Where(w => w.prefab is not ("HandleLook" or "WorkspaceItem")).ToArray();

    [Test]
    public void EveryElementNameTheCodeLooksUp_ExistsInTheUxmlOfTheWindow([ValueSource(nameof(Windows))] (string prefab, string[] names) window)
    {
        var prefab = Resources.Load<GameObject>(window.prefab);
        Assert.That(prefab, Is.Not.Null, window.prefab);
        var tree = prefab.GetComponentInChildren<UIDocument>().visualTreeAsset;
        Assert.That(tree, Is.Not.Null, window.prefab + " has a UXML");
        var root = tree.Instantiate();

        // A name inside a section is a path of names (the settings window, #278).
        foreach (var name in window.names)
            Assert.That(SettingsWindowView.FindIn(root, name), Is.Not.Null, window.prefab + ": " + name);
    }

    // A website item's window is a template of its own (#283), which its view swaps in: its names, and the hints of Back, Forward and Reload.
    [Test]
    public void TheWebsiteItemTemplate_HasItsElements_AndTheirHints()
    {
        var tree = Resources.Load<GameObject>("WorkspaceItem").GetComponentInChildren<WorkspaceItemView>().WebsiteTree;
        Assert.That(tree, Is.Not.Null);
        var root = tree.Instantiate();

        foreach (var name in WorkspaceItemView.WebsiteElementNames)
            Assert.That(root.Q(name), Is.Not.Null, name);
        var pickable = root.Query<VisualElement>().Where(e => e.pickingMode == PickingMode.Position && !string.IsNullOrEmpty(e.name)).ToList();
        Assert.That(pickable.Select(e => e.name), Is.EquivalentTo(new[] { WorkspaceItemView.BackName, WorkspaceItemView.ForwardName, WorkspaceItemView.ReloadName }));
        foreach (var element in pickable)
            Assert.That(element.tooltip, Is.Not.Empty, element.name);
    }

    // The chat window fills its log with a template per message (#277), whose label the code looks up by name.
    [Test]
    public void TheMessageTemplateOfTheChatWindow_HasItsLabel()
    {
        var template = Resources.Load<GameObject>("ChatWindow").GetComponentInChildren<ChatWindowView>().MessageTemplate;
        Assert.That(template, Is.Not.Null);

        Assert.That(template.Instantiate().Q<Label>(ChatWindowView.MessageName), Is.Not.Null);
    }

    // A look is its own row template (#296): the thumbnail, the caption and the hint that a click enlarges it.
    [Test]
    public void TheLookTemplateOfTheChatWindow_HasItsThumbnailAndCaption()
    {
        var template = Resources.Load<GameObject>("ChatWindow").GetComponentInChildren<ChatWindowView>().LookTemplate;
        Assert.That(template, Is.Not.Null);
        var root = template.Instantiate();

        foreach (var name in new[] { ChatWindowView.LookImageName, ChatWindowView.LookCaptionRowName, ChatWindowView.LookIconName, ChatWindowView.LookCaptionName })
            Assert.That(root.Q(name), Is.Not.Null, name);
        Assert.That(root.Q(ChatWindowView.LookName).tooltip, Is.Not.Empty);
    }

    // The hint of an element is its tooltip in the UXML (UI Builder shows it, the code reads it): every element that takes the
    // pointer in the UXML of a window has one, or lies in one that has (a slider in its row, #279: the row's hint stays shown while the
    // pointer is over the slider) (docs/agents/ui-toolkit.md).
    [Test]
    public void EveryElementThatTakesThePointer_HasATooltip([ValueSource(nameof(WindowsWithHints))] (string prefab, string[] names) window)
    {
        var root = Resources.Load<GameObject>(window.prefab).GetComponentInChildren<UIDocument>().visualTreeAsset.Instantiate();

        // A scroll view and a text field take the pointer to scroll and to type, not for a hint; nor do the elements they are built of
        // (#277), named "unity-…". What lies in a scroll view's content does (the General tab, #278). The blocker behind a dropdown's
        // card and the card take the pointer to close the card and to keep it open; its options are not hinted.
        var pickable = root.Query<VisualElement>().Where(e => e.pickingMode == PickingMode.Position && !string.IsNullOrEmpty(e.name)
            && !(e is ScrollView || e is TextField || e is Scroller || e.name.StartsWith("unity-") || e.GetFirstAncestorOfType<Scroller>() != null
                || e.GetFirstAncestorOfType<TextField>() != null || e.ClassListContains("options") || e.ClassListContains("options__card"))).ToList();
        Assert.That(pickable, Is.Not.Empty, window.prefab + " has elements that take the pointer");
        foreach (var element in pickable)
            Assert.That(HintOf(element), Is.Not.Empty, window.prefab + ": " + element.name);
        // A text field takes the pointer to type; the settings window's name field has a hint too (#278).
        if (window.prefab == "SettingsWindow")
        {
            Assert.That(SettingsWindowView.FindIn(root, "Introduce/Row/Name").tooltip, Is.Not.Empty, "the name field");
            Assert.That(SettingsWindowView.FindIn(root, "Tts/" + TtsTab.DefinitionName).tooltip, Is.Not.Empty, "the speaking style field");
        }
    }

    // The tooltip of the element, or of the nearest element it lies in that has one.
    static string HintOf(VisualElement element)
    {
        for (var e = element; e != null; e = e.parent)
            if (!string.IsNullOrEmpty(e.tooltip))
                return e.tooltip;
        return null;
    }

    // A hint below an element near the lower edge may reach out of the panel. The panel must pivot on its own size, not on the box of
    // all it draws: else the hint enlarges that box, moves the pivot, and the window hops while the hint is shown.
    [Test]
    public void EveryWindowWithHints_PivotsOnItsLayoutSize([ValueSource(nameof(WindowsWithHints))] (string prefab, string[] names) window)
    {
        var document = Resources.Load<GameObject>(window.prefab).GetComponentInChildren<UIDocument>();

        Assert.That(document.pivotReferenceSize, Is.EqualTo(PivotReferenceSize.Layout), window.prefab);
    }

    // The hint of a state is the text of a hidden label "element.state" (PanelHint): an empty one would show an empty hint box.
    [Test]
    public void EveryHintVariant_HasText([ValueSource(nameof(WindowsWithHints))] (string prefab, string[] names) window)
    {
        var root = Resources.Load<GameObject>(window.prefab).GetComponentInChildren<UIDocument>().visualTreeAsset.Instantiate();

        var variants = root.Query<Label>(className: PanelHint.VariantClass).ToList();
        foreach (var variant in variants)
            Assert.That(variant.text, Is.Not.Empty, window.prefab + ": " + variant.name);
        Assert.That(variants.Count > 0 || window.prefab is "StatusTitleBar" or "SettingsWindow", Is.True, window.prefab + " has hint variants");
    }

    // The settings window draws the options of its dropdowns, the stored users and the question before deleting one from templates (#278);
    // the code looks up their elements by name, and their buttons have hints.
    [Test]
    public void TheTemplatesOfTheSettingsWindow_HaveTheirElements_AndTheirButtonsHints()
    {
        var view = Resources.Load<GameObject>("SettingsWindow").GetComponentInChildren<SettingsWindowView>();
        var option = view.OptionTemplate.Instantiate();
        var user = view.UserTemplate.Instantiate();
        var question = view.QuestionTemplate.Instantiate();

        Assert.That(option.Q(className: "option")?.Q<Label>(PanelDropdown.LabelName), Is.Not.Null);
        Assert.That(user.Q(className: "row"), Is.Not.Null);
        foreach (var name in new[] { "Name", "Count" })
            Assert.That(user.Q<Label>(name), Is.Not.Null, name);
        Assert.That(question.Q(className: "question")?.Q<Label>("Text"), Is.Not.Null);
        foreach (var button in new[] { user.Q(SpeakerTab.DeleteLabel), question.Q(SpeakerTab.YesLabel), question.Q(SpeakerTab.NoLabel) })
        {
            Assert.That(button, Is.Not.Null);
            Assert.That(button.tooltip, Is.Not.Empty, button.name);
        }
    }
}
