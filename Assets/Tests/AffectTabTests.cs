using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

// The Affect tab (#252, #262) in the panel of the settings window (#281): with the emotion input of the virtual embodiment's face, the
// microphone's fake and the conversation run with the fakes of Pipeline. Its elements are found by name in SettingsWindow.uxml.
public partial class AffectTabTests
{
    GameObject window;
    SettingsWindowView view;
    GameObject sphere;
    EmotionInput input;
    FakeUtteranceSource utterances;
    FakeVoiceAnalysisServer voiceAnalysisServer;
    FakeAgentSession agent;
    Pipeline turns;
    AffectTab tab;
    bool voiceMode = true;
    int saves;

    [SetUp]
    public void SetUp()
    {
        voiceMode = true;
        saves = 0;
        window = Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
        view.ShowTab((int)SettingsWindowTab.Affect);
        sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.SetActive(false);
        var smiley = sphere.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson",
            new TextAsset(File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 256);
        input = sphere.AddComponent<EmotionInput>();
        utterances = sphere.AddComponent<FakeUtteranceSource>();
        sphere.SetActive(true);
        voiceAnalysisServer = new FakeVoiceAnalysisServer();
        agent = new FakeAgentSession();
        turns = new Pipeline(agent, new FakeTranscriber(), utterances, voiceAnalysisServer, null, () => System.DateTime.UtcNow,
            System.TimeSpan.FromMinutes(5), 0);
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(window);
        Object.Destroy(sphere);
        turns.Dispose();
    }

    void CreateTab(bool withVoiceAnalysisServer = true)
    {
        tab = new AffectTab(view, input, turns, withVoiceAnalysisServer ? voiceAnalysisServer.ZoneOf : null, () => voiceMode, () => saves++);
        tab.Refresh();
    }

    // The panel lays the page out in its next update; the tab then places the cube and draws the chart.
    async Task LaidOut()
    {
        await TestUtil.WaitUntil(() => Bounds(AffectTab.CubePlotPath).width > 0 && Bounds(AffectTab.ChartPath).width > 0);
        tab.Refresh();
        await Awaitable.NextFrameAsync();
        tab.Refresh();
    }

    VisualElement Find(string path) => view.Find(AffectTab.PageName + "/" + path);
    string Text(string path) => ((Label)Find(path)).text;
    Rect Bounds(string path) => view.Bounds(AffectTab.PageName + "/" + path);
    static bool Shown(VisualElement element) => element.style.display != DisplayStyle.None;
    void Click(string path) => TestUtil.Send<ClickEvent>(Find(path));

    // The hint shown while the pointer is over the element at path.
    string HintOf(string path)
    {
        var element = Find(path);
        TestUtil.PointAt(element);
        var hint = view.Hint;
        TestUtil.Send<PointerLeaveEvent>(element);
        return hint;
    }

    // The tooltip of the element at path, and the hint of its state.
    string Tooltip(string path) => Find(path).tooltip;
    string Variant(string path, string state)
    {
        var element = Find(path);
        return element.parent.Q<Label>(element.name + "." + state).text;
    }

    const string Switch = AffectTab.ReactionPath;

    // Layout: a fixed top over the scrolling content

    [Test]
    public async Task TheCubeAndChartCards_AreFixedAtTheTop_OutsideTheScrollingContent()
    {
        CreateTab();
        await LaidOut();

        // The panel snaps the cards to whole pixels.
        var pageBounds = view.Bounds(AffectTab.PageName);
        var cube = Bounds("Top/Cube");
        var side = Bounds("Top/Side");
        Assert.That(cube.height, Is.EqualTo(220).Within(0.5f));
        Assert.That(cube.yMin, Is.EqualTo(pageBounds.yMin).Within(0.5f), "at the top of the page");
        Assert.That(cube.width, Is.EqualTo((508 - 8) * 2 / 3f).Within(0.5f), "2/3 of the width");
        Assert.That(side.xMin - cube.xMax, Is.EqualTo(8).Within(0.5f));
        Assert.That(side.xMax, Is.EqualTo(pageBounds.xMax).Within(0.5f));
        var switchCard = Bounds("Top/Side/Switch");
        var chart = Bounds("Top/Side/Chart");
        Assert.That(switchCard.yMin, Is.EqualTo(cube.yMin).Within(0.5f));
        Assert.That(chart.yMin - switchCard.yMax, Is.EqualTo(8).Within(0.5f), "the chart is under the switch");
        Assert.That(chart.yMax, Is.EqualTo(cube.yMax).Within(0.5f), "as high as the cube together");
        foreach (var card in new[] { "Top/Cube", "Top/Side/Switch", "Top/Side/Chart" })
            Assert.That(Find(card).GetFirstAncestorOfType<ScrollView>(), Is.Null, card + " does not scroll");
        Assert.That(Bounds("Scroll").yMin, Is.EqualTo(cube.yMax + 8).Within(0.5f), "the scrolling content starts below the fixed top");
    }

