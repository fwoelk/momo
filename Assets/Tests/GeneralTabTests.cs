using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

// The General tab on its own (#89), in the panel of the settings window (#278). The model and thinking chips are tested through the
// chat window in ConversationCoordinatorTests. Speaker recognition is in SpeakerTabTests (#206).
public class GeneralTabTests
{
    GameObject window;
    SettingsWindowView view;
    GeneralTab tab;

    // The session settings of a gateway that is not connected: no thinking level can be chosen.
    class DisconnectedSettings : ISessionSettings
    {
        public bool IsConnected => false;
        public event Action<bool> ConnectionChanged { add { } remove { } }
        public event Action SettingsChanged { add { } remove { } }
        public Task<IReadOnlyList<OfferedModel>> ListModelsAsync() => throw new InvalidOperationException("not connected");
        public Task<SessionSettings> DescribeAsync() => throw new InvalidOperationException("not connected");
        public Task SetModelAsync(string model) => throw new InvalidOperationException("not connected");
        public Task SetThinkingAsync(string model, string level) => throw new InvalidOperationException("not connected");
    }

    // The session settings of a connected gateway that offers two models and has the first.
    class OfferingSettings : ISessionSettings
    {
        public bool IsConnected => true;
        public event Action<bool> ConnectionChanged { add { } remove { } }
        public event Action SettingsChanged { add { } remove { } }
        public string Model = "a/one";
        public string[] Offered = { "a/one", "b/two" };
        public readonly Dictionary<string, ModelInputs> DeclaredInputs = new Dictionary<string, ModelInputs>();
        public readonly List<string> Set = new List<string>();
        public Task<IReadOnlyList<OfferedModel>> ListModelsAsync() =>
            Task.FromResult(TestUtil.OfferedModels(Offered, DeclaredInputs));
        public Task<SessionSettings> DescribeAsync() => Task.FromResult(new SessionSettings { Model = Model });
        public Task SetModelAsync(string model) { Set.Add(model); Model = model; return Task.CompletedTask; }
        public Task SetThinkingAsync(string model, string level) => Task.CompletedTask;
    }

    [SetUp]
    public void SetUp()
    {
        sequential = snippets = true;
        window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.Destroy(window);
    }

    int motionMode = 2;   // as the headset's Momo starts: Intelligent
    int pickedMotionMode = -1;

    bool sequential = true, snippets = true, camera = true;   // as the application starts

    async Task CreateTab(bool withMotion = false, bool withWorkflow = false, ISessionSettings gateway = null)
    {
        tab = new GeneralTab(view, new ModelSettings(gateway ?? new DisconnectedSettings()),
            withMotion ? () => motionMode : null, withMotion ? (Action<int>)(mode => pickedMotionMode = mode) : null,
            withWorkflow ? () => sequential : null, withWorkflow ? (Action<bool>)(on => sequential = on) : null,
            withWorkflow ? () => snippets : null, withWorkflow ? (Action<bool>)(on => snippets = on) : null,
            () => camera, on => camera = on);
        tab.Refresh();
        await Task.CompletedTask;
    }

    // An element of the panel by its path of names: a section of the page ("Stored/Anna/Count"), or a floating card of options ("ModelOptions/Card").
    VisualElement Find(string path) => view.Find(path);
    string Text(string path) => ((Label)Find(path)).text;
    void Click(string path) => TestUtil.Send<ClickEvent>(Find(path));

    string[] Labels(string path) => Find(path).Children().Select(o => o.Q<Label>(PanelDropdown.LabelName).text).ToArray();

    // Model: the models the gateway offers

    [Test]
    public async Task ModelDropdown_IsEmpty_WhileTheGatewayIsNotConnected()
    {
        await CreateTab();

        Assert.That(Labels("ModelOptions/Card"), Is.Empty);
    }

