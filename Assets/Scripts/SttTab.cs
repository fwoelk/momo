using System;
using UnityEngine.UIElements;

/// <summary>
/// The STT tab of the <see cref="SettingsWindow"/> (#361, #360): the Language card, a dropdown with Auto first, and the Detected card,
/// the language Whisper detected for the last utterance, or a dash while a fixed language is chosen (<see cref="SttSettings"/>).
/// It is drawn in the panel of the settings window: its page "Stt" is in <c>SettingsWindow.uxml</c>, with the hints as tooltips; the tab
/// finds its elements by name and binds each new tree of the panel again.
/// </summary>
public class SttTab
{
    /// <summary>The names the tab looks up in the UXML: its page, the section of the dropdown, and the card of the detected language.</summary>
    public const string PageName = "Stt", LanguageSection = "SttLanguage", DetectedSection = "Detected";
    /// <summary>The sections of the page with a dropdown, whose floating cards are "&lt;section&gt;Options" in the overlay.</summary>
    public static readonly string[] DropdownSections = { LanguageSection };
    /// <summary>The other elements the tab looks up in its page.</summary>
    public static readonly string[] ElementPaths = { LanguageSection + "/Title", DetectedSection + "/Value", AutoNoticeName + "/NoticeText", HintNoticeName, HintNoticeName + "/NoticeText" };
    /// <summary>The notice that under Auto the agent replies in the spoken language (#363); shown only under Auto.</summary>
    public const string AutoNoticeName = "AutoNotice";
    /// <summary>The notice that a detected language has no voice (#362); shown while there is such a hint.</summary>
    public const string HintNoticeName = "HintNotice";

    readonly SettingsWindowView view;
    readonly SttSettings settings;
    readonly Action save;

    // The elements of the tree bound now; null until one is.
    PanelDropdown languageDropdown;
    Label detected, hintText;
    VisualElement autoNotice, hintNotice;

    /// <summary>Builds the tab into the page "Stt" of <paramref name="view"/>; <paramref name="save"/>, if any, saves the settings whenever the user has chosen a language.</summary>
    public SttTab(SettingsWindowView view, SttSettings settings, Action save = null)
    {
        this.view = view;
        this.settings = settings;
        this.save = save;
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    void Bind()
    {
        var page = view.Find(PageName);
        var overlay = view.Find(SettingsWindowView.OverlayName);
        languageDropdown = new PanelDropdown(SettingsWindowView.FindIn(page, LanguageSection),
            SettingsWindowView.FindIn(overlay, LanguageSection + PanelDropdown.OptionsSuffix), view.OptionTemplate, index =>
            {
                settings.SelectLanguage(SttSettings.Languages[index]);
                save?.Invoke();
                Refresh();
            });
        detected = (Label)SettingsWindowView.FindIn(page, DetectedSection + "/Value");
        autoNotice = SettingsWindowView.FindIn(page, AutoNoticeName);
        hintNotice = SettingsWindowView.FindIn(page, HintNoticeName);
        hintText = (Label)SettingsWindowView.FindIn(page, HintNoticeName + "/NoticeText");
        Refresh();
    }

    /// <summary>Shows the choice and the detected language; call every frame while the tab is shown.</summary>
    public void Refresh()
    {
        if (languageDropdown == null)
            return;
        languageDropdown.Show(SttSettings.Languages, Math.Max(0, Array.IndexOf(SttSettings.Languages, settings.Language)), true);
        if (detected.text != settings.DetectedText)
            detected.text = settings.DetectedText;
        autoNotice.style.display = settings.Language == SttSettings.Auto ? DisplayStyle.Flex : DisplayStyle.None;
        hintNotice.style.display = settings.Hint == null ? DisplayStyle.None : DisplayStyle.Flex;
        if (settings.Hint != null && hintText.text != settings.Hint)
            hintText.text = settings.Hint;
    }
}