    [Test]
    public void Sliders_DoNotFireAnImpulse()
    {
        CreateTab();

        var before = turns.Affect.Current;
        view.Find(AffectTab.PageName).Query<Slider>().ForEach(slider => slider.value = -0.9f);
        Assert.That(turns.Affect.Current, Is.EqualTo(before), "no slider fires an impulse any more");
    }

    // Emotional reaction switch

    [Test]
    public void TheSwitch_ShowsEmotionalReaction_AndSwitchesIt()
    {
        CreateTab();
        Assert.That(Text("Top/Side/Switch/Title"), Is.EqualTo("Emotional reaction"));
        Assert.That(Find(Switch).ClassListContains(AffectTab.SwitchOnClass), Is.True, "On at start");

        Click(Switch);

        Assert.That(turns.EmotionalReaction, Is.False);
        Assert.That(Find(Switch).ClassListContains(AffectTab.SwitchOnClass), Is.False);
        turns.EmotionalReaction = true;
        tab.Refresh();
        Assert.That(Find(Switch).ClassListContains(AffectTab.SwitchOnClass), Is.True, "follows a change made elsewhere");
    }

    [Test]
    public void TheSwitch_HasThePrototypesHint_ForOnAndOff()
    {
        CreateTab();

        Assert.That(HintOf(Switch), Is.EqualTo(Tooltip(Switch)).And.StartWith("On:"));
        Click(Switch);
        Assert.That(HintOf(Switch), Is.EqualTo(Variant(Switch, AffectTab.OffState)).And.StartWith("Off:"));
    }

    // Time controls (#265)

    const string TimeControls = AffectTab.TimeControlsPath, Pause = TimeControls + "/Pause", Log = TimeControls + "/Log",
        Speed = TimeControls + "/Speed", ResetButton = TimeControls + "/Reset";
    Slider SliderAt(string row) => (Slider)Find(row + "/Slider");
    string ValueAt(string row) => Text(row + "/Value");
    VisualElement Content => ((ScrollView)Find("Scroll")).contentContainer;

    [Test]
    public async Task TheTimeControls_AreTheFirstRowOfTheScrollingContent_ResetPauseSpeedLog()
    {
        CreateTab();
        await LaidOut();

        Assert.That(Content[0], Is.EqualTo(Find(TimeControls)));
        Assert.That(Find(TimeControls).Children().Where(c => !c.ClassListContains(PanelHint.VariantClass)).Select(c => c.name), Is.EqualTo(new[] { "Reset", "Pause", "Speed", "Log" }));
        var reset = Bounds(ResetButton);
        var pause = Bounds(Pause);
        var speed = Bounds(Speed);
        var log = Bounds(Log);
        Assert.That(reset.xMax, Is.LessThan(pause.xMin));
        Assert.That(pause.xMax, Is.LessThan(speed.xMin));
        Assert.That(speed.xMax, Is.LessThan(log.xMin));
        Assert.That(speed.width, Is.GreaterThan(reset.width + pause.width + log.width), "the speed slider takes the rest of the row");
    }

    [Test]
    public void Pause_PausesAndResumesTheEngine_AndShowsItsState()
    {
        CreateTab();
        Assert.That(Find(Pause).ClassListContains(AffectTab.PausedClass), Is.False, "running at start");

        Click(Pause);
        tab.Refresh();

        Assert.That(turns.Affect.Paused, Is.True);
        Assert.That(Find(Pause).ClassListContains(AffectTab.PausedClass), Is.True);
        Click(Pause);
        tab.Refresh();
        Assert.That(turns.Affect.Paused, Is.False);
        Assert.That(Find(Pause).ClassListContains(AffectTab.PausedClass), Is.False);
    }

    [Test]
    public void SwitchingOff_ResumesAPausedEngine()
    {
        CreateTab();
        Click(Pause);

        Click(Switch);
        Click(Switch);
        tab.Refresh();

        Assert.That(turns.Affect.Paused, Is.False, "the clock runs while Off");
        Assert.That(Find(Pause).ClassListContains(AffectTab.PausedClass), Is.False);
        Assert.That(HintOf(Pause), Is.EqualTo(Tooltip(Pause)));
    }

