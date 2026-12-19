using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

// The TTS tab in the panel of the settings window (#279): its elements are found by name in SettingsWindow.uxml.
public class TtsTabTests
{
    GameObject window;
    SettingsWindowView view;
    TtsSettings settings;
    SttSettings stt;
    TtsTab tab;
    int saves;

    [SetUp]
    public void SetUp()
    {
        window = Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
        view.ShowTab((int)SettingsWindowTab.Tts);
        stt = new SttSettings();
        settings = new TtsSettings(stt);
        saves = 0;
        tab = new TtsTab(view, settings, null, () => saves++);
    }

    [TearDown]
    public void TearDown() => Object.Destroy(window);

    VisualElement Find(string path) => view.Find(TtsTab.PageName + "/" + path);
    string Text(string path) => ((Label)Find(path)).text;
    Slider SliderOf(string row) => (Slider)Find(row + "/" + TtsTab.SliderName);
    TextField Definition => (TextField)Find(TtsTab.DefinitionName);
    static bool Shown(VisualElement element) => element.style.display != DisplayStyle.None;

    // Picks option <index> of the dropdown of <section>, as a click on it in its floating card does.
    void Pick(string section, int index) => TestUtil.Send<ClickEvent>(view.Find(section + PanelDropdown.OptionsSuffix + "/Card")[index]);

    [Test]
    public void SettingsWindow_TabBar_DisplaysTheTabsInOrder()
    {
        var root = new GameObject("WindowRoot");
        try
        {
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, v => new TtsTab(v, settings), null, null);
            settingsWindow.Open = true;   // a closed panel has no tree (#278)

            Assert.That(SettingsWindow.TabLabels, Is.EqualTo(new[] { "General", "Speaker", "STT", "TTS", "VAD", "Affect" }));
            Assert.That(settingsWindow.Tab, Is.EqualTo(SettingsWindowTab.General));
            var page = settingsWindow.View.Find(TtsTab.PageName);
            Assert.That(Shown(page), Is.False, "the TTS page is hidden on General");

            settingsWindow.Tab = SettingsWindowTab.Tts;
            Assert.That(settingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Tts));
            Assert.That(Shown(page), Is.True);
            Assert.That(settingsWindow.View.GeneralPageShown, Is.False);

