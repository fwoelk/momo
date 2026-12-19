using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The TTS tab of the <see cref="SettingsWindow"/> (#156): Variant B (Grouped Character &amp; Acoustics).
/// Exposes model selection, preset voice, language, speaking style modifier, acoustics sliders (pace and temperature),
/// live style instruction dispatch status, and reset defaults button (#183, #184, #185).
/// It is drawn in the panel of the settings window (#279): its page "Tts" is in <c>SettingsWindow.uxml</c>, with the hints as tooltips;
/// the tab finds its elements by name and binds each new tree of the panel again.
/// </summary>
public class TtsTab
{
    public const string StatusReady = "● STREAMING READY";

    /// <summary>The names the tab looks up in the UXML: its page, and in it the sliders, the field and the button.</summary>
    public const string PageName = "Tts", SliderName = "Slider", DefinitionName = "Definition", ResetName = "Reset";
    /// <summary>The sections of the page with a dropdown, whose floating cards are "&lt;section&gt;Options" in the overlay.</summary>
    public static readonly string[] DropdownSections = { "TtsModel", "TtsSpeaker", "TtsLanguage" };
    /// <summary>The other elements the tab looks up in its page.</summary>
    public static readonly string[] ElementPaths =
    {
        "Speed/" + SliderName, "Speed/Value", "Temperature/" + SliderName, "Temperature/Value", "DefinitionLabel", DefinitionName,
        "DisabledNotice", "DisabledNotice/NoticeText", "TtsLanguage/Label", "VoiceSpeaks", "VoiceSpeaks/Value", "LanguageWarning", "LanguageWarning/NoticeText", "Status", "Instruction", "Excerpt", ResetName,
    };

    /// <summary>Short display names shown in the model dropdown, parallel to <see cref="TtsSettings.Models"/>.</summary>
    public static readonly string[] ModelShortNames =
    {
        "1.7B CustomVoice",
        "0.6B CustomVoice"
    };

    /// <summary>Sample emotion style instruction shown in the live preview before any TTS request has run.</summary>
    public const string DefaultInstruction = "Joyful, happy and cheerful.";
    /// <summary>Sample text excerpt shown in the live preview before any TTS request has run.</summary>
    public const string DefaultExcerpt = "Hello there! OpenClaw is ready to talk with you.";
    /// <summary>Section label above the speaking style modifier field when the active model supports it.</summary>
    public const string DefinitionLabelSupported = "SPEAKER MODULATION / PERSONA TIMBRE";
    /// <summary>Section label shown when the active model does not support a speaking style modifier.</summary>
    public const string DefinitionLabelUnsupported = "PERSONA PROMPT (UNSUPPORTED)";

    readonly SettingsWindowView view;
    readonly TtsSettings settings;
    readonly QwenTtsServerTTS tts;
    readonly Action save;

    // The elements of the tree bound now; null until one is.
    PanelDropdown modelDropdown, speakerDropdown, languageDropdown;
    Label voiceSpeaks;
    VisualElement languageWarning;
    Label definitionLabel, speedValue, temperatureValue, liveInstruction, liveExcerpt;
    TextField definitionInput;
    VisualElement disabledNotice;
    Slider speedSlider, temperatureSlider;

    bool updating;

    /// <summary>Builds the tab into the page "Tts" of <paramref name="view"/>; <paramref name="save"/>, if any, saves the settings whenever the user has set one.</summary>
    public TtsTab(SettingsWindowView view, TtsSettings settings, QwenTtsServerTTS tts = null, Action save = null)
    {
        this.view = view;
        this.settings = settings;
        this.tts = tts;
        this.save = save;
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    void Bind()
    {
        var page = view.Find(PageName);
        var overlay = view.Find(SettingsWindowView.OverlayName);
        PanelDropdown Dropdown(string section, Action<int> pick) => new PanelDropdown(SettingsWindowView.FindIn(page, section),
            SettingsWindowView.FindIn(overlay, section + PanelDropdown.OptionsSuffix), view.OptionTemplate, index =>
            {
                pick(index);
                save?.Invoke();
                Refresh();
            });
        modelDropdown = Dropdown("TtsModel", index => settings.SelectModel(TtsSettings.Models[index]));
        speakerDropdown = Dropdown("TtsSpeaker", index => settings.SelectSpeaker(settings.AvailableSpeakers[index]));
        languageDropdown = Dropdown("TtsLanguage", index => settings.SelectLanguage(TtsSettings.Choices[index]));

        definitionLabel = (Label)SettingsWindowView.FindIn(page, "DefinitionLabel");
        definitionInput = (TextField)SettingsWindowView.FindIn(page, DefinitionName);
        definitionInput.maxLength = TtsSettings.MaxSpeakingStyleModifierLength;
        definitionInput.RegisterValueChangedCallback(e =>
        {
            ShowEmpty();
            if (updating)
                return;
            settings.SetSpeakingStyleModifier(e.newValue);
            UpdateLiveDispatch();
        });
        definitionInput.RegisterCallback<FocusOutEvent>(_ => save?.Invoke());
        disabledNotice = SettingsWindowView.FindIn(page, "DisabledNotice");

        speedSlider = BindSlider(page, "Speed", TtsSettings.MinSpeed, TtsSettings.MaxSpeed, settings.SetSpeed);
        temperatureSlider = BindSlider(page, "Temperature", TtsSettings.MinTemperature, TtsSettings.MaxTemperature, settings.SetTemperature);
        speedValue = (Label)SettingsWindowView.FindIn(page, "Speed/Value");
        temperatureValue = (Label)SettingsWindowView.FindIn(page, "Temperature/Value");

        voiceSpeaks = (Label)SettingsWindowView.FindIn(page, "VoiceSpeaks/Value");
        languageWarning = SettingsWindowView.FindIn(page, "LanguageWarning");
        liveInstruction = (Label)SettingsWindowView.FindIn(page, "Instruction");
        liveExcerpt = (Label)SettingsWindowView.FindIn(page, "Excerpt");
        ((Label)SettingsWindowView.FindIn(page, "Status")).text = StatusReady;
        SettingsWindowView.OnClick(SettingsWindowView.FindIn(page, ResetName), () =>
        {
            settings.ResetDefaults();
            save?.Invoke();
            Refresh();
        });
        Refresh();
    }

    // The slider of a row from min to max: it sets the setting and shows it while dragged, and saves it when let go.
    Slider BindSlider(VisualElement page, string row, float min, float max, Action<float> set)
    {
        var slider = (Slider)SettingsWindowView.FindIn(page, row + "/" + SliderName);
        // Setting the range must not change the value: in a tab bound during a click, the change event is held back until
        // the callback is registered and would set the setting to min. So the value moves to min silently first (#420).
        slider.highValue = max;
        slider.SetValueWithoutNotify(min);
        slider.lowValue = min;
        slider.RegisterValueChangedCallback(e =>
        {
            if (updating)
                return;
            set(e.newValue);
            ShowValues();
        });
        slider.RegisterCallback<PointerUpEvent>(_ => save?.Invoke());
        return slider;
    }

    /// <summary>Updates controls and reflects current TTS status.</summary>
    public void Refresh()
    {
        if (modelDropdown == null)
            return;
        updating = true;
        try
        {
            var modelIdx = Array.IndexOf(TtsSettings.Models, settings.Model);
            modelDropdown.Show(ModelShortNames, modelIdx >= 0 ? modelIdx : 0, true);
            var available = settings.AvailableSpeakers;
            speakerDropdown.Show(available, Math.Max(0, Array.IndexOf(available, settings.Speaker)), true);
            languageDropdown.Show(TtsSettings.Choices, Math.Max(0, Array.IndexOf(TtsSettings.Choices, settings.Language)), true);
            if (voiceSpeaks.text != settings.VoiceLanguage)
                voiceSpeaks.text = settings.VoiceLanguage;
            languageWarning.style.display = settings.Language == TtsSettings.Auto ? DisplayStyle.None : DisplayStyle.Flex;

            definitionLabel.text = settings.HasDefinition ? DefinitionLabelSupported : DefinitionLabelUnsupported;
            definitionInput.style.display = settings.HasDefinition ? DisplayStyle.Flex : DisplayStyle.None;
            disabledNotice.style.display = settings.HasDefinition ? DisplayStyle.None : DisplayStyle.Flex;
            if (definitionInput.value != settings.SpeakingStyleModifier)
                definitionInput.SetValueWithoutNotify(settings.SpeakingStyleModifier);
            ShowEmpty();
            // Typing and dragging work while the window is not locked.
            foreach (var control in new VisualElement[] { definitionInput, speedSlider, temperatureSlider })
                SettingsWindowView.EnableWhileUsable(control);

            if (!Mathf.Approximately(speedSlider.value, settings.Speed))
                speedSlider.SetValueWithoutNotify(settings.Speed);
            if (!Mathf.Approximately(temperatureSlider.value, settings.Temperature))
                temperatureSlider.SetValueWithoutNotify(settings.Temperature);
            ShowValues();
            UpdateLiveDispatch();
        }
        finally
        {
            updating = false;
        }
    }

    void ShowValues()
    {
        speedValue.text = $"{settings.Speed:0.00}x";
        temperatureValue.text = settings.Temperature.ToString("0.00");
    }

    // The placeholder is italic and grey; typed text is not.
    void ShowEmpty() => definitionInput.EnableInClassList("input--empty", string.IsNullOrEmpty(definitionInput.value));

    void UpdateLiveDispatch()
    {
        var hasRealDispatch = tts != null && !string.IsNullOrEmpty(tts.LastInstruction);
        var baseInstruction = tts != null && !string.IsNullOrEmpty(tts.LastEmotionInstruction)
            ? tts.LastEmotionInstruction
            : (hasRealDispatch ? tts.LastInstruction : DefaultInstruction);
        var composed = QwenTtsServerTTS.ComposeInstruction(settings.Model, settings.SpeakingStyleModifier, baseInstruction);
        liveInstruction.text = $"“{composed}”";

        var excerpt = hasRealDispatch && !string.IsNullOrEmpty(tts.LastTextStart)
            ? tts.LastTextStart
            : DefaultExcerpt;
        if (excerpt.Length > 48)
            excerpt = excerpt.Substring(0, 48);
        liveExcerpt.text = $"Excerpt: \"{excerpt}...\"";
    }
}