    [Test]
    public void TheSpeedSlider_IsLogarithmicFrom1To60_AndShowsTheRoundedSpeed()
    {
        CreateTab();
        Assert.That(ValueAt(Speed), Is.EqualTo("1×"));
        Assert.That(turns.Affect.Speed, Is.EqualTo(1));

        SliderAt(Speed).value = 0.5f;   // 60^0.5 = 7.75
        Assert.That(turns.Affect.Speed, Is.EqualTo(8));
        Assert.That(ValueAt(Speed), Is.EqualTo("8×"));

        SliderAt(Speed).value = 1;
        Assert.That(turns.Affect.Speed, Is.EqualTo(60));
        Assert.That(ValueAt(Speed), Is.EqualTo("60×"));
    }

    [Test]
    public void Log_IsEnabled_OpensTheAffectLogWindowOnce()
    {
        CreateTab();

        Assert.That(SettingsWindowView.Usable(Find(Log)), Is.True);
        Assert.That(Text(Log), Is.EqualTo("Log"));
        Click(Log);
        Click(Log);

        var windows = Object.FindObjectsByType<WorkspaceItem>(FindObjectsSortMode.None).Where(i => i.Title == AffectLogWindow.Title).ToList();
        try
        {
            Assert.That(windows, Has.Count.EqualTo(1));
            Assert.That(windows[0].Content, Is.EqualTo(AffectLogWindow.Format(turns.AffectLog.Entries)));
        }
        finally
        {
            foreach (var logWindow in windows)
                logWindow.Close();
        }
    }

    [Test]
    public void TheTimeControls_HaveThePrototypesHints_PausesTextFollowingItsState()
    {
        CreateTab();

        Assert.That(HintOf(Pause), Is.EqualTo(Tooltip(Pause)).And.StartWith("Stops the engine's time"));
        Click(Pause);
        Assert.That(HintOf(Pause), Is.EqualTo(Variant(Pause, AffectTab.PausedState)).And.StartWith("Lets the engine's time run again"));
        Assert.That(HintOf(Speed), Is.EqualTo(Tooltip(Speed)).And.Not.Empty);
        Assert.That(HintOf(Log), Is.EqualTo(Tooltip(Log)).And.Not.Empty);
    }

    // Voice emotion

    const string VoiceEmotion = AffectTab.AutomaticPath + "/VoiceEmotion", AutomaticImpulse = AffectTab.AutomaticPath + "/AutomaticEmotionImpulse";

    [Test]
    public async Task VoiceEmotion_ShowsTheEmotionOfTheLastUtterance_InTheScrollingContent()
    {
        voiceAnalysisServer.Recognition = FakeVoiceAnalysisServer.Recognized(0.1f, 0.2f, 0.3f, ("Anna", 0.52f));
        CreateTab();
        Assert.That(Text(VoiceEmotion + "/Body"), Is.EqualTo(UiKit.NotAvailable), "before an utterance");
        Assert.That(Text(VoiceEmotion + "/Title"), Is.EqualTo("Voice emotion"));

        utterances.Detect(new float[32000], 16000);
        await TestUtil.WaitUntil(() =>
        {
            turns.Update(0.02f);
            return turns.VoiceEmotion != null;
        });
        tab.Refresh();

        StringAssert.Contains(AffectTab.VoiceEmotionPoint(0.1f, 0.2f, 0.3f), Text(VoiceEmotion + "/Body"));
        StringAssert.Contains("Emotion ", Text(VoiceEmotion + "/Body"));
        Assert.That(Find(VoiceEmotion + "/Body").ClassListContains("text--dim"), Is.False);
    }

    [Test]
    public void VoiceEmotion_IsGreyedOutInTextMode()
    {
        CreateTab();

        voiceMode = false;
        tab.Refresh();

        Assert.That(Find(VoiceEmotion + "/Body").ClassListContains("text--dim"), Is.True);
    }

    [Test]
    public void VoiceEmotion_HasThePrototypesHint()
    {
        CreateTab();

        Assert.That(HintOf(VoiceEmotion), Is.EqualTo(Tooltip(VoiceEmotion)).And.StartWith("The emotion in the user's last utterance."));
    }

    [Test]
    public void VoiceRecognition_IsNotInTheEmotionTab()
    {
        CreateTab();

        Assert.That(Find("Scroll/Recognition"), Is.Null);
    }

    [Test]
    public void VoiceEmotion_IsLeftOutWithoutAVoiceAnalysisServer()
    {
        CreateTab(withVoiceAnalysisServer: false);

        Assert.That(Find(VoiceEmotion), Is.Null);
        Assert.That(Find(AutomaticImpulse), Is.Not.Null, "Momo's reports do not need it");
        Assert.That(Find("Top/Side/Switch"), Is.Not.Null, "the rest is there");
    }

