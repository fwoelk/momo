using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The Affect tab of the <see cref="SettingsWindow"/> (#252, #255), where the researcher
/// sees and steers the affect engine:
/// <list type="bullet">
/// <item>A fixed top, 220 high, that does not scroll: the card of the PAD cube (2/3 of the width) and beside it the
/// Emotional reaction switch (<see cref="Pipeline.EmotionalReaction"/>, saved) over the card of the trajectory chart.</item>
/// <item>Below it the scrolling content: the row of the engine's time: Reset (#263), which sends the mood and the current
/// emotion to the temperament, Pause (ended by switching Emotional reaction Off, where the clock runs) and the
/// simulation speed (#265), and the Log button, which opens the affect log (#256); the Automatic emotion impulse, Momo's last report_emotion, beside Voice emotion, with a voice analysis server
/// (<c>zoneOf</c>), the emotion of the last utterance with the beginning of its sentence, greyed out in text mode, where
/// nothing is heard; the Artificial impulse, which the researcher fires by hand. These groups are hidden while Emotional
/// reaction is Off, where the engine takes no impulse. Then Temperament, the sliders and category of the temperament, which
/// the researcher sets and which is saved; with Emotional reaction Off it is Current emotion, and sets the current emotion
/// at once. Then the two half-lives, saved too, hidden while Off (#264).</item>
/// </list>
/// It is drawn in the panel of the settings window (#281): its page "Affect" is in <c>SettingsWindow.uxml</c>, with the hints as
/// tooltips and those of the states Off and paused as hint variants. The tab binds every element of the page by name, for each new
/// tree of the panel: the cube's header and plot (the <see cref="PadCube"/> is 3D geometry it places in front of the plot), the
/// chart's chips (the <see cref="TrajectoryChart"/> only draws) and the groups that scroll.
/// </summary>
public class AffectTab
{
    /// <summary>The option of the Artificial impulse's category dropdown when the sliders point elsewhere.</summary>
    public const string FromSliders = "from sliders";
    /// <summary>The title of the temperament's group while Emotional reaction is On, and while Off.</summary>
    public const string TemperamentTitle = "Temperament", CurrentEmotionTitle = "Current emotion";

    /// <summary>The names the tab looks up: its page, and in it the cube's plot, the chart and the groups.</summary>
    public const string PageName = "Affect", CubePlotPath = "Top/Cube/CubePlot", ChartPath = "Top/Side/Chart/Plot",
        ReactionPath = "Top/Side/Switch/Reaction", TimeControlsPath = "Scroll/TimeControls", AutomaticPath = "Scroll/Automatic",
        ArtificialImpulsePath = "Scroll/ArtificialImpulse", GesturePath = "Scroll/Gesture", TemperamentPath = "Scroll/Temperament", HalfLivesPath = "Scroll/HalfLives";
    /// <summary>The cube header's buttons: ↺, −, +, P, A, D.</summary>
    public static readonly string[] CubeButtons = { "Reset", "Farther", "Closer", "P", "A", "D" };
    /// <summary>The Head gesture card's buttons, each named after the head gesture it plays (#7).</summary>
    public static readonly string[] GestureButtons = { "Nod", "Shake", "Doubt" };
    /// <summary>The sections of the page with a dropdown, whose floating cards are "&lt;section&gt;Options" in the overlay.</summary>
    public static readonly string[] DropdownSections = { ArtificialImpulsePath + "/ImpulseCategory", TemperamentPath + "/Category/TemperamentCategory" };
    /// <summary>The names of the states of the hint variants: Emotional reaction Off, and the engine paused.</summary>
    public const string OffState = "off", PausedState = "paused";
    /// <summary>The classes of the switch On, a chip selected, the Pause button while paused.</summary>
    public const string SwitchOnClass = "switch--on", ChipSelectedClass = "chip--selected", PausedClass = "affect-button--paused";

    static readonly string[] Axes = { "Pleasure", "Arousal", "Dominance" };

    /// <summary>Every element the tab looks up in its page.</summary>
    public static string[] ElementPaths => new[]
        {
            CubePlotPath, CubePlotPath + "/Values", ChartPath, ReactionPath, "Top/Side/Chart/ChartHeader/Distance", "Top/Side/Chart/ChartHeader/Pleasure",
            TimeControlsPath + "/Reset", TimeControlsPath + "/Pause", TimeControlsPath + "/Log", TimeControlsPath + "/Speed/Slider", TimeControlsPath + "/Speed/Value",
            AutomaticPath + "/AutomaticEmotionImpulse/Body", AutomaticPath + "/VoiceEmotion", AutomaticPath + "/VoiceEmotion/Body",
            GesturePath + "/Title", ArtificialImpulsePath + "/Intensity/Impulse", ArtificialImpulsePath + "/Intensity/Slider", ArtificialImpulsePath + "/Intensity/Value",
            TemperamentPath + "/Title", HalfLivesPath + "/CurrentHalfLife/Slider", HalfLivesPath + "/CurrentHalfLife/Value",
            HalfLivesPath + "/MoodHalfLife/Slider", HalfLivesPath + "/MoodHalfLife/Value",
        }
        .Concat(GestureButtons.Select(b => GesturePath + "/Buttons/" + b))
        .Concat(CubeButtons.Select(b => "Top/Cube/CubeHeader/" + b))
        .Concat(Axes.SelectMany(a => new[] { ArtificialImpulsePath, TemperamentPath }.SelectMany(g => new[] { $"{g}/{a}/Slider", $"{g}/{a}/Value" })))
        .Concat(DropdownSections.SelectMany(s => PanelDropdown.SectionPaths.Select(p => s + "/" + p)))
        .ToArray();

    /// <summary>A half-life: "5.0 s", "20 s", "1.5 min", "10 min".</summary>
    public static string Seconds(float s) =>
        s < 60 ? s.ToString(s < 10 ? "0.0" : "0") + " s" : (s / 60).ToString(s < 600 ? "0.0" : "0") + " min";

    /// <summary>The PAD point of the voice emotion.</summary>
    public static string VoiceEmotionPoint(float pleasure, float arousal, float dominance) =>
        $"Pleasure {pleasure:0.00}, arousal {arousal:0.00}, dominance {dominance:0.00}";

    // The categories of the Artificial impulse and the temperament: the affect engine's, Plutchik's.
    IEmotionTranslation Plutchik => turns.Affect.Plutchik;
    IReadOnlyList<string> Categories => Plutchik.Categories;

    readonly SettingsWindowView view;
    readonly EmotionInput input;   // may be null
    readonly Pipeline turns;
    readonly Func<bool> voiceMode;
    readonly bool withVoice;
    readonly Action saveAffect;   // may be null
    readonly AffectLogWindow affectLog;
    readonly PadCube cube;
    int impulseOption;   // the option of the impulse's category shown, 0 for "from sliders"
    Vector2? dragFrom;   // where the pointer dragging on the cube's plot was, in panel pixels

    // The elements of the tree bound now; null until one is.
    VisualElement page, reaction, pause, distanceChip, pleasureChip, timeControls, automatic, artificialImpulse, gestures, halfLives, cubePlot;
    Label values, automaticImpulse, voiceEmotion, temperamentTitle;
    TrajectoryChart chart;
    Slider speed, intensity, currentHalfLife, moodHalfLife;
    readonly Slider[] impulseTarget = new Slider[3], temperamentSliders = new Slider[3];
    PanelDropdown impulseCategory, temperamentCategory;
    readonly List<(Slider slider, Label value, Func<float, string> format)> shownValues = new List<(Slider, Label, Func<float, string>)>();

    /// <summary>
    /// Builds the tab into the page "Affect" of <paramref name="view"/>, and the PAD cube in front of it. <paramref name="input"/> (the
    /// face's, for the emotion model) and <paramref name="zoneOf"/> (the voice analysis server's zones; without it there is no Voice
    /// emotion) may be null; <paramref name="voiceMode"/> says whether the interaction mode is voice; <paramref name="saveAffect"/>, if
    /// any, saves Emotional reaction and the engine's temperament and half-lives whenever they are set here.
    /// </summary>
    public AffectTab(SettingsWindowView view, EmotionInput input, Pipeline turns, Func<float, UserRecognition.Zone> zoneOf,
        Func<bool> voiceMode, Action saveAffect = null)
    {
        this.view = view;
        this.input = input;
        this.turns = turns;
        this.voiceMode = voiceMode;
        this.saveAffect = saveAffect;
        withVoice = zoneOf != null;
        affectLog = new AffectLogWindow(turns.AffectLog);
        // Beside the window's panel, not in it: a document below another one in the hierarchy is drawn in that one's tree.
        cube = PadCube.Create(view.transform.parent, turns.Affect, view.GetComponent<UIDocument>().panelSettings);
        cube.gameObject.SetActive(false);
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    /// <summary>The PAD cube in front of the page.</summary>
    public PadCube Cube => cube;

    void Bind()
    {
        page = view.Find(PageName);
        VisualElement Find(string path) => SettingsWindowView.FindIn(page, path);
        // The hints of Off, and of Pause while paused.
        view.HintState = element => element.name == "Pause"
            ? turns.Affect.Paused ? PausedState : null
            : turns.EmotionalReaction ? null : OffState;
        shownValues.Clear();

        // The fixed top: the cube's header and plot, the switch, the chart's chips.
        cubePlot = Find(CubePlotPath);
        values = (Label)SettingsWindowView.FindIn(cubePlot, "Values");
        var header = Find("Top/Cube/CubeHeader");
        foreach (var (name, action) in new (string, Action)[]
        {
            ("Reset", cube.ResetView), ("Farther", cube.Farther), ("Closer", cube.Closer),
            ("P", () => cube.View("P")), ("A", () => cube.View("A")), ("D", () => cube.View("D")),
        })
            SettingsWindowView.OnClick(SettingsWindowView.FindIn(header, name), action);
        cubePlot.RegisterCallback<PointerDownEvent>(e =>
        {
            dragFrom = e.localPosition;
            cubePlot.CapturePointer(e.pointerId);
        });
        cubePlot.RegisterCallback<PointerMoveEvent>(e =>
        {
            if (dragFrom is not Vector2 from || !cubePlot.HasPointerCapture(e.pointerId))
                return;
            var to = (Vector2)e.localPosition;
            cube.Drag(new Vector2(to.x - from.x, from.y - to.y));   // the panel's y runs downwards
            dragFrom = to;
        });
        cubePlot.RegisterCallback<PointerUpEvent>(e =>
        {
            dragFrom = null;
            cubePlot.ReleasePointer(e.pointerId);
        });
        cubePlot.RegisterCallback<WheelEvent>(e =>
        {
            cube.Scroll(-e.delta.y);   // the panel's wheel runs downwards
            e.StopPropagation();
        });

        reaction = Find(ReactionPath);
        SettingsWindowView.OnClick(reaction, () =>
        {
            turns.EmotionalReaction = !turns.EmotionalReaction;
            saveAffect?.Invoke();
            Refresh();
        });
        chart = (TrajectoryChart)Find(ChartPath);
        chart.Affect = turns.Affect;
        distanceChip = Find("Top/Side/Chart/ChartHeader/Distance");
        pleasureChip = Find("Top/Side/Chart/ChartHeader/Pleasure");
        SettingsWindowView.OnClick(distanceChip, () => PickChart(TrajectoryChart.Mode.Distance));
        SettingsWindowView.OnClick(pleasureChip, () => PickChart(TrajectoryChart.Mode.Pleasure));

        // The time controls (#265): Reset, Pause, the speed (logarithmic, 1× to 60×, rounded) and Log (#256).
        timeControls = Find(TimeControlsPath);
        SettingsWindowView.OnClick(SettingsWindowView.FindIn(timeControls, "Reset"), turns.ResetAffect);
        pause = SettingsWindowView.FindIn(timeControls, "Pause");
        SettingsWindowView.OnClick(pause, () =>
        {
            turns.SetAffectPaused(!turns.Affect.Paused);
            ShowPause();
        });
        speed = BindLogSlider(SettingsWindowView.FindIn(timeControls, "Speed"), AffectEngine.MinSpeed, AffectEngine.MaxSpeed,
            v => Mathf.Round(v) + "×", v => turns.Affect.Speed = Mathf.Round(v), turns.CommitAffectSpeed);
        speed.SetValueWithoutNotify(UiKit.LogPosition(turns.Affect.Speed, AffectEngine.MinSpeed, AffectEngine.MaxSpeed));
        SettingsWindowView.OnClick(SettingsWindowView.FindIn(timeControls, "Log"), affectLog.Open);

        // Automatic emotion impulse beside Voice emotion, which is left out without a voice analysis server.
        automatic = Find(AutomaticPath);
        automaticImpulse = (Label)SettingsWindowView.FindIn(automatic, "AutomaticEmotionImpulse/Body");
        var voice = SettingsWindowView.FindIn(automatic, "VoiceEmotion");
        voiceEmotion = withVoice ? (Label)SettingsWindowView.FindIn(voice, "Body") : null;
        if (!withVoice)
            voice.RemoveFromHierarchy();

        // Artificial impulse: the target's sliders, its category, and the Impulse button with the intensity.
        artificialImpulse = Find(ArtificialImpulsePath);
        for (var i = 0; i < 3; i++)
            impulseTarget[i] = BindSlider(SettingsWindowView.FindIn(artificialImpulse, Axes[i]), -1, 1, UiKit.Signed, _ => PickImpulseCategory(0));
        impulseCategory = Dropdown(DropdownSections[0], PickImpulseCategory);
        intensity = BindSlider(SettingsWindowView.FindIn(artificialImpulse, "Intensity"), 0, 1, v => v.ToString("0.00"), _ => { });
        intensity.SetValueWithoutNotify(1);
        SettingsWindowView.OnClick(SettingsWindowView.FindIn(artificialImpulse, "Intensity/Impulse"), FireImpulse);
        PickImpulseCategory(Categories.ToList().IndexOf("joy") + 1);

        // Head gesture: a button for each head gesture, which plays it as the agent's gesture tool does (#7).
        gestures = Find(GesturePath);
        foreach (var button in GestureButtons)
        {
            var gesture = button.ToLowerInvariant();
            SettingsWindowView.OnClick(SettingsWindowView.FindIn(gestures, "Buttons/" + button), () => turns.PlayGesture(gesture));
        }

        // Temperament (Off: Current emotion) and the half-lives (#264).
        var temperament = Find(TemperamentPath);
        temperamentTitle = (Label)SettingsWindowView.FindIn(temperament, "Title");
        for (var i = 0; i < 3; i++)
        {
            var axis = i;
            temperamentSliders[i] = BindSlider(SettingsWindowView.FindIn(temperament, Axes[i]), -1, 1, UiKit.Signed,
                v => SetTemperamentAxis(axis, v), CommitTemperamentOrCurrent);
        }
        temperamentCategory = Dropdown(DropdownSections[1], option =>
        {
            if (option > 0 && Plutchik.TryToPad(Categories[option - 1], out var pad))
            {
                SetTemperament(pad);
                CommitTemperamentOrCurrent();
            }
        });
        halfLives = Find(HalfLivesPath);
        currentHalfLife = BindLogSlider(SettingsWindowView.FindIn(halfLives, "CurrentHalfLife"), AffectEngine.MinCurrentHalfLife,
            AffectEngine.MaxCurrentHalfLife, Seconds, seconds => turns.Affect.CurrentHalfLife = seconds, CommitHalfLives);
        moodHalfLife = BindLogSlider(SettingsWindowView.FindIn(halfLives, "MoodHalfLife"), AffectEngine.MinMoodHalfLife,
            AffectEngine.MaxMoodHalfLife, Seconds, seconds => turns.Affect.MoodHalfLife = seconds, CommitHalfLives);
        Refresh();
    }

    PanelDropdown Dropdown(string section, Action<int> pick)
    {
        var name = section.Substring(section.LastIndexOf('/') + 1);
        return new PanelDropdown(SettingsWindowView.FindIn(page, section),
            view.Find(SettingsWindowView.OverlayName + "/" + name + PanelDropdown.OptionsSuffix), view.OptionTemplate, index =>
            {
                pick(index);
                Refresh();
            });
    }

    // The slider of a row from low to high, its value shown with format: it calls onChange with every new value, and onCommit once
    // when let go after it changed (#255), not on every frame of a drag.
    Slider BindSlider(VisualElement row, float low, float high, Func<float, string> format, Action<float> onChange, Action onCommit = null)
    {
        var slider = (Slider)SettingsWindowView.FindIn(row, "Slider");
        var value = (Label)SettingsWindowView.FindIn(row, "Value");
        slider.lowValue = low;
        slider.highValue = high;
        var changed = false;
        slider.RegisterValueChangedCallback(e =>
        {
            changed = true;
            value.text = format(e.newValue);
            onChange(e.newValue);
        });
        // Trickling down: the slider's dragger takes the pointer up.
        slider.RegisterCallback<PointerUpEvent>(_ =>
        {
            if (!changed)
                return;
            changed = false;
            onCommit?.Invoke();
        }, TrickleDown.TrickleDown);
        shownValues.Add((slider, value, format));
        value.text = format(slider.value);
        return slider;
    }

    // A logarithmic slider (#265): its position u from 0 to 1 stands for UiKit.LogValue from min to max.
    Slider BindLogSlider(VisualElement row, float min, float max, Func<float, string> format, Action<float> onChange, Action onCommit) =>
        BindSlider(row, 0, 1, u => format(UiKit.LogValue(u, min, max)), u => onChange(UiKit.LogValue(u, min, max)), onCommit);

    /// <summary>Shows what has changed; call every frame while the tab is shown. It places the cube and shows it.</summary>
    public void Refresh()
    {
        if (page == null)
            return;
        var on = turns.EmotionalReaction;
        reaction.EnableInClassList(SwitchOnClass, on);
        ShowPause();
        RefreshTemperament();
        RefreshHalfLives();
        chart.Refresh();
        ShowChips(on);
        PlaceCube();
        cube.Refresh();
        if (values.text != cube.Values)
            values.text = cube.Values;
        foreach (var group in new[] { timeControls, automatic, artificialImpulse, gestures })
            group.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        automaticImpulse.text = AutomaticImpulseText();
        foreach (var (slider, value, format) in shownValues)
        {
            SettingsWindowView.EnableWhileUsable(slider);
            value.text = format(slider.value);
        }
        impulseCategory.Show(new[] { FromSliders }.Concat(Categories).ToArray(), impulseOption, true);
        if (voiceEmotion == null)
            return;
        voiceEmotion.EnableInClassList("text--dim", !voiceMode());
        voiceEmotion.text = VoiceEmotionText();
    }

    /// <summary>Hides the cube, which is not part of the panel: the tab is left.</summary>
    public void Hide()
    {
        cube.gameObject.SetActive(false);
        view.GetComponent<PanelDepth>().Behind = PanelDepth.DefaultBehind;
    }

    // The cube in front of the middle of its plot, once the panel has laid the plot out.
    void PlaceCube()
    {
        var bounds = view.Bounds(PageName + "/" + CubePlotPath);
        if (!(bounds.width > 0 && bounds.height > 0))
            return;
        cube.Place(view.WorldPoint(bounds.center), view.transform.rotation, bounds.size);
        // The cube's back half is behind the panel: the window's depth lies behind it, so it does not hide it (#283).
        view.GetComponent<PanelDepth>().Behind = cube.ReachBehind + PanelDepth.DefaultBehind;
        if (!cube.gameObject.activeSelf)
            cube.gameObject.SetActive(true);
    }

    void PickChart(TrajectoryChart.Mode mode)
    {
        chart.Pick(mode);
        ShowChips(turns.EmotionalReaction);
    }

    // Off hides Distance and dims Pleasure, which the chart then shows.
    void ShowChips(bool on)
    {
        distanceChip.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        pleasureChip.EnableInClassList(SettingsWindowView.DisabledClass, !on);
        distanceChip.EnableInClassList(ChipSelectedClass, chart.Shown == TrajectoryChart.Mode.Distance);
        pleasureChip.EnableInClassList(ChipSelectedClass, chart.Shown == TrajectoryChart.Mode.Pleasure);
    }

    void ShowPause() => pause.EnableInClassList(PausedClass, turns.Affect.Paused);

    string VoiceEmotionText()
    {
        var e = turns.VoiceEmotion;
        if (e == null)
            return UiKit.NotAvailable;
        var text = new StringBuilder();
        text.AppendLine($"\"{turns.VoiceEmotionContext}\"");
        text.AppendLine(VoiceEmotionPoint(e.pleasure, e.arousal, e.dominance));
        if (input != null)
            text.Append("Emotion " + EmotionTranslations.CategoryWithDistance(input.EmotionTranslation, new Vector3(e.pleasure, e.arousal, e.dominance)));
        return text.ToString().TrimEnd();
    }

    string AutomaticImpulseText()
    {
        if (!(turns.LastEmotionReport is var (category, intensity, p)))
            return UiKit.NotAvailable;
        return $"report_emotion\nEmotion {category}, intensity {intensity:0.00}\n{VoiceEmotionPoint(p.x, p.y, p.z)}";
    }

    // Option 0 is "from sliders", which leaves them where they are.
    void PickImpulseCategory(int option)
    {
        impulseOption = option;
        impulseCategory.Show(new[] { FromSliders }.Concat(Categories).ToArray(), option, true);
        if (option == 0)
            return;
        Plutchik.TryToPad(Categories[option - 1], out var point);
        for (var i = 0; i < 3; i++)
            impulseTarget[i].SetValueWithoutNotify(point[i]);
    }

    void FireImpulse()
    {
        var target = new Vector3(impulseTarget[0].value, impulseTarget[1].value, impulseTarget[2].value);
        var category = impulseOption > 0 ? Categories[impulseOption - 1] : null;
        turns.Impulse(target, intensity.value, "Artificial impulse" + (category != null ? $" ({category})" : ""), category);
    }

    // Saved and logged once per drag, not on every frame.
    void CommitHalfLives()
    {
        saveAffect?.Invoke();
        turns.CommitHalfLives();
    }

    void CommitTemperamentOrCurrent()
    {
        if (turns.EmotionalReaction)
        {
            saveAffect?.Invoke();   // once per drag, not on every frame
            turns.CommitTemperament();
        }
        else
            turns.CommitCurrentEmotion();
    }

    // The half-life sliders show the engine's half-lives, also ones set elsewhere.
    void RefreshHalfLives()
    {
        currentHalfLife.SetValueWithoutNotify(UiKit.LogPosition(turns.Affect.CurrentHalfLife, AffectEngine.MinCurrentHalfLife, AffectEngine.MaxCurrentHalfLife));
        moodHalfLife.SetValueWithoutNotify(UiKit.LogPosition(turns.Affect.MoodHalfLife, AffectEngine.MinMoodHalfLife, AffectEngine.MaxMoodHalfLife));
    }

    // One slider moved: its axis, in the sliders' steps of 0.01; the other axes stay as they are.
    void SetTemperamentAxis(int axis, float value)
    {
        var pad = turns.EmotionalReaction ? turns.Affect.Temperament : turns.Affect.Current;
        pad[axis] = Mathf.Round(value * 100) / 100;
        SetTemperament(pad);
    }

    // On: the temperament, saved; Off: the current emotion, at once.
    void SetTemperament(Vector3 pad)
    {
        if (turns.EmotionalReaction)
            turns.Affect.Temperament = pad;
        else
            turns.Affect.Current = pad;
        RefreshTemperament();
    }

    // The sliders and the category show the temperament (On) or the current emotion (Off); Off hides the half-lives.
    void RefreshTemperament()
    {
        var on = turns.EmotionalReaction;
        temperamentTitle.text = on ? TemperamentTitle : CurrentEmotionTitle;
        var pad = on ? turns.Affect.Temperament : turns.Affect.Current;
        for (var i = 0; i < 3; i++)
            temperamentSliders[i].SetValueWithoutNotify(pad[i]);
        var category = Categories.ToList().FindIndex(c => Plutchik.TryToPad(c, out var p) && Vector3.Distance(p, pad) < 1e-3f);
        temperamentCategory.Show(new[] { FromSliders }.Concat(Categories).ToArray(), category + 1, true);   // none: 0, "from sliders"
        halfLives.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
