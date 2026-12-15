using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Utils;
using UnityEngine.UIElements;

// The Speaker tab on its own (#206), with the voice analysis server's fake, in the panel of the settings window (#278).
public class SpeakerTabTests
{
    GameObject window;
    SettingsWindowView view;
    FakeVoiceAnalysisServer voiceAnalysisServer;
    UserRecognition users;
    GameObject microphone;
    FakeUtteranceSource utterances;
    Pipeline turns;   // with the recognition only
    SpeakerThresholds thresholds;
    SpeakerTab tab;
    bool voiceMode;
    int saves;

    [SetUp]
    public void SetUp()
    {
        voiceMode = true;
        saves = 0;
        turns = null;   // the fixture lives through all tests
        users = null;
        thresholds = new SpeakerThresholds();
        window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
        view.ShowTab((int)SettingsWindowTab.Speaker);
        voiceAnalysisServer = new FakeVoiceAnalysisServer { Users = FakeVoiceAnalysisServer.StoredUsers(("Anna", 3), ("Ben", 1)) };
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.Destroy(window);
        UnityEngine.Object.Destroy(microphone);
        if (turns != null)
            turns.Dispose();
        else
            users?.Dispose();
    }

    // withRecognition: the users are those of a conversation run with the fakes of Pipeline, whose recognition the tab shows.
    async Task CreateTab(bool introduceByHand = false, bool withRecognition = false)
    {
        if (withRecognition)
        {
            microphone = new GameObject("Microphone");
            utterances = microphone.AddComponent<FakeUtteranceSource>();
            turns = new Pipeline(new FakeAgentSession(), new FakeTranscriber { Transcript = "Hi Momo, how are you?" }, utterances,
                voiceAnalysisServer, null, () => DateTime.UtcNow, TimeSpan.FromMinutes(5), 0);
            users = turns.UserRecognition;
        }
        else
            users = new UserRecognition(voiceAnalysisServer.ZoneOf, voiceAnalysisServer);
        users.Start();
        await TestUtil.WaitUntil(() => users.StoredUsers != null);
        tab = new SpeakerTab(view, users, turns, thresholds, () => voiceMode, introduceByHand, () => saves++);
        tab.Refresh();
    }

    // An element of the Speaker page by its path of names ("Stored/Anna/Count").
    VisualElement Find(string path) => view.Find(SpeakerTab.PageName + "/" + path);
    string Text(string path) => ((Label)Find(path)).text;
    void Click(string path) => TestUtil.Send<ClickEvent>(Find(path));
    bool Usable(string path) => SettingsWindowView.Usable(Find(path));
    Slider SliderOf(string row) => (Slider)Find("Thresholds/" + row + "/" + SpeakerTab.SliderName);

    async Task Hear()
    {
        utterances.Detect(new float[32000], 16000);
        await TestUtil.WaitUntil(() =>
        {
            turns.Update(0.02f);
            return turns.LastRecognition != null && turns.LastRecognizedText != null;
        });
        tab.Refresh();
    }

    // The tab and its page

    [Test]
    public void TheSpeakerTab_SitsBetweenGeneralAndStt_AndItsHeaderHasAHint()
    {
        Assert.That(SettingsWindow.TabLabels.Take(3), Is.EqualTo(new[] { "General", "Speaker", "STT" }));
        Assert.That((int)SettingsWindowTab.Speaker, Is.EqualTo((int)SettingsWindowTab.General + 1));
        var header = view.Find(SettingsWindowView.TabName(SettingsWindowTab.Speaker));
        Assert.That(((Label)header).text, Is.EqualTo("Speaker"));
        Assert.That(header.tooltip, Is.Not.Empty);
    }

    [Test]
    public async Task TheSectionTitlesAndThePlaceholderInTheUxml_AreTheTabsConstants()
    {
        await CreateTab(introduceByHand: true, withRecognition: true);

        Assert.That(new[] { "TalksTo", "Recognition", "Thresholds", "Stored", "Introduce" }.Select(s => Text(s + "/Title")),
            Is.EqualTo(new[] { SpeakerTab.TalksToTitle, SpeakerTab.RecognitionTitle, SpeakerTab.ThresholdsTitle, SpeakerTab.StoredTitle,
                SpeakerTab.IntroduceTitle }));
        Assert.That(NameField.textEdition.placeholder, Is.EqualTo(SpeakerTab.NamePlaceholder));
        Assert.That(Text(IntroduceButton), Is.EqualTo(SpeakerTab.IntroduceLabel));
        Assert.That(Text(DiscardButton), Is.EqualTo(SpeakerTab.DiscardLabel));
    }