    // Reset (#263; its row gets the time controls of #265)

    [Test]
    public void Reset_SendsMoodAndCurrentEmotionToTheTemperament()
    {
        CreateTab();
        turns.Impulse(new Vector3(-0.6f, 0.5f, -0.4f), 1, "test");
        Assert.That(turns.Affect.Current, Is.Not.EqualTo(turns.Affect.Temperament));

        Click(ResetButton);

        Assert.That(turns.Affect.Current, Is.EqualTo(turns.Affect.Temperament));
        Assert.That(turns.Affect.Mood, Is.EqualTo(turns.Affect.Temperament));
        Assert.That(Text(ResetButton), Is.EqualTo("Reset"));
        Assert.That(HintOf(ResetButton), Is.EqualTo(Tooltip(ResetButton)).And.Not.Empty);
    }

    [Test]
    public async Task TheGroupsAboveTemperament_ComeInThePrototypesOrder()
    {
        CreateTab();
        await LaidOut();

        Assert.That(Content.IndexOf(Find(TimeControls)), Is.EqualTo(0));
        Assert.That(Content.IndexOf(Find(AffectTab.AutomaticPath)), Is.EqualTo(1));
        Assert.That(Content.IndexOf(Find(AffectTab.ArtificialImpulsePath)), Is.EqualTo(2));
        Assert.That(Find(AffectTab.AutomaticPath).IndexOf(Find(AutomaticImpulse)), Is.EqualTo(0), "left of Voice emotion");
        var automatic = Bounds(AutomaticImpulse);
        var voice = Bounds(VoiceEmotion);
        Assert.That(automatic.width, Is.EqualTo(voice.width).Within(0.5f), "side by side, equally wide");
        Assert.That(voice.xMin - automatic.xMax, Is.EqualTo(8).Within(0.5f));
    }

    [Test]
    public void WithEmotionalReactionOff_ResetAndTheImpulseGroupsAreHidden()
    {
        CreateTab();
        var groups = new[] { TimeControls, AffectTab.AutomaticPath, AffectTab.ArtificialImpulsePath };

        turns.EmotionalReaction = false;
        tab.Refresh();

        foreach (var group in groups)
            Assert.That(Shown(Find(group)), Is.False, group);
        turns.EmotionalReaction = true;
        tab.Refresh();
        foreach (var group in groups)
            Assert.That(Shown(Find(group)), Is.True, group);
    }

    // Automatic emotion impulse

    [Test]
    public void AutomaticEmotionImpulse_ShowsMomosLastReport()
    {
        CreateTab();
        Assert.That(Text(AutomaticImpulse + "/Title"), Is.EqualTo("Automatic emotion impulse"));
        Assert.That(Text(AutomaticImpulse + "/Body"), Is.EqualTo(UiKit.NotAvailable), "before a report");

        agent.ReportEmotion("sadness", 0.65f);
        tab.Refresh();

        Assert.That(Text(AutomaticImpulse + "/Body"), Is.EqualTo(
            "report_emotion\nEmotion sadness, intensity 0.65\nPleasure -0.65, arousal -0.55, dominance -0.29"));
        Assert.That(HintOf(AutomaticImpulse), Is.EqualTo(Tooltip(AutomaticImpulse)).And.StartWith("The last emotion Momo reported"));
    }

    [Test]
    public void AutomaticEmotionImpulse_KeepsTheLastReport_WhenAnUnknownCategoryComes()
    {
        CreateTab();

        agent.ReportEmotion("joy", 0.9f);
        agent.ReportEmotion("bliss", 0.9f);
        tab.Refresh();

        StringAssert.StartsWith("report_emotion\nEmotion joy, intensity 0.90\n", Text(AutomaticImpulse + "/Body"));
    }

    // Artificial impulse

    const string Impulse = AffectTab.ArtificialImpulsePath, Fire = Impulse + "/Intensity/Impulse";
    string ImpulseCategory => Text(Impulse + "/ImpulseCategory/Dropdown/Value");
    void PickImpulseCategory(string category) => TestUtil.Send<ClickEvent>(view.Find("Overlay/ImpulseCategoryOptions/Card/" + category));