            settingsWindow.Tab = SettingsWindowTab.Vad;
            Assert.That(settingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Vad));
            Assert.That(Shown(page), Is.False);

            settingsWindow.Tab = SettingsWindowTab.Affect;
            Assert.That(settingsWindow.Tab, Is.EqualTo(SettingsWindowTab.Affect));
        }
        finally
        {
            Object.Destroy(root);
        }
    }

    [Test]
    public void AcousticsSliders_UpdateSettingsAndLabels()
    {
        Assert.That(settings.Speed, Is.EqualTo(1.0f));
        Assert.That(Text("Speed/Value"), Is.EqualTo("1.00x"));

        SliderOf("Speed").value = 1.5f;
        Assert.That(settings.Speed, Is.EqualTo(1.5f));
        Assert.That(Text("Speed/Value"), Is.EqualTo("1.50x"));

        SliderOf("Temperature").value = 0.75f;
        Assert.That(settings.Temperature, Is.EqualTo(0.75f));
        Assert.That(Text("Temperature/Value"), Is.EqualTo("0.75"));
    }

    [Test]
    public void AcousticsSliders_ClampToConfiguredBounds()
    {
        SliderOf("Speed").value = 10.0f;
        Assert.That(SliderOf("Speed").value, Is.EqualTo(TtsSettings.MaxSpeed));
        Assert.That(settings.Speed, Is.EqualTo(TtsSettings.MaxSpeed));

        SliderOf("Speed").value = -1.0f;
        Assert.That(SliderOf("Speed").value, Is.EqualTo(TtsSettings.MinSpeed));
        Assert.That(settings.Speed, Is.EqualTo(TtsSettings.MinSpeed));

        SliderOf("Temperature").value = 5.0f;
        Assert.That(SliderOf("Temperature").value, Is.EqualTo(TtsSettings.MaxTemperature));
        Assert.That(settings.Temperature, Is.EqualTo(TtsSettings.MaxTemperature));

        SliderOf("Temperature").value = -5.0f;
        Assert.That(SliderOf("Temperature").value, Is.EqualTo(TtsSettings.MinTemperature));
        Assert.That(settings.Temperature, Is.EqualTo(TtsSettings.MinTemperature));
    }

    [Test]
    public void LiveDispatchCard_ShowsStatusAndDefaultComposedInstruction()
    {
        Assert.That(Text("Status"), Is.EqualTo(TtsTab.StatusReady));
        Assert.That(Text("Instruction"), Does.Contain("Joyful, happy and cheerful"));
        Assert.That(Text("Excerpt"), Does.Contain("Hello there! OpenClaw"));
    }

    [Test]
    public void LiveDispatchCard_ReflectsSpeakingStyleModifierInRealTime()
    {
        settings.SetSpeakingStyleModifier("Calm and whispery tone");
        tab.Refresh();

        Assert.That(Text("Instruction"), Does.Contain("Calm and whispery tone. Joyful, happy and cheerful"));
    }

    [Test]
    public void ModelSelection_TogglesBetweenModels_AndAdaptsVoiceOptions()
    {
        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
        Assert.That(view.Find("TtsSpeakerOptions/Card").childCount, Is.EqualTo(5));
        Assert.That(Shown(Definition), Is.True);
        Assert.That(Shown(Find("DisabledNotice")), Is.False);
        Assert.That(Text("DefinitionLabel"), Is.EqualTo("SPEAKER MODULATION / PERSONA TIMBRE"));

        Pick("TtsModel", 1);

        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 0.6B CustomVoice"));
        Assert.That(Text("TtsModel/Dropdown/Value"), Is.EqualTo(TtsTab.ModelShortNames[1]));
        Assert.That(view.Find("TtsSpeakerOptions/Card").childCount, Is.EqualTo(2));
        Assert.That(Shown(Definition), Is.False);
        Assert.That(Shown(Find("DisabledNotice")), Is.True);
        Assert.That(Text("DefinitionLabel"), Is.EqualTo("PERSONA PROMPT (UNSUPPORTED)"));
        Assert.That(Text("DisabledNotice/NoticeText"), Does.Contain("does not support prompt conditioning"));
        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public void LanguageSelection_UpdatesActiveLanguageSetting()
    {
        Pick("TtsLanguage", System.Array.IndexOf(TtsSettings.Choices, "Japanese"));
        Assert.That(settings.Language, Is.EqualTo("Japanese"));
        Assert.That(Text("TtsLanguage/Dropdown/Value"), Is.EqualTo("Japanese"));

        Pick("TtsSpeaker", 1);
        Assert.That(settings.Speaker, Is.EqualTo(settings.AvailableSpeakers[1]));
        Assert.That(saves, Is.EqualTo(2));
    }

    [Test]
    public void SpeakingStyleModifierField_LimitsInputTo400Characters_AndUpdatesLivePreview()
    {
        Definition.value = new string('a', 450);

        Assert.That(settings.SpeakingStyleModifier.Length, Is.EqualTo(400));
        Assert.That(Text("Instruction"), Does.Contain(new string('a', 400)));
    }

    [Test]
    public void LiveDispatchCard_RecomposesWithSpeakingStyleModifier_EvenWhenPriorTtsDispatchExists()
    {
        var ttsObj = new GameObject("TestTTS");
        try
        {
            var testTts = ttsObj.AddComponent<QwenTtsServerTTS>();
            testTts.Settings = settings;
            testTts.Synthesize(new SpeechStream(), "Test speech", "joy", 0.9f);

            var activeTab = new TtsTab(view, settings, testTts);
            activeTab.Refresh();
            Assert.That(Text("Instruction"), Does.Contain("Very joyful, happy and cheerful."));

            Definition.value = "Gentle whisper";
            Assert.That(Text("Instruction"), Is.EqualTo("“Gentle whisper. Very joyful, happy and cheerful.”"));
        }
        finally
        {
            Object.Destroy(ttsObj);
        }
    }

    [Test]
    public void HoverHints_AreWiredAcrossAllInteractiveControlsAndStatusCards()
    {
        foreach (var path in new[] { "TtsModel/Dropdown", "TtsSpeaker/Dropdown", "TtsLanguage/Dropdown", "TtsLanguage/Label", "VoiceSpeaks", TtsTab.DefinitionName, "Speed",
                     "Temperature", "Status", "DispatchBox", TtsTab.ResetName })
        {
            var element = Find(path);
            TestUtil.PointAt(element);
            Assert.That(view.Hint, Is.EqualTo(element.tooltip).And.Not.Empty, path);
            TestUtil.Send<PointerLeaveEvent>(element);
            Assert.That(view.Hint, Is.Null, path);
        }
    }

    [Test]
    public void ResetDefaultsButton_RestoresAllControlsToDefaults()
    {
        settings.SelectModel("Qwen3-TTS 0.6B CustomVoice");
        settings.SelectSpeaker("ryan");
        settings.SelectLanguage("German");
        settings.SetSpeed(1.8f);
        settings.SetTemperature(0.9f);
        settings.SetSpeakingStyleModifier("Temporary modifier");
        tab.Refresh();
        Assert.That(SliderOf("Speed").value, Is.EqualTo(1.8f));

        TestUtil.Send<ClickEvent>(Find(TtsTab.ResetName));

        Assert.That(settings.Model, Is.EqualTo("Qwen3-TTS 1.7B CustomVoice"));
        Assert.That(settings.Speaker, Is.EqualTo("aiden"));
        Assert.That(settings.Language, Is.EqualTo("Auto"));
        Assert.That(settings.Speed, Is.EqualTo(1.0f));
        Assert.That(settings.Temperature, Is.EqualTo(0.3f));
        Assert.That(settings.SpeakingStyleModifier, Is.Empty);
        Assert.That(Definition.value, Is.Empty);
        Assert.That(SliderOf("Speed").value, Is.EqualTo(1.0f));
        Assert.That(Text("Speed/Value"), Is.EqualTo("1.00x"));
        Assert.That(Text("Temperature/Value"), Is.EqualTo("0.30"));
    }

    [Test]
    public void SaveCallback_IsInvokedOnResetAndEndEdit()
    {
        TestUtil.Send<ClickEvent>(Find(TtsTab.ResetName));
        Assert.That(saves, Is.EqualTo(1));

        Definition.value = "Warm tone";
        Definition.Focus();
        Definition.Blur();
        Assert.That(saves, Is.EqualTo(2));

        SliderOf("Speed").value = 1.2f;
        TestUtil.Send<PointerUpEvent>(SliderOf("Speed"));
        Assert.That(saves, Is.EqualTo(3), "once the slider is let go");
    }

    // A new tree (the window was closed and opened) shows the settings again, with the controls working.
    [Test]
    public void AfterTheWindowReopens_TheTabShowsTheSettingsAgain()
    {
        settings.SetSpeed(1.7f);
        window.SetActive(false);
        window.SetActive(true);
        view.Bind();
        tab.Refresh();

        Assert.That(SliderOf("Speed").value, Is.EqualTo(1.7f));
        Assert.That(Text("Speed/Value"), Is.EqualTo("1.70x"));
        Pick("TtsLanguage", 1);
        Assert.That(settings.Language, Is.EqualTo(TtsSettings.Choices[1]));
    }

    [Test]
    public void LanguageDropdown_ListsAutoFirst_AndDefaultsToIt()
    {
        Assert.That(Text("TtsLanguage/Dropdown/Value"), Is.EqualTo("Auto"));
        Assert.That(view.Find("TtsLanguage" + PanelDropdown.OptionsSuffix + "/Card").childCount, Is.EqualTo(TtsSettings.Choices.Length));
    }

    [Test]
    public void VoiceSpeaks_ShowsTheResolvedLanguage()
    {
        Assert.That(Text("VoiceSpeaks/Value"), Is.EqualTo("English"));

        stt.SetDetected("French");
        tab.Refresh();
        Assert.That(Text("VoiceSpeaks/Value"), Is.EqualTo("French"));

        settings.SelectLanguage("Japanese");
        tab.Refresh();
        Assert.That(Text("VoiceSpeaks/Value"), Is.EqualTo("Japanese"));
    }

    [Test]
    public void LanguageNotice_WarnsOnlyForAFixedLanguage()
    {
        Assert.That(Shown(Find("LanguageWarning")), Is.False, "Auto shows no warning");

        settings.SelectLanguage("German");
        tab.Refresh();
        Assert.That(Shown(Find("LanguageWarning")), Is.True);
        Assert.That(Text("LanguageWarning/NoticeText"), Does.Contain("ignores the STT language"));

        settings.SelectLanguage("Auto");
        tab.Refresh();
        Assert.That(Shown(Find("LanguageWarning")), Is.False);
    }

    // The window is opened by a click, so the tab is bound while an event is dispatched and the sliders' events wait (#420).
    [UnityTest]
    public IEnumerator BindingDuringAClick_KeepsTheSpeed()
    {
        var root = new GameObject("WindowRoot");
        try
        {
            var bound = new TtsSettings(stt);
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, v => new TtsTab(v, bound), null, null);
            var button = Find(TtsTab.ResetName);
            button.RegisterCallback<PointerDownEvent>(_ => settingsWindow.Open = true);
            TestUtil.Send<PointerDownEvent>(button);
            yield return null;
            yield return null;

            Assert.That(settingsWindow.View.Ready, Is.True);
            Assert.That(bound.Speed, Is.EqualTo(1.0f));
        }
        finally
        {
            Object.Destroy(root);
        }
    }
}