    [Test]
    public async Task ModelDropdown_OffersTheGatewaysModels_AndPickingOneSelectsIt()
    {
        var gateway = new OfferingSettings();
        await CreateTab(gateway: gateway);
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 2; });

        Assert.That(Labels("ModelOptions/Card"), Is.EqualTo(new[] { "a/one", "b/two" }));
        TestUtil.Send<ClickEvent>(Find("ModelOptions/Card").ElementAt(1));
        await TestUtil.WaitUntil(() => gateway.Set.Count == 1);

        Assert.That(gateway.Set, Is.EqualTo(new[] { "b/two" }));
    }

    [Test]
    public async Task ModelDropdown_ShowsTheBeginningOfAModelNameThatIsTooLong_OnOneLine()
    {
        const string longName = "litellm/gwdg-deepseek-v4.1-flash-1017-instruct-preview-with-a-very-long-name";
        var gateway = new OfferingSettings { Model = longName, Offered = new[] { longName, "a/short" } };
        await CreateTab(gateway: gateway);
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 2; });
        var value = (Label)Find("Model/Dropdown/Value");
        tab.Refresh();
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();

        // The label holds the whole name; the panel draws its beginning and an ellipsis where the name is wider than the dropdown.
        // The model dropdown is as wide as its list (up to the card's 524) and keeps 20 + the icon column + the chevron for them (#298).
        Assert.That(value.text, Is.EqualTo(longName));
        Assert.That(value.resolvedStyle.textOverflow, Is.EqualTo(TextOverflow.Ellipsis));
        Assert.That(value.resolvedStyle.whiteSpace, Is.EqualTo(WhiteSpace.NoWrap), "it never wraps");
        Assert.That(value.layout.width, Is.LessThanOrEqualTo(524 - 84));
        Assert.That(value.MeasureTextSize(longName, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x,
            Is.GreaterThan(value.layout.width), "too long for it");
    }

    // The inputs a model declares (#298): an icon column left of each name, none for text-only models, the same in the chip.

    static bool Shown(VisualElement icon) => icon != null && icon.resolvedStyle.visibility == Visibility.Visible;

    OfferingSettings InputModels()
    {
        var gateway = new OfferingSettings { Model = "a/text", Offered = new[] { "a/text", "b/image", "c/video" } };
        gateway.DeclaredInputs["b/image"] = ModelInputs.Image;
        gateway.DeclaredInputs["c/video"] = ModelInputs.Image | ModelInputs.Video;
        return gateway;
    }

    // The options are named after their model, which holds a slash: the card's children are their rows.
    VisualElement Option(int index) => Find("ModelOptions/Card").ElementAt(index);

    [Test]
    public async Task ModelDropdown_ShowsAnIconForEachInputAModelDeclares_AndNoneForTextOnlyModels()
    {
        await CreateTab(gateway: InputModels());
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 3; });
        await Awaitable.NextFrameAsync();

        Assert.That(Shown(SettingsWindowView.FindIn(Option(0), "Inputs/Image")), Is.False, "text only");
        Assert.That(Shown(SettingsWindowView.FindIn(Option(0), "Inputs/Video")), Is.False, "text only");
        Assert.That(Shown(SettingsWindowView.FindIn(Option(1), "Inputs/Image")), Is.True, "reads images");
        Assert.That(Shown(SettingsWindowView.FindIn(Option(1), "Inputs/Video")), Is.False);
        Assert.That(Shown(SettingsWindowView.FindIn(Option(2), "Inputs/Image")), Is.True, "reads images and videos");
        Assert.That(Shown(SettingsWindowView.FindIn(Option(2), "Inputs/Video")), Is.True);
    }

    [Test]
    public async Task ModelChip_ShowsTheSelectedModelsInputs_AndIsAsWideAsTheList()
    {
        await CreateTab(gateway: InputModels());
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 3; });

        // a/text is selected at first: no icon.
        await Awaitable.NextFrameAsync();
        Assert.That(Shown(Find("Model/Dropdown/Inputs/Image")), Is.False);
        Assert.That(Shown(Find("Model/Dropdown/Inputs/Video")), Is.False);

        Click("Model/Dropdown");
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        var chip = Find("Model/Dropdown");
        var card = Find("ModelOptions/Card");
        Assert.That(chip.layout.width, Is.EqualTo(card.layout.width).Within(1), "the chip is as wide as the list");
        Assert.That(Find("Model/Dropdown/Inputs/Image").worldBound.xMin - chip.worldBound.xMin,
            Is.EqualTo(SettingsWindowView.FindIn(Option(0), "Inputs/Image").worldBound.xMin - card.worldBound.xMin).Within(1), "the icon columns line up");

        // c/video reads both.
        TestUtil.Send<ClickEvent>(Option(2));
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Shown(Find("Model/Dropdown/Inputs/Video")); });
        await Awaitable.NextFrameAsync();

        Assert.That(Shown(Find("Model/Dropdown/Inputs/Image")), Is.True);
        Assert.That(Shown(Find("Model/Dropdown/Inputs/Video")), Is.True);
    }

    [Test]
    public async Task PointingAtAnInputIcon_ShowsWhatItMeans()
    {
        await CreateTab(gateway: InputModels());
        await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 3; });
        Click("Model/Dropdown");
        await Awaitable.NextFrameAsync();

        var image = SettingsWindowView.FindIn(Option(1), "Inputs/Image");
        TestUtil.PointAt(image);
        Assert.That(view.Hint, Is.EqualTo(image.tooltip).And.Not.Empty);
        TestUtil.Send<PointerLeaveEvent>(image);

        var video = SettingsWindowView.FindIn(Option(2), "Inputs/Video");
        TestUtil.PointAt(video);
        Assert.That(view.Hint, Is.EqualTo(video.tooltip).And.Not.Empty);
    }

    // Logging (#110)

    [Test]
    public async Task ModelDropdown_LogsThePickedModel_AndTheTabLogsWhatItShowsOnlyWhenItChanges()
    {
        var before = XrClawConfig.Current;
        var lines = new List<string>();
        void Capture(string text, string stackTrace, LogType type) => lines.Add(text);
        Application.logMessageReceived += Capture;
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
            await CreateTab(gateway: new OfferingSettings());
            await TestUtil.WaitUntil(() => { tab.Refresh(); return Labels("ModelOptions/Card").Length == 2; });
            tab.Refresh();
            var shown = lines.Count(l => l.StartsWith("OpenClaw: settings tab shows model 'a/one' of 2"));
            TestUtil.Send<ClickEvent>(Find("ModelOptions/Card").ElementAt(1));   // b/two
            tab.Refresh();

            Assert.That(lines, Has.Some.Contain("OpenClaw: model dropdown picked 1 = 'b/two'"));
            Assert.That(shown, Is.EqualTo(1), "once, while nothing changes");
            Assert.That(lines, Has.Some.Contain("thinking controls enabled: False"));
        }
        finally
        {
            Application.logMessageReceived -= Capture;
            XrClawConfig.Current = before;
        }
    }

    // Movement: the mode switcher of the headset (#100)

    [Test]
    public async Task MotionChips_OfferTheThreeModes_InTheOrderOfTheMotionModes()
    {
        await CreateTab(withMotion: true);

        Assert.That(Labels("MotionOptions/Card"), Is.EqualTo(new[] { "Fixed", "Relative to user", "Intelligent" }));
    }

    [Test]
    public void MotionChips_NeedBothTheModeAndItsSelection()
    {
        var settings = new ModelSettings(new DisconnectedSettings());

        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            motionMode: () => 0));
        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            selectMotionMode: _ => { }));
    }

    [Test]
    public async Task MotionChips_PickingAModeAsksForIt()
    {
        await CreateTab(withMotion: true);

        Click("MotionOptions/Card/Fixed");

        Assert.That(pickedMotionMode, Is.EqualTo(0));
    }

    [Test]
    public async Task MotionChips_HighlightTheCurrentMode_AlsoWhenItChangesElsewhere()
    {
        await CreateTab(withMotion: true);
        await Awaitable.NextFrameAsync();
        Color ColorOf(string mode) => Find("MotionOptions/Card/" + mode).resolvedStyle.backgroundColor;

        Assert.That(ColorOf("Intelligent"), Is.Not.EqualTo(ColorOf("Fixed")));
        var highlight = ColorOf("Intelligent");
        motionMode = 0;
        tab.Refresh();
        await Awaitable.NextFrameAsync();

        Assert.That(ColorOf("Fixed"), Is.EqualTo(highlight));
        Assert.That(ColorOf("Intelligent"), Is.Not.EqualTo(highlight));
    }

    [Test]
    public async Task WithoutMotion_NoMotionSection()
    {
        await CreateTab();

        Assert.That(Find("Motion"), Is.Null);
    }

    [Test]
    public async Task MotionChips_AreThereWithoutAVoiceAnalysisServer()
    {
        await CreateTab(withMotion: true);

        Assert.That(Find("MotionOptions"), Is.Not.Null);
    }

    // Sequential workflow and waiting snippets: On / Off dropdowns between Thinking and Who is speaking

    // The sections in order; the floating cards of the dropdowns lie between them.
    string[] Sections() => view.GeneralPage.contentContainer.Children().Select(e => e.name).ToArray();

    string ValueOf(string section) => Text(section + "/Dropdown/Value");

    [Test]
    public async Task SequentialWorkflow_SitsBelowThinking_ShowsOnOff_AndPickingOffTurnsItOff()
    {
        await CreateTab(withWorkflow: true);

        Assert.That(Sections(), Is.EqualTo(new[] { "Model", "Thinking", "Sequential", "Snippets", "Camera" }));
        Assert.That(Text("Sequential/Title"), Is.EqualTo(GeneralTab.SequentialTitle));
        Assert.That(Labels("SequentialOptions/Card"), Is.EqualTo(new[] { "On", "Off" }));
        Assert.That(ValueOf("Sequential"), Is.EqualTo("On"));

        Click("SequentialOptions/Card/Off");
        tab.Refresh();

        Assert.That(sequential, Is.False);
        Assert.That(ValueOf("Sequential"), Is.EqualTo("Off"));
    }

    [Test]
    public async Task WaitingSnippets_SitJustBelowTheSequentialWorkflow_ShowOnOff_AndPickingOffTurnsThemOff()
    {
        await CreateTab(withWorkflow: true);

        Assert.That(Sections().SkipWhile(n => n != "Sequential").Take(2), Is.EqualTo(new[] { "Sequential", "Snippets" }));
        Assert.That(Text("Snippets/Title"), Is.EqualTo(GeneralTab.SnippetsTitle));
        Assert.That(Labels("SnippetsOptions/Card"), Is.EqualTo(new[] { "On", "Off" }));
        Assert.That(ValueOf("Snippets"), Is.EqualTo("On"));

        Click("SnippetsOptions/Card/Off");
        tab.Refresh();

        Assert.That(snippets, Is.False);
        Assert.That(sequential, Is.True, "the other setting is untouched");
        Assert.That(ValueOf("Snippets"), Is.EqualTo("Off"));
    }

    [Test]
    public async Task Camera_SitsBelowWaitingSnippets_ShowsOnOff_AndPickingOffTurnsItOff()
    {
        await CreateTab(withWorkflow: true);

        Assert.That(Sections().SkipWhile(n => n != "Snippets").Take(2), Is.EqualTo(new[] { "Snippets", "Camera" }));
        Assert.That(Text("Camera/Title"), Is.EqualTo(GeneralTab.CameraTitle));
        Assert.That(Labels("CameraOptions/Card"), Is.EqualTo(new[] { "On", "Off" }));
        Assert.That(ValueOf("Camera"), Is.EqualTo("On"), "On by default");

        Click("CameraOptions/Card/Off");
        tab.Refresh();

        Assert.That(camera, Is.False);
        Assert.That(ValueOf("Camera"), Is.EqualTo("Off"));
    }

    [Test]
    public async Task EmotionalReaction_IsNotInTheGeneralTab_ItIsTheAffectTabsSwitch()
    {
        await CreateTab(withWorkflow: true);

        Assert.That(Find("Emotion"), Is.Null);
        Assert.That(view.GeneralPage.Query<Label>().ToList().Select(t => t.text), Has.None.EqualTo("Emotional reaction"));
    }

    [Test]
    public async Task WorkflowDropdowns_FollowTheSettingWhenItChangesElsewhere_AndAreThereWithoutAVoiceAnalysisServer()
    {
        await CreateTab(withWorkflow: true);

        sequential = false;
        snippets = false;
        tab.Refresh();

        Assert.That(ValueOf("Sequential"), Is.EqualTo("Off"));
        Assert.That(ValueOf("Snippets"), Is.EqualTo("Off"));
    }

    [Test]
    public async Task WithoutWorkflowSettings_NoSuchSections()
    {
        await CreateTab();

        Assert.That(new[] { Find("Sequential"), Find("Snippets") }, Is.All.Null);
        Assert.That(Find("Camera"), Is.Not.Null, "the Camera switch does not depend on the workflow settings");
    }

    [Test]
    public void WorkflowDropdowns_NeedBothTheSettingAndItsSelection()
    {
        var settings = new ModelSettings(new DisconnectedSettings());

        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            waitingSnippets: () => true));
        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            selectSequentialTurns: _ => { }));
        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            camera: () => true));
        Assert.Throws<ArgumentException>(() => new GeneralTab(view, settings,
            selectCamera: _ => { }));
    }

    // Hints (#278): the tooltips in the UXML

    [Test]
    public async Task PointingAtADropdown_ShowsItsHint()
    {
        await CreateTab();

        TestUtil.PointAt(Find("Camera/Dropdown"));
        Assert.That(view.Hint, Is.EqualTo(Find("Camera/Dropdown").tooltip).And.Not.Empty);
        TestUtil.Send<PointerLeaveEvent>(Find("Camera/Dropdown"));
        Assert.That(view.Hint, Is.Null);
    }
}