    [Test]
    public void ArtificialImpulse_StartsAtJoy_WithIntensity1()
    {
        CreateTab();

        Assert.That(Text(Impulse + "/Title"), Is.EqualTo("Artificial impulse"));
        Assert.That(ImpulseCategory, Is.EqualTo("joy"));
        Assert.That(ValueAt(Impulse + "/Pleasure"), Is.EqualTo("+0.80"));
        Assert.That(ValueAt(Impulse + "/Arousal"), Is.EqualTo("+0.14"));
        Assert.That(ValueAt(Impulse + "/Dominance"), Is.EqualTo("+0.50"));
        Assert.That(ValueAt(Impulse + "/Intensity"), Is.EqualTo("1.00"));
        Assert.That((SliderAt(Impulse + "/Intensity").lowValue, SliderAt(Impulse + "/Intensity").highValue), Is.EqualTo((0f, 1f)));
        Assert.That(Text(Fire), Is.EqualTo("Impulse"));
    }

    [Test]
    public void ArtificialImpulse_ACategoryMovesTheSliders_AndASliderMakesItFromSliders()
    {
        CreateTab();

        PickImpulseCategory("sadness");

        Assert.That(ValueAt(Impulse + "/Pleasure"), Is.EqualTo("−0.65"), "a minus sign, not a hyphen");
        Assert.That(ValueAt(Impulse + "/Arousal"), Is.EqualTo("−0.55"));
        Assert.That(ValueAt(Impulse + "/Dominance"), Is.EqualTo("−0.29"));
        Assert.That(ImpulseCategory, Is.EqualTo("sadness"));
        SliderAt(Impulse + "/Arousal").value = 0.2f;
        Assert.That(ImpulseCategory, Is.EqualTo(AffectTab.FromSliders));
    }

    [Test]
    public void ArtificialImpulse_TheButtonFiresAnImpulseToTheSliders_WithTheIntensity()
    {
        CreateTab();
        SliderAt(Impulse + "/Pleasure").value = -1;
        SliderAt(Impulse + "/Arousal").value = 1;
        SliderAt(Impulse + "/Dominance").value = 0;
        SliderAt(Impulse + "/Intensity").value = 0.5f;
        var c = turns.Affect.Current;
        var m = turns.Affect.Mood;

        Click(Fire);

        var target = new Vector3(-1, 1, 0);
        var expected = c + 0.5f * (target - c);
        Assert.That(Vector3.Distance(turns.Affect.Current, expected), Is.LessThan(1e-4f), "C goes half the way to the target");
        Assert.That(Vector3.Distance(turns.Affect.Mood, m + AffectEngine.MoodPull * 0.5f * (target - m)), Is.LessThan(1e-4f), "M a little");
    }

    [Test]
    public void ArtificialImpulse_HasThePrototypesHints()
    {
        CreateTab();

        foreach (var (axis, meaning) in new[] { ("Pleasure", "Unpleasant"), ("Arousal", "Calm"), ("Dominance", "Controlled") })
            Assert.That(HintOf(Impulse + "/" + axis), Is.EqualTo(Tooltip(Impulse + "/" + axis))
                .And.StartWith(meaning).And.EndWith("The target of the impulse."), axis);
        foreach (var path in new[] { Impulse + "/ImpulseCategory/Dropdown", Fire, Impulse + "/Intensity/Slider" })
            Assert.That(HintOf(path), Is.EqualTo(Tooltip(path)).And.Not.Empty, path);
    }

    // Temperament (Off: Current emotion) and the half-lives (#264)

    static readonly IEmotionTranslation Plutchik = EmotionTranslations.Create(EmotionModel.Plutchik);

    static Vector3 Pad(string category)
    {
        Assert.That(Plutchik.TryToPad(category, out var pad), category);
        return pad;
    }

    const string Temperament = AffectTab.TemperamentPath, CategoryDropdown = Temperament + "/Category/TemperamentCategory/Dropdown",
        HalfLives = AffectTab.HalfLivesPath, CurrentHalfLife = HalfLives + "/CurrentHalfLife", MoodHalfLife = HalfLives + "/MoodHalfLife";
    Slider TemperamentSlider(string axis) => SliderAt(Temperament + "/" + axis);
    string CategoryShown => Text(CategoryDropdown + "/Value");
    void PickCategory(string option) => TestUtil.Send<ClickEvent>(view.Find("Overlay/TemperamentCategoryOptions/Card/" + option));
    static void Release(Slider slider) => TestUtil.Send<PointerUpEvent>(slider);

    [Test]
    public void Temperament_ShowsTheTemperament_WithSignedValues_AndItsCategory()
    {
        CreateTab();

        Assert.That(Text(Temperament + "/Title"), Is.EqualTo(AffectTab.TemperamentTitle));
        Assert.That(TemperamentSlider("Pleasure").value, Is.EqualTo(0.56f).Within(1e-5f));
        Assert.That(ValueAt(Temperament + "/Pleasure"), Is.EqualTo("+0.56"));
        Assert.That(ValueAt(Temperament + "/Arousal"), Is.EqualTo("−0.18").Or.EqualTo("−0.17"));
        Assert.That(CategoryShown, Is.EqualTo("trust"));
    }