    [Test]
    public async Task NoSpeakerSection_IsLeftInTheSettingsPage()
    {
        await CreateTab(introduceByHand: true, withRecognition: true);

        Assert.That(new[] { "User", "Stored", "Recognition", "Introduce" }.Select(n => SettingsWindowView.FindIn(view.GeneralPage, n)), Is.All.Null);
    }

    // Momo thinks she talks to

    [Test]
    public async Task TalksTo_ShowsTheSpeaker_AndForceUnknownMakesTheVoiceUnknown()
    {
        await CreateTab();
        users.Choose("Ben");
        tab.Refresh();
        Assert.That(Text("TalksTo/Value"), Is.EqualTo("Ben"));

        Click("TalksTo/ForceUnknown");
        tab.Refresh();

        Assert.That(users.User, Is.Null);
        Assert.That(Text("TalksTo/Value"), Is.EqualTo(UserRecognition.UnknownVoice));
    }

    // Voice recognition (#262)

    [Test]
    public async Task VoiceRecognition_BeforeAnUtterance_SaysNotAvailable_AndShowsNoMatch()
    {
        await CreateTab(withRecognition: true);

        Assert.That(Text("Recognition/Utterance"), Is.EqualTo(UiKit.NotAvailable));
        Assert.That(Enumerable.Range(0, SpeakerTab.ShownMatches).Select(i => Find("Recognition/Match" + i).style.display.value),
            Is.All.EqualTo(DisplayStyle.None));
        Assert.That(Text("Recognition/Collected"), Is.EqualTo(SpeakerTab.Collected(0, 0)));
    }

    [Test]
    public async Task VoiceRecognition_ShowsTheUtterance_AndEachMatchWithScoreAndTheZoneOfTheThresholds()
    {
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.1f, 0.2f, 0.3f, ("Anna", 0.52f), ("Ben", 0.35f));
        await CreateTab(withRecognition: true);

        await Hear();

        Assert.That(Text("Recognition/Utterance"), Is.EqualTo("Utterance of 2.0 s: \"Hi Momo, how …\""));
        Assert.That(new[] { "User", "Score", "Zone" }.Select(p => Text("Recognition/Match0/" + p)), Is.EqualTo(new[] { "Anna", "0.52", "unsure" }));
        Assert.That(new[] { "User", "Score", "Zone" }.Select(p => Text("Recognition/Match1/" + p)), Is.EqualTo(new[] { "Ben", "0.35", "below" }));
        Assert.That(Find("Recognition/Match0/Zone").ClassListContains(SpeakerTab.ZoneClass(UserRecognition.Zone.Unsure)), Is.True);
        Assert.That(Find("Recognition/Match2").style.display.value, Is.EqualTo(DisplayStyle.None));

