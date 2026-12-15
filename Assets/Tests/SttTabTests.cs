using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

// The STT tab in the panel of the settings window (#361): its elements are found by name in SettingsWindow.uxml.
public class SttTabTests
{
    GameObject window;
    SettingsWindowView view;
    SttSettings settings;
    SttTab tab;
    int saves;

    [SetUp]
    public void SetUp()
    {
        window = Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
        view.ShowTab((int)SettingsWindowTab.Stt);
        settings = new SttSettings();
        saves = 0;
        tab = new SttTab(view, settings, () => saves++);
    }

    [TearDown]
    public void TearDown() => Object.Destroy(window);

    VisualElement Find(string path) => view.Find(SttTab.PageName + "/" + path);
    string Text(string path) => ((Label)Find(path)).text;

    [Test]
    public void TheTabSitsBetweenSpeakerAndTts_WithAHint()
    {
        Assert.That(SettingsWindow.TabLabels, Is.EqualTo(new[] { "General", "Speaker", "STT", "TTS", "VAD", "Affect" }));
        Assert.That(((Label)view.Find(SettingsWindowView.TabName(SettingsWindowTab.Stt))).text, Is.EqualTo("STT"));
        Assert.That(view.Find(SettingsWindowView.TabName(SettingsWindowTab.Stt)).tooltip, Is.Not.Empty);
        Assert.That((int)SettingsWindowTab.Stt, Is.EqualTo((int)SettingsWindowTab.Speaker + 1));
        Assert.That((int)SettingsWindowTab.Tts, Is.EqualTo((int)SettingsWindowTab.Stt + 1));
    }

    [Test]
    public void LanguageDropdown_ListsAutoFirst_AndDefaultsToIt()
    {
        Assert.That(Text("SttLanguage/Dropdown/Value"), Is.EqualTo("Auto"));
        var options = view.Find("SttLanguage" + PanelDropdown.OptionsSuffix + "/Card");
        Assert.That(options.childCount, Is.EqualTo(SttSettings.Languages.Length));
        Assert.That(options[0].Q<Label>(PanelDropdown.LabelName).text, Is.EqualTo("Auto"));
    }

    [Test]
    public void PickingALanguage_SetsItAndSaves()
    {
        TestUtil.Send<ClickEvent>(view.Find("SttLanguage" + PanelDropdown.OptionsSuffix + "/Card")[3]);

        Assert.That(settings.Language, Is.EqualTo("German"));
        Assert.That(Text("SttLanguage/Dropdown/Value"), Is.EqualTo("German"));
        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public void Detected_ShowsTheLanguageUnderAuto_AndADashUnderAFixedLanguage()
    {
        Assert.That(Text("Detected/Value"), Is.EqualTo("–"));

        settings.SetDetected("French");
        tab.Refresh();
        Assert.That(Text("Detected/Value"), Is.EqualTo("French"));

        settings.SelectLanguage("English");
        tab.Refresh();
        Assert.That(Text("Detected/Value"), Is.EqualTo("–"));
    }

    [Test]
    public void AutoNotice_SaysTheAgentRepliesInTheSpokenLanguage_UnderAutoOnly()
    {
        Assert.That(Find("AutoNotice").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(Text("AutoNotice/NoticeText"), Does.Contain("agent replies in the language you spoke"));

        settings.SelectLanguage("English");
        tab.Refresh();
        Assert.That(Find("AutoNotice").style.display.value, Is.EqualTo(DisplayStyle.None));
    }

    [Test]
    public void EveryElementThatTakesThePointer_HasAHint()
    {
        foreach (var path in new[] { "SttLanguage/Title", "SttLanguage/Dropdown", "Detected" })
            Assert.That(Find(path).tooltip, Is.Not.Empty, path);
    }

    [Test]
    public void TheNotice_ShowsTheHintOfAnUnsupportedDetection_AndIsHiddenWithoutOne()
    {
        Assert.That(Find("HintNotice").style.display.value, Is.EqualTo(DisplayStyle.None));

        settings.SetDetected("Spanish");
        tab.Refresh();

        Assert.That(Find("HintNotice").style.display.value, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(Text("HintNotice/NoticeText"), Is.EqualTo(string.Format(SttSettings.NoVoiceFormat, "Spanish", "English")));
    }
}