    [Test]
    public void ATemperamentSlider_SetsTheTemperament_NotTheCurrentEmotion_AndSavesIt()
    {
        CreateTab();
        var trust = Pad("trust");

        TemperamentSlider("Pleasure").value = -0.4f;
        tab.Refresh();

        Assert.That(turns.Affect.Temperament, Is.EqualTo(new Vector3(-0.4f, trust.y, trust.z)));
        Assert.That(turns.Affect.Current, Is.EqualTo(trust), "C drifts to it, it does not jump");
        Assert.That(saves, Is.EqualTo(0), "saved when the slider is released, not on every frame");
        Release(TemperamentSlider("Pleasure"));
        Assert.That(saves, Is.EqualTo(1));
        Assert.That(ValueAt(Temperament + "/Pleasure"), Is.EqualTo("−0.40"));
        Assert.That(CategoryShown, Is.EqualTo(AffectTab.FromSliders));
    }

    [Test]
    public void ATemperamentCategory_MovesTheSlidersToItsTypicalPoint()
    {
        CreateTab();

        PickCategory("joy");
        tab.Refresh();

        Assert.That(turns.Affect.Temperament, Is.EqualTo(Pad("joy")));
        Assert.That(TemperamentSlider("Dominance").value, Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(CategoryShown, Is.EqualTo("joy"));
        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public void Off_TheGroupIsCurrentEmotion_AndSetsItAtOnce_WithoutSaving()
    {
        CreateTab();
        Click(Switch);
        tab.Refresh();
        var trust = Pad("trust");

        Assert.That(Text(Temperament + "/Title"), Is.EqualTo(AffectTab.CurrentEmotionTitle));
        TemperamentSlider("Arousal").value = 0.7f;
        Assert.That(turns.Affect.Current, Is.EqualTo(new Vector3(trust.x, 0.7f, trust.z)));
        Assert.That(turns.Affect.Temperament, Is.EqualTo(trust));
        PickCategory("sadness");
        tab.Refresh();
        Assert.That(turns.Affect.Current, Is.EqualTo(Pad("sadness")));
        Assert.That(CategoryShown, Is.EqualTo("sadness"));
        Assert.That(saves, Is.EqualTo(1), "only the switch is saved, not the current emotion");

        Click(Switch);
        tab.Refresh();
        Assert.That(Text(Temperament + "/Title"), Is.EqualTo(AffectTab.TemperamentTitle));
        Assert.That(CategoryShown, Is.EqualTo("trust"), "On again: the sliders show the temperament");
    }

    [Test]
    public void TheSwitch_SavesEmotionalReaction()
    {
        CreateTab();

        Click(Switch);

        Assert.That(turns.EmotionalReaction, Is.False);
        Assert.That(saves, Is.EqualTo(1));
    }

    // The model is a label (#281): Russell's model was a dimmed option, which the dropdowns of the panel do not have.
    [Test]
    public void TheModel_IsPlutchik_RussellIsNotAvailable()
    {
        CreateTab();

        Assert.That(Text(Temperament + "/Category/EmotionModel"), Is.EqualTo("Plutchik"));
        Assert.That(HintOf(Temperament + "/Category/EmotionModel"), Does.Contain("Russell's model is not available"));
    }

    [Test]
    public void TheHalfLives_ShowTheEnginesOnALogScale_AndSetAndSaveThem()
    {
        CreateTab();
        Assert.That(ValueAt(CurrentHalfLife), Is.EqualTo("20 s"));
        Assert.That(ValueAt(MoodHalfLife), Is.EqualTo("10 min"));

        SliderAt(CurrentHalfLife).value = 0;
        SliderAt(MoodHalfLife).value = 0.5f;

        Assert.That(turns.Affect.CurrentHalfLife, Is.EqualTo(2).Within(1e-3f), "2 s to 120 s");
        Assert.That(turns.Affect.MoodHalfLife, Is.EqualTo(464.76f).Within(0.01f), "60 s to 60 min, the middle is their geometric mean");
        Assert.That(ValueAt(CurrentHalfLife), Is.EqualTo("2.0 s"));
        Assert.That(ValueAt(MoodHalfLife), Is.EqualTo("7.7 min"));
        Assert.That(saves, Is.EqualTo(0), "saved when a slider is released, not on every frame");
        Release(SliderAt(CurrentHalfLife));
        Release(SliderAt(MoodHalfLife));
        Assert.That(saves, Is.EqualTo(2));
    }

    [Test]
    public void TheHalfLives_FollowAChangeMadeElsewhere()
    {
        CreateTab();

        turns.Affect.CurrentHalfLife = 90;
        turns.Affect.MoodHalfLife = 1800;
        tab.Refresh();

        Assert.That(ValueAt(CurrentHalfLife), Is.EqualTo("1.5 min"));
        Assert.That(ValueAt(MoodHalfLife), Is.EqualTo("30 min"));
        Assert.That(saves, Is.EqualTo(0), "showing is not setting");
    }

    [Test]
    public void Off_TheHalfLivesAreHidden()
    {
        CreateTab();

        Click(Switch);
        tab.Refresh();

        Assert.That(Shown(Find(HalfLives)), Is.False);
    }

    // Emotional reaction Off (#266)

    string[] HiddenGroups() => Content.Children().Where(group => !Shown(group)).Select(group => group.name).ToArray();

    [Test]
    public void Off_HidesExactlyTheTimeControlsTheAutomaticGroupsTheArtificialImpulseTheGestureAndTheHalfLives_OnAgainShowsThem()
    {
        CreateTab();
        Assert.That(HiddenGroups(), Is.Empty);

        Click(Switch);
        tab.Refresh();

        Assert.That(HiddenGroups(), Is.EquivalentTo(new[] { "TimeControls", "Automatic", "ArtificialImpulse", "Gesture", "HalfLives" }),
            "the Log button with its row; Temperament (Current emotion) stays");
        foreach (var card in new[] { "Top/Cube", "Top/Side/Switch", "Top/Side/Chart" })
            Assert.That(Shown(Find(card)), Is.True, card);
        Click(Switch);
        tab.Refresh();
        Assert.That(HiddenGroups(), Is.Empty);
    }

    [Test]
    public void OnAgain_TheTitleIsTemperament_AndMoodAndCurrentEmotionAreAtTheKeptTemperament()
    {
        CreateTab();
        PickCategory("joy");
        turns.Impulse(Pad("anger"), 1, "test");
        Click(Switch);
        tab.Refresh();
        PickCategory("sadness");
        TemperamentSlider("Dominance").value = 0.9f;
        Assert.That(turns.Affect.Temperament, Is.EqualTo(Pad("joy")), "Off keeps the stored temperament");

        Click(Switch);
        tab.Refresh();

        Assert.That(Text(Temperament + "/Title"), Is.EqualTo(AffectTab.TemperamentTitle));
        Assert.That(turns.Affect.Temperament, Is.EqualTo(Pad("joy")));
        Assert.That(turns.Affect.Mood, Is.EqualTo(Pad("joy")));
        Assert.That(turns.Affect.Current, Is.EqualTo(Pad("joy")));
        Assert.That(CategoryShown, Is.EqualTo("joy"));
        Assert.That(TemperamentSlider("Dominance").value, Is.EqualTo(0.5f).Within(1e-5f), "the sliders show the temperament");
    }

    [Test]
    public void TheTemperamentSlidersAndCategoryHints_FollowOnAndOff()
    {
        CreateTab();
        var axes = new[] { ("Pleasure", "Unpleasant"), ("Arousal", "Calm"), ("Dominance", "Controlled") };

        Click(Switch);
        foreach (var (axis, meaning) in axes)
            Assert.That(HintOf(Temperament + "/" + axis), Is.EqualTo(Variant(Temperament + "/" + axis, AffectTab.OffState))
                .And.StartWith(meaning).And.EndWith("Sets the current emotion at once."), axis);
        Assert.That(HintOf(CategoryDropdown), Is.EqualTo(Variant(CategoryDropdown, AffectTab.OffState)).And.Contains("current emotion's category"));

        Click(Switch);
        foreach (var (axis, meaning) in axes)
            Assert.That(HintOf(Temperament + "/" + axis), Is.EqualTo(Tooltip(Temperament + "/" + axis))
                .And.StartWith(meaning).And.EndWith("drift to the temperament. Saved."), axis);
        Assert.That(HintOf(CategoryDropdown), Is.EqualTo(Tooltip(CategoryDropdown)).And.Contains("temperament's emotion category"));
        Assert.That(HintOf(Switch), Is.EqualTo(Tooltip(Switch)));
    }

    [Test]
    public void TheHalfLives_HaveThePrototypesHints()
    {
        CreateTab();

        Assert.That(HintOf(CurrentHalfLife), Is.EqualTo(Tooltip(CurrentHalfLife)).And.StartWith("The time in which the current emotion fades"));
        Assert.That(HintOf(MoodHalfLife), Is.EqualTo(Tooltip(MoodHalfLife)).And.StartWith("The time in which the mood fades"));
    }

    [Test]
    public void Temperament_AndHalfLives_ComeAfterTheGesture()
    {
        CreateTab();

        Assert.That(Content.IndexOf(Find(Temperament)), Is.EqualTo(Content.IndexOf(Find(AffectTab.GesturePath)) + 1));
        Assert.That(Content.IndexOf(Find(HalfLives)), Is.EqualTo(Content.IndexOf(Find(Temperament)) + 1));
    }

    // Affect log wiring (#255)

    [Test]
    public void Sliders_LogOnceOnRelease_EvenAfterMultipleMoves()
    {
        CreateTab();

        SliderAt(Speed).value = 0.3f;
        SliderAt(Speed).value = 0.6f;
        Assert.That(turns.AffectLog.Entries, Is.Empty, "not logged mid-drag");
        Release(SliderAt(Speed));
        Release(SliderAt(Speed));   // duplicate release without change does not log again
        Assert.That(turns.AffectLog.Entries.Count, Is.EqualTo(1));
        Assert.That(turns.AffectLog.Entries[0].kind, Is.EqualTo(AffectLog.ClockKind));

        TemperamentSlider("Pleasure").value = 0.1f;
        TemperamentSlider("Pleasure").value = 0.2f;
        Release(TemperamentSlider("Pleasure"));
        Assert.That(turns.AffectLog.Entries.Count, Is.EqualTo(2));
        Assert.That(turns.AffectLog.Entries[1].kind, Is.EqualTo(AffectLog.TemperamentKind));

        SliderAt(CurrentHalfLife).value = 0.2f;
        SliderAt(CurrentHalfLife).value = 0.4f;
        Release(SliderAt(CurrentHalfLife));
        Assert.That(turns.AffectLog.Entries.Count, Is.EqualTo(3));
        Assert.That(turns.AffectLog.Entries[2].kind, Is.EqualTo(AffectLog.HalfLivesKind));

        Click(Switch);   // Emotional reaction Off -> logs emotional_reaction
        TemperamentSlider("Arousal").value = -0.3f;
        TemperamentSlider("Arousal").value = -0.5f;
        Release(TemperamentSlider("Arousal"));
        Assert.That(turns.AffectLog.Entries[turns.AffectLog.Entries.Count - 1].kind, Is.EqualTo(AffectLog.CurrentSetKind));
    }

    [Test]
    public void ButtonsAndCategoryDropdown_LogImmediately()
    {
        CreateTab();

        Click(Pause);
        Click(ResetButton);
        Click(Fire);
        PickCategory("joy");

        Assert.That(turns.AffectLog.Entries.Count, Is.EqualTo(4));
        Assert.That(turns.AffectLog.Entries[0].kind, Is.EqualTo(AffectLog.ClockKind));
        Assert.That(turns.AffectLog.Entries[0].paused, Is.True);
        Assert.That(turns.AffectLog.Entries[1].kind, Is.EqualTo(AffectLog.ResetKind));
        Assert.That(turns.AffectLog.Entries[2].kind, Is.EqualTo(AffectLog.ArtificialImpulseKind));
        Assert.That(turns.AffectLog.Entries[2].category, Is.EqualTo("joy"));
        Assert.That(turns.AffectLog.Entries[3].kind, Is.EqualTo(AffectLog.TemperamentKind));
    }

    // In the settings window, the cube shows with the tab only (#281): it is not part of the panel, which hides the page.
    [Test]
    public async Task InTheSettingsWindow_TheCubeShowsWithTheAffectTabOnly()
    {
        var root = new GameObject("WindowRoot");
        try
        {
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, null, null,
                v => new AffectTab(v, input, turns, null, () => true));
            settingsWindow.Open = true;
            var cube = settingsWindow.Affect.Cube;
            Assert.That(cube.gameObject.activeInHierarchy, Is.False, "closed on Settings");

            settingsWindow.Tab = SettingsWindowTab.Affect;
            await TestUtil.WaitUntil(() =>
            {
                settingsWindow.Refresh();
                return cube.gameObject.activeInHierarchy;
            });

            settingsWindow.Tab = SettingsWindowTab.Vad;
            Assert.That(cube.gameObject.activeInHierarchy, Is.False, "leaving the tab");
            settingsWindow.Tab = SettingsWindowTab.Affect;
            settingsWindow.Refresh();
            Assert.That(cube.gameObject.activeInHierarchy, Is.True);
            settingsWindow.Open = false;
            Assert.That(cube.gameObject.activeInHierarchy, Is.False, "closing the window");
        }
        finally
        {
            Object.Destroy(root);
        }
    }
}