        thresholds.Set(0.5f, 0.3f);
        tab.Refresh();
        Assert.That(Text("Recognition/Match0/Zone"), Is.EqualTo("sure"));
        Assert.That(Text("Recognition/Match1/Zone"), Is.EqualTo("unsure"));
    }

    [Test]
    public async Task VoiceRecognition_IsGreyedOutInTextMode()
    {
        await CreateTab(withRecognition: true);
        var text = Find("Recognition/Utterance");
        await Awaitable.NextFrameAsync();
        Assert.That(text.resolvedStyle.color, Is.EqualTo(UiKit.Colors.Text).Using(ColorEqualityComparer.Instance));

        voiceMode = false;
        tab.Refresh();
        await Awaitable.NextFrameAsync();

        Assert.That(text.resolvedStyle.color, Is.EqualTo(UiKit.Colors.TextDim).Using(ColorEqualityComparer.Instance));
    }

    [Test]
    public async Task VoiceRecognition_IsNotThereWithoutTheRecognition()
    {
        await CreateTab();

        Assert.That(Find("Recognition"), Is.Null);
    }

    [Test]
    public void UtteranceLine_ShowsTheFirstWords_AndAnEllipsisOnlyIfThereAreMore()
    {
        Assert.That(SpeakerTab.UtteranceLine(3.4f, "Hi Momo"), Is.EqualTo("Utterance of 3.4 s: \"Hi Momo\""));
        Assert.That(SpeakerTab.UtteranceLine(3.4f, "Hi Momo, how are you"), Is.EqualTo("Utterance of 3.4 s: \"Hi Momo, how …\""));
        Assert.That(SpeakerTab.UtteranceLine(3.4f, null), Is.EqualTo("Utterance of 3.4 s"));
    }

    // Thresholds

    [Test]
    public async Task Sliders_ShowTheThresholds_AndTheZoneStripFollowsThem()
    {
        await CreateTab();

        Assert.That(SliderOf("SureFrom").value, Is.EqualTo(SpeakerThresholds.DefaultSureFrom));
        Assert.That(SliderOf("UnknownBelow").value, Is.EqualTo(SpeakerThresholds.DefaultUnknownBelow));
        Assert.That(Text("Thresholds/SureFrom/Value"), Is.EqualTo("0.60"));
        Assert.That(Text("Thresholds/UnknownBelow/Value"), Is.EqualTo("0.45"));
        Assert.That(new[] { "Below", "Unsure", "Sure" }.Select(z => Find("Thresholds/Zones/" + z).style.width.value.value),
            Is.EqualTo(new[] { 45f, 15f, 40f }).Within(0.01f));
    }

    [Test]
    public async Task DraggingASlider_SetsTheThreshold_KeepsUnknownBelowNotAboveSureFrom_AndLettingGoSaves()
    {
        await CreateTab();

        SliderOf("SureFrom").value = 0.4f;
        Assert.That(thresholds.SureFrom, Is.EqualTo(0.4f).Within(1e-5f));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.4f).Within(1e-5f), "pushed down with Sure from");
        Assert.That(Text("Thresholds/SureFrom/Value"), Is.EqualTo("0.40"));

        SliderOf("UnknownBelow").value = 0.7f;
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.7f).Within(1e-5f));
        Assert.That(thresholds.SureFrom, Is.EqualTo(0.7f).Within(1e-5f), "pushed up with Unknown below");

        Assert.That(saves, Is.Zero);
        TestUtil.Send<PointerUpEvent>(SliderOf("SureFrom"));
        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public async Task ResetDefaults_SetsTheDefaultThresholds_AndSaves()
    {
        await CreateTab();
        thresholds.Set(0.8f, 0.2f);
        tab.Refresh();

        Click("Thresholds/ResetRow/Reset");

        Assert.That((thresholds.SureFrom, thresholds.UnknownBelow), Is.EqualTo((SpeakerThresholds.DefaultSureFrom, SpeakerThresholds.DefaultUnknownBelow)));
        Assert.That(SliderOf("SureFrom").value, Is.EqualTo(SpeakerThresholds.DefaultSureFrom));
        Assert.That(saves, Is.EqualTo(1));
    }

    // Stored users

    [Test]
    public async Task StoredUsers_AreListedWithTheirNumberOfVoiceprints()
    {
        await CreateTab();

        Assert.That(Text("Stored/Anna/Count"), Is.EqualTo("3"));
        Assert.That(Text("Stored/Ben/Count"), Is.EqualTo("1"));
    }

    [Test]
    public async Task Delete_AsksFirst_AndDeletesOnlyAfterYes()
    {
        await CreateTab();

        Click("Stored/Anna/" + SpeakerTab.DeleteLabel);
        tab.Refresh();
        Assert.That(Text("Stored/Question/Text"), Is.EqualTo(SpeakerTab.DeleteQuestion("Anna")));
        Assert.That(voiceAnalysisServer.Deleted, Is.Empty);

        Click("Stored/Question/Buttons/" + SpeakerTab.NoLabel);
        tab.Refresh();
        Assert.That(Find("Stored/Question"), Is.Null);
        Assert.That(voiceAnalysisServer.Deleted, Is.Empty);

        Click("Stored/Anna/" + SpeakerTab.DeleteLabel);
        tab.Refresh();
        Click("Stored/Question/Buttons/" + SpeakerTab.YesLabel);
        await TestUtil.WaitUntil(() => voiceAnalysisServer.Deleted.Count == 1);
        Assert.That(voiceAnalysisServer.Deleted, Is.EqualTo(new[] { "Anna" }));
        tab.Refresh();
        Assert.That(Find("Stored/Question"), Is.Null);
    }

    [Test]
    public void DeleteQuestion_SaysWhatIsDeletedAndWhatStays()
    {
        Assert.That(SpeakerTab.DeleteQuestion("Anna"), Is.EqualTo(
            "Delete Anna's voiceprint and user memory? Momo won't recognize them and forgets what it noted about them. " +
            "What they said stays in Momo's conversation and daily notes."));
    }

    [Test]
    public async Task InTextMode_ForceUnknownAndStoredUsersAreDisabled()
    {
        await CreateTab();

        voiceMode = false;
        tab.Refresh();

        Assert.That(Usable("TalksTo/ForceUnknown"), Is.False);
        Assert.That(Usable("Stored/Anna/" + SpeakerTab.DeleteLabel), Is.False);
        Click("Stored/Anna/" + SpeakerTab.DeleteLabel);
        tab.Refresh();
        Assert.That(Find("Stored/Question"), Is.Null, "a click on a disabled button does nothing");
        voiceMode = true;
        tab.Refresh();
        Assert.That(Usable("Stored/Anna/" + SpeakerTab.DeleteLabel), Is.True);
    }

    // Introducing the unknown voice by hand (desktop only)

    void Collect() => users.Hear(new UserRecognition.Match[0], new float[] { 1, 0 }, 3);

    TextField NameField => (TextField)Find("Introduce/Row/Name");
    const string IntroduceButton = "Introduce/Row/" + SpeakerTab.IntroduceLabel;
    const string DiscardButton = "Introduce/Row/" + SpeakerTab.DiscardLabel;

    [Test]
    public async Task Introduce_StoresTheCollectedVoiceprintsUnderTheTypedName()
    {
        await CreateTab(introduceByHand: true);
        Collect();
        NameField.value = "  Clara ";
        tab.Refresh();

        Click(IntroduceButton);

        await TestUtil.WaitUntil(() => voiceAnalysisServer.Stored.Count == 1);
        Assert.That(voiceAnalysisServer.Stored[0].user, Is.EqualTo("Clara"));
        Assert.That(users.User, Is.EqualTo("Clara"));
    }

    [Test]
    public async Task Introduce_IsDisabledWithoutAName_AndDiscardWithoutCollectedVoiceprints()
    {
        await CreateTab(introduceByHand: true);

        Assert.That(Usable(IntroduceButton), Is.False);
        Assert.That(Usable(DiscardButton), Is.False);
        Collect();
        NameField.value = "Clara";
        tab.Refresh();
        Assert.That(Usable(IntroduceButton), Is.True);
        Assert.That(Usable(DiscardButton), Is.True);
    }

    [Test]
    public async Task Discard_DropsTheCollectedVoiceprints()
    {
        await CreateTab(introduceByHand: true);
        Collect();
        tab.Refresh();

        Click(DiscardButton);

        Assert.That(users.CollectedVoiceprints, Is.Zero);
    }

    [Test]
    public async Task WithoutIntroducingByHand_ThereIsNoIntroduceOrDiscard()
    {
        await CreateTab();

        Assert.That(Find("Introduce"), Is.Null);
    }

    // A hidden panel has no tree (#278)

    [Test]
    public async Task Reopening_ShowsTheTabAgain_TheTypedNameAndTheQuestionIncluded()
    {
        await CreateTab(introduceByHand: true);
        NameField.value = "Clara";
        Click("Stored/Anna/" + SpeakerTab.DeleteLabel);
        tab.Refresh();

        window.SetActive(false);
        window.SetActive(true);
        view.Bind();
        tab.Refresh();

        Assert.That(NameField.value, Is.EqualTo("Clara"));
        Assert.That(Text("Stored/Question/Text"), Is.EqualTo(SpeakerTab.DeleteQuestion("Anna")));
        Assert.That(Text("Stored/Ben/Count"), Is.EqualTo("1"));
        Assert.That(SliderOf("SureFrom").value, Is.EqualTo(SpeakerThresholds.DefaultSureFrom));
    }

    // Hints (#278)

    [Test]
    public async Task PointingAtASliderOrADeleteButton_ShowsItsHint()
    {
        await CreateTab();

        var sure = Find("Thresholds/SureFrom");
        TestUtil.PointAt(sure);
        Assert.That(view.Hint, Is.EqualTo(sure.tooltip).And.Contains("Default 0.60"));
        TestUtil.Send<PointerLeaveEvent>(sure);
        Assert.That(view.Hint, Is.Null);

        var delete = Find("Stored/Anna/" + SpeakerTab.DeleteLabel);
        TestUtil.PointAt(delete);
        Assert.That(view.Hint, Is.EqualTo(delete.tooltip).And.Not.Empty);
    }
}
