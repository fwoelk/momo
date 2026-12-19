using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

// The VAD tab (#196) in the panel of the settings window (#280), with a real UtteranceDetector writing into the history of the
// microphone's fake, fed with signals of a known level.
public class VadTabTests
{
    const int Rate = 16000;

    GameObject window;
    SettingsWindowView view;
    FakeUtteranceSource microphone;
    UtteranceDetector detector;
    VadTab tab;
    bool voiceMode;
    PauseSettings pause;
    int saves;

    [SetUp]
    public void SetUp()
    {
        window = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        view = window.GetComponentInChildren<SettingsWindowView>();
        view.Bind();
        view.ShowTab((int)SettingsWindowTab.Vad);
        microphone = window.AddComponent<FakeUtteranceSource>();
        detector = new UtteranceDetector(Rate, 1, microphone.History);
        voiceMode = true;
        pause = new PauseSettings();
        saves = 0;
        tab = new VadTab(view, microphone, () => voiceMode, pause: pause, save: () => saves++);
        tab.Refresh();
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.Destroy(window);

    VisualElement Find(string path) => view.Find(VadTab.PageName + "/" + path);
    string TextOf(string path) => ((Label)Find(path)).text;
    VisualElement Row(int index) => Find(VadTab.RowPath(index));
    static bool Shown(VisualElement element) => element.style.display != DisplayStyle.None;
    Rect Bounds(string path) => view.Bounds(VadTab.PageName + "/" + path);
    AudioSource Player => window.GetComponentInChildren<AudioSource>();
    void ClickPlay(int row = 0) => TestUtil.Send<ClickEvent>(Find(VadTab.RowPath(row) + "/Play"));

    // The panel lays the page out in its next update.
    async Task LaidOut()
    {
        await TestUtil.WaitUntil(() => Bounds(VadTab.TimelinePath).width > 0);
        tab.Refresh();
        await Awaitable.NextFrameAsync();
    }

    [Test]
    public void BeforeTheFirstFrame_ThereIsNoSpeechThreshold_AndNoRows()
    {
        Assert.That(TextOf("Numbers/Body"), Does.Contain("Speech threshold: " + VadTab.NoValueYet));
        Assert.That(TextOf("Timeline/Title"), Does.Contain("0.0/5 s"));
        Assert.That(Enumerable.Range(0, VadHistory.KeptUtterances).Select(i => Shown(Row(i))), Is.All.False);
    }

    [Test]
    public void AConstantLevel_ShowsTheNumbersInDbfsAndTheFillInTheTitle()
    {
        Feed(Level(1.2f, 0.01f));

        Assert.That(TextOf("Timeline/Title"), Does.Contain("1.2/5 s"));
        Assert.That(TextOf("Numbers/Body"), Does.Contain("Speech threshold: -28 dBFS"));   // 0.04
        Assert.That(TextOf("Numbers/Body"), Does.Contain("Background noise level: -40 dBFS"));   // 0.01
        Assert.That(TextOf("Numbers/Body"), Does.Not.Contain(VadTab.AtMinimum));
    }

    [Test]
    public void TheSpeechThresholdAtItsMinimum_SaysSo_AndOnlyThen()
    {
        Feed(Level(1, 0.0001f));
        Assert.That(TextOf("Numbers/Body"), Does.Contain("Speech threshold: -54 dBFS (" + VadTab.AtMinimum + ")"));   // 0.002

        TearDown();
        SetUp();
        Feed(Level(1, 0.001f));   // times four is -48 dBFS, above the minimum
        Assert.That(TextOf("Numbers/Body"), Does.Contain("Speech threshold: -48 dBFS"));
        Assert.That(TextOf("Numbers/Body"), Does.Not.Contain(VadTab.AtMinimum));
    }

    [Test]
    public void FramesOfDigitalSilence_AreCountedInTheNumbers()
    {
        Feed(Level(1, 0.01f), Level(0.1f, 0), Level(1, 0.01f));

        Assert.That(TextOf("Numbers/Body"), Does.Contain("Digital silence: 5 of 105 frames"));
    }

    [Test]
    public void WhileMuted_TheTimelineAndTheNumbersSayTheyArePaused()
    {
        microphone.Muted = true;
        tab.Refresh();

        Assert.That(TextOf("Timeline/State"), Is.EqualTo(VadTab.MutedTimeline));
        Assert.That(TextOf("Numbers/Body"), Is.EqualTo(VadTab.MutedNumbers));

        microphone.Muted = false;
        tab.Refresh();
        Assert.That(TextOf("Timeline/State"), Is.Empty);
    }

    [Test]
    public void InTextMode_TheTabSaysTheMicrophoneIsOff()
    {
        voiceMode = false;
        tab.Refresh();

        Assert.That(TextOf("Timeline/State"), Is.EqualTo(VadTab.MicrophoneOffInTextMode));
        Assert.That(TextOf("Numbers/Body"), Is.EqualTo(VadTab.MicrophoneOffInTextMode));
    }

    [Test]
    public void AnUtterance_ShowsInTheListWithItsNumberAndDetails_BeforeAndAfterTheTranscript()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));

        Assert.That(Shown(Row(0)), Is.True);
        Assert.That(Shown(Row(1)), Is.False);
        Assert.That(TextOf(VadTab.RowPath(0) + "/Number"), Is.EqualTo("u1"));
        Assert.That(TextOf(VadTab.RowPath(0) + "/Title"), Is.EqualTo(VadTab.Transcribing));
        Assert.That(TextOf(VadTab.RowPath(0) + "/Detail"), Does.Contain("1.6 s · ended by pause · -12.5 dBFS"));

        microphone.History.SetTranscript(microphone.History.Utterances[0].Samples, "Hello there, how are you doing today");
        tab.Refresh();

        Assert.That(TextOf(VadTab.RowPath(0) + "/Title"), Does.StartWith("Hello there"));
    }

    [Test]
    public void AnEmptyTranscript_ShowsEmptyInTheList_AndACutShowsAsCut()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        microphone.History.SetTranscript(microphone.History.Utterances[0].Samples, "[BLANK_AUDIO]");
        tab.Refresh();

        Assert.That(TextOf(VadTab.RowPath(0) + "/Title"), Is.EqualTo(VadTab.Empty));
        Assert.That(VadTab.EndedBy(UtteranceEnd.Cut), Is.EqualTo("30 s cut"));
    }

    [Test]
    public void AFailedTranscription_ShowsFailedInTheList()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        microphone.History.SetTranscriptionFailed(microphone.History.Utterances[0].Samples);
        tab.Refresh();

        Assert.That(TextOf(VadTab.RowPath(0) + "/Title"), Is.EqualTo(VadTab.Failed));
    }

    [Test]
    public void TheListShowsTheLast5Utterances_TheMostRecentOnTop()
    {
        Feed(Level(2, 0.001f));
        for (var i = 0; i < 6; i++)
            Feed(Level(0.5f, 0.3f), Level(1.5f, 0.001f));
        tab.Refresh();

        Assert.That(Enumerable.Range(0, 5).Select(i => TextOf(VadTab.RowPath(i) + "/Number")), Is.EqualTo(new[] { "u6", "u5", "u4", "u3", "u2" }));
    }

    [Test]
    public void ThePlayButtonOfARow_PlaysThatRowsUtterance()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f), Level(0.6f, 0.2f), Level(1.5f, 0.001f));
        var utterances = microphone.History.Utterances;
        Assert.That(utterances.Count, Is.EqualTo(2));

        ClickPlay();

        Assert.That(Player.clip.samples, Is.EqualTo(utterances[1].Samples.Length), "the top row is the newest");
    }

    [UnityTest]
    public IEnumerator ThePlayButton_StartsTheAudioSourceAfterTheDelay_WithAClipThatIsNotSilent_AndStopsItAtTheEnd()
    {
        Feed(Level(2, 0.001f), Level(0.4f, 0.3f), Level(1.5f, 0.001f));
        var player = Player;

        ClickPlay();
        var samples = new float[player.clip.samples];
        player.clip.GetData(samples, 0);
        Assert.That(samples.Max(Math.Abs), Is.GreaterThan(0.1f), "the clip holds the speech");
        Assert.That(microphone.Muted, Is.True);

        yield return new WaitForSecondsRealtime(VadTab.PlayDelay + 0.2f);
        tab.Refresh();
        Assert.That(player.isPlaying, Is.True, "playing after the delay");
        Assert.That(player.volume, Is.EqualTo(1));
        Assert.That(player.mute, Is.False);

        yield return new WaitForSecondsRealtime(player.clip.length + VadTab.PlayTail + 0.3f);
        tab.Refresh();
        Assert.That(microphone.Muted, Is.False, "given back at the end");
    }

    [Test]
    public async Task TheMeterFill_LiesOnTheBar()
    {
        Feed(Level(2, 0.1f));
        await LaidOut();
        var bar = Bounds(VadTab.MeterPath + "/Bar");
        var fill = Bounds(VadTab.MeterPath + "/Fill");

        Assert.That(fill.xMin, Is.EqualTo(bar.xMin).Within(0.01f));
        Assert.That(fill.xMax, Is.EqualTo(bar.xMax).Within(0.01f));
        Assert.That(fill.yMax, Is.EqualTo(bar.yMax).Within(0.01f), "from the bottom of the bar");
        Assert.That(fill.yMin, Is.GreaterThan(bar.yMin));
        Assert.That(fill.height, Is.GreaterThan(0));
    }

    [Test]
    public void ThePlayedAudio_IsLoudEnoughToMatchMomo_ButOnlyAsLoudAsTheSpeechAllows()
    {
        Feed(Level(2, 0.001f), Level(1, 0.1f), Level(1.5f, 0.001f));
        var sent = microphone.History.Utterances[0].Samples;
        var peak = sent.Max(Math.Abs);

        ClickPlay();

        var played = new float[sent.Length];
        Player.clip.GetData(played, 0);
        Assert.That(played.Max(Math.Abs), Is.EqualTo(VadTab.PlayPeak).Within(0.01f), "a quiet utterance is raised to the peak of Momo's voice");
        var gain = played.Max(Math.Abs) / peak;
        Assert.That(played[sent.ToList().IndexOf(sent.First(s => Math.Abs(s) > 0.01f))], Is.EqualTo(sent.First(s => Math.Abs(s) > 0.01f) * gain).Within(0.001f), "the shape is kept");
    }

    [Test]
    public void ThePlayButton_PlaysTheAudioThatWasSent()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        var sent = microphone.History.Utterances[0].Samples;

        ClickPlay();

        var clip = Player.clip;
        Assert.That(clip.samples, Is.EqualTo(sent.Length));
        Assert.That(clip.frequency, Is.EqualTo(Rate));
        var played = new float[sent.Length];
        clip.GetData(played, 0);
        var gain = played.Max(Math.Abs) / sent.Max(Math.Abs);   // only louder, see the test on the volume
        Assert.That(played, Is.EqualTo(sent.Select(s => s * gain)).Within(0.0001f));
    }

    [Test]
    public async Task TheMeterHasTheTimelinesScale_SoTheSameLevelIsAtTheSameHeight()
    {
        Feed(Level(2, 0.01f));
        await LaidOut();
        var meter = Bounds(VadTab.MeterPath);
        var timeline = Bounds(VadTab.TimelinePath);

        Assert.That(meter.yMax, Is.EqualTo(timeline.yMax - VadTimeline.PlotBottom).Within(0.01f), "the meter starts where the timeline's plot starts, above the fill bar");
        Assert.That(meter.height, Is.EqualTo(timeline.height - VadTimeline.PlotBottom).Within(0.01f));
        var expected = meter.yMax - VadTimeline.YOf(-40, meter.height);   // 0.01 is -40 dBFS
        var middles = VadTab.TickNames.Select(t => VadTab.MeterPath + "/Tick" + t).Where(p => Shown(Find(p))).Select(p => Bounds(p).center.y);
        Assert.That(middles, Has.Some.EqualTo(expected).Within(0.01f));
    }

    [Test]
    public void EveryElementOfTheTab_HasAHintThatShowsWhenThePointerEnters()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        var paths = new[]
        {
            VadTab.MeterPath + "/Bar", VadTab.MeterPath + "/Unit", VadTab.TimelinePath, "Timeline/State", "Numbers/Body",
            "Microphone/Controls/AutoReopen", "Microphone/Controls/Reopen", "Microphone/Controls/ResetAudio",
            VadTab.RowPath(0), VadTab.RowPath(0) + "/Play",
        }.Concat(VadTab.TickNames.Select(t => VadTab.MeterPath + "/Label" + t)).ToList();
        Assert.That(paths.Count, Is.EqualTo(10 + 5));

        foreach (var path in paths)
        {
            var element = Find(path);
            Assert.That(element.pickingMode, Is.EqualTo(PickingMode.Position), path + " takes the pointer");
            TestUtil.PointAt(element);
            Assert.That(view.Hint, Is.EqualTo(element.tooltip).And.Not.Empty, path);
            TestUtil.Send<PointerLeaveEvent>(element);
            Assert.That(view.Hint, Is.Null, path);
        }
    }

    // Microphone reset controls (#237)

    [Test]
    public void MicrophoneCard_AutoReopenToggle_ReadsAndWritesUtteranceSource()
    {
        var toggle = Find("Microphone/Controls/AutoReopen");
        Assert.That(toggle.ClassListContains(VadTab.CheckedClass), Is.True);
        Assert.That(microphone.AutoReopen, Is.True);

        TestUtil.Send<ClickEvent>(toggle);
        Assert.That(microphone.AutoReopen, Is.False);
        Assert.That(toggle.ClassListContains(VadTab.CheckedClass), Is.False);

        microphone.AutoReopen = true;
        tab.Refresh();
        Assert.That(toggle.ClassListContains(VadTab.CheckedClass), Is.True);
    }

    [Test]
    public void MicrophoneCard_ReopenButton_CallsReopen()
    {
        TestUtil.Send<ClickEvent>(Find("Microphone/Controls/Reopen"));

        Assert.That(microphone.Reopened, Is.EqualTo(1));
    }

    [Test]
    public void MicrophoneCard_ResetAudioButton_StopsReplayAndAgentVoice_BeforeResettingAudioSystem()
    {
        var events = new System.Collections.Generic.List<string>();
        var other = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("SettingsWindow"));
        try
        {
            var otherView = other.GetComponentInChildren<SettingsWindowView>();
            otherView.Bind();
            var mic = other.AddComponent<FakeUtteranceSource>();
            var det = new UtteranceDetector(Rate, 1, mic.History);
            var localTab = new VadTab(otherView, mic, () => true, () => events.Add("stop-agent-voice"));
            var mutedDuringReset = false;
            mic.OnResetAudioSystem = () =>
            {
                mutedDuringReset = mic.Muted;
                events.Add("reset-audio");
            };
            var samples = Level(2, 0.001f).Concat(Level(1, 0.3f)).Concat(Level(1.5f, 0.001f)).ToArray();
            det.Process(samples, samples.Length);
            localTab.Refresh();

            TestUtil.Send<ClickEvent>(otherView.Find("Vad/" + VadTab.RowPath(0) + "/Play"));
            Assert.That(localTab.IsPlaying, Is.True);
            Assert.That(mic.Muted, Is.True);

            TestUtil.Send<ClickEvent>(otherView.Find("Vad/Microphone/Controls/ResetAudio"));

            Assert.That(localTab.IsPlaying, Is.False, "stops active utterance replay");
            Assert.That(mutedDuringReset, Is.True, "does not unmute and start capture before AudioSettings.Reset");
            Assert.That(mic.Muted, Is.False, "restores mute state from stopped replay after reset");
            Assert.That(mic.AudioSystemResets, Is.EqualTo(1));
            Assert.That(events, Is.EqualTo(new[] { "stop-agent-voice", "reset-audio" }));
        }
        finally
        {
            UnityEngine.Object.Destroy(other);
        }
    }

    // One fixed hint for every play button (#280): the number stands next to it.
    [Test]
    public void TheHintOfAPlayButton_SaysThatTheMicrophoneIsMuted()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));

        TestUtil.PointAt(Find(VadTab.RowPath(0) + "/Play"));

        Assert.That(view.Hint, Does.Contain("microphone is muted"));
    }

    [Test]
    public async Task TheMeterTicksCrossTheBar_AndTheirLabelsStandRightOfIt()
    {
        Feed(Level(2, 0.01f), Level(1, 0.3f));
        await LaidOut();
        var bar = Bounds(VadTab.MeterPath + "/Bar");
        var ticks = VadTab.TickNames.Select(t => VadTab.MeterPath + "/Tick" + t).Where(p => Shown(Find(p))).Select(Bounds).ToList();
        Assert.That(ticks, Is.Not.Empty);
        foreach (var tick in ticks)
        {
            Assert.That(tick.xMin, Is.EqualTo(bar.xMin - 3).Within(0.01f));
            Assert.That(tick.xMax, Is.EqualTo(bar.xMax + 3).Within(0.01f));
            Assert.That(tick.height, Is.EqualTo(2).Within(0.01f));
        }
        var labels = VadTab.TickNames.Select(t => VadTab.MeterPath + "/Label" + t).Where(p => Shown(Find(p))).ToList();
        Assert.That(labels.Select(l => Bounds(l).xMin), Is.All.EqualTo(bar.xMax + 6).Within(0.01f));
        Assert.That(labels.Select(TextOf), Has.Some.StartWith("speech "));
    }

    [Test]
    public async Task TheLevelLabelsEndBeforeTheTimeline_WithAGap_AndTheTimelineEndsAtTheRightEdgeOfThePlot()
    {
        Feed(Level(2, 0.01f), Level(1, 0.3f));
        await LaidOut();
        var meter = Bounds(VadTab.MeterPath);
        var timeline = Bounds(VadTab.TimelinePath);
        var plot = Bounds("Timeline/Plot");

        Assert.That(timeline.xMin - meter.xMax, Is.EqualTo(24).Within(0.01f), $"meter {meter}, timeline {timeline}, plot {plot}");
        foreach (var path in VadTab.TickNames.Select(t => VadTab.MeterPath + "/Label" + t).Append(VadTab.MeterPath + "/Unit").Where(p => Shown(Find(p))))
            Assert.That(Bounds(path).xMax, Is.LessThanOrEqualTo(meter.xMax + 0.01f), path);
        Assert.That(timeline.xMax, Is.EqualTo(plot.xMax).Within(0.01f), "flush with the right edge of the plot");
    }

    [Test]
    public void Playing_MutesTheMicrophone_SoThePlaybackIsNotHeardAsAnUtterance_UntilItIsStopped()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        Assert.That(microphone.Muted, Is.False);

        ClickPlay();
        Assert.That(microphone.Muted, Is.True);

        tab.Stop();
        Assert.That(microphone.Muted, Is.False);
        Assert.That(Player.isPlaying, Is.False);
    }

    [Test]
    public void TheMicButtonDuringAReplay_StopsTheReplay_AndLeavesTheMicrophoneTheWayTheUserSetIt()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        ClickPlay();
        Assert.That(tab.IsPlaying, Is.True);

        microphone.Muted = false;   // the user clicks the mic button
        tab.Refresh();

        Assert.That(tab.IsPlaying, Is.False, "the replay would be heard as an utterance");
        Assert.That(Player.isPlaying, Is.False);
        Assert.That(microphone.Muted, Is.False, "the click is not overwritten");
        tab.Stop();
        Assert.That(microphone.Muted, Is.False);
    }

    [Test]
    public void Stopping_LeavesTheMicrophoneMuted_WhenTheUserHadMutedItBefore()
    {
        Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
        microphone.Muted = true;

        ClickPlay();
        tab.Stop();

        Assert.That(microphone.Muted, Is.True);
    }

    [Test]
    public void LeavingTheTabOrClosingTheWindow_StopsThePlayback()
    {
        var root = new GameObject("WindowRoot");
        try
        {
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, null,
                v => new VadTab(v, microphone, () => true), v => null);
            settingsWindow.Open = true;
            settingsWindow.Tab = SettingsWindowTab.Vad;
            Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));
            VisualElement Play() => settingsWindow.View.Find("Vad/" + VadTab.RowPath(0) + "/Play");

            settingsWindow.Refresh();
            TestUtil.Send<ClickEvent>(Play());
            Assert.That(microphone.Muted, Is.True);
            settingsWindow.Tab = SettingsWindowTab.Affect;
            Assert.That(microphone.Muted, Is.False, "leaving the tab");

            settingsWindow.Tab = SettingsWindowTab.Vad;
            TestUtil.Send<ClickEvent>(Play());
            Assert.That(microphone.Muted, Is.True);
            settingsWindow.Open = false;
            Assert.That(microphone.Muted, Is.False, "closing the window");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    }

    [Test]
    public async Task DrawingTheTimeline_WorksWithoutFramesAndWithAFullHistory()
    {
        var timeline = (VadTimeline)Find(VadTab.TimelinePath);
        Assert.DoesNotThrow(() => timeline.Draw(microphone.History));
        await LaidOut();
        Assert.DoesNotThrow(() => timeline.Draw(microphone.History));

        Feed(Level(2, 0.001f));
        for (var i = 0; i < 12; i++)
            Feed(Level(0.5f, 0.3f), Level(1.5f, 0.001f), Level(0.1f, 0));
        Feed(Level(1, 0.3f));
        tab.Refresh();

        Assert.DoesNotThrow(() => timeline.Draw(microphone.History));
        Assert.That(timeline.Quads, Is.Not.Empty, "the level, the window, the utterances");
        Assert.That(timeline.Labels.Select(l => l.text), Has.Some.EqualTo("u12"));
        await Awaitable.NextFrameAsync();   // and the panel draws it
    }

    [Test]
    public async Task TheTabHeaders_FitInOneRowInsideTheSettingsWindow_AndTheTimelineKeepsAReasonableWidth()
    {
        var root = new GameObject("WindowRoot");
        var voiceAnalysisServer = new FakeVoiceAnalysisServer();
        using var users = new UserRecognition(voiceAnalysisServer.ZoneOf, voiceAnalysisServer);
        try
        {
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, null,
                v => new VadTab(v, microphone, () => true), v => null,
                createSpeaker: v => new SpeakerTab(v, users, null, new SpeakerThresholds(), () => true, false));
            settingsWindow.Open = true;
            settingsWindow.Tab = SettingsWindowTab.Vad;
            Feed(Level(2, 0.001f));
            settingsWindow.Refresh();
            // The tab headers are in the window's panel (#278), laid out in its next update.
            var panel = settingsWindow.View;
            var headers = Enum.GetValues(typeof(SettingsWindowTab)).Cast<SettingsWindowTab>().Select(SettingsWindowView.TabName).ToList();
            await TestUtil.WaitUntil(() => panel.Ready && panel.Bounds(headers.Last()).width > 0);
            await Awaitable.NextFrameAsync();

            var rowRight = panel.Bounds(SettingsWindowView.TabsName).xMax;
            Assert.That(headers.Select(h => ((Label)panel.Find(h)).text), Is.EqualTo(SettingsWindow.TabLabels));
            var tops = headers.Select(h => panel.Bounds(h).yMin).ToList();
            Assert.That(tops, Is.All.EqualTo(tops[0]).Within(0.01f), "all in one row");
            for (var i = 1; i < headers.Count; i++)
                Assert.That(panel.Bounds(headers[i]).xMin, Is.GreaterThan(panel.Bounds(headers[i - 1]).xMax), "apart: " + headers[i]);
            var end = panel.Bounds(headers.Last()).xMax;
            Assert.That(end, Is.LessThanOrEqualTo(rowRight + 0.01f), $"the last header ends inside the row (ends at {end}, row ends at {rowRight})");

            Assert.That(panel.Bounds("Vad/" + VadTab.TimelinePath).width, Is.GreaterThanOrEqualTo(250), "the 30 s are drawn wide enough");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    }

    [Test]
    public void InsideTheSettingsWindow_TheTabBuildsAndRefreshesWithoutErrors()
    {
        var root = new GameObject("WindowRoot");
        try
        {
            var settingsWindow = new SettingsWindow(root.transform, () => false, v => null, null,
                v => new VadTab(v, microphone, () => true), v => null);
            settingsWindow.Open = true;
            settingsWindow.Tab = SettingsWindowTab.Vad;
            Feed(Level(2, 0.001f), Level(1, 0.3f), Level(1.5f, 0.001f));

            Assert.DoesNotThrow(() => settingsWindow.Refresh());
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    }

    Slider PauseSlider => (Slider)Find("Pause/SliderRow/Slider");

    [Test]
    public void ThePauseCard_ShowsTheSettingInItsRange()
    {
        Assert.That(TextOf("Pause/Head/Title"), Is.EqualTo("Utterance ends after silence of"));
        Assert.That(TextOf("Pause/Head/Value"), Is.EqualTo("1.00 s"));
        Assert.That((PauseSlider.lowValue, PauseSlider.value, PauseSlider.highValue), Is.EqualTo((0.25f, 1f, 3f)));
        Assert.That(Find("Pause/Head/Reset").tooltip, Is.EqualTo("Back to 1 s"));
    }

    [Test]
    public void DraggingThePauseSlider_SetsItInStepsAtOnce_WithoutSavingYet()
    {
        PauseSlider.value = 1.6f;

        Assert.That(pause.Seconds, Is.EqualTo(1.5f));
        Assert.That(PauseSlider.value, Is.EqualTo(1.5f));
        Assert.That(TextOf("Pause/Head/Value"), Is.EqualTo("1.50 s"));
        Assert.That(saves, Is.Zero);
    }

    // A real release reaches the slider's inner drag area, which stops it there.
    [Test]
    public async Task LettingGoOfThePauseSliderWithThePointer_Saves()
    {
        await LaidOut();
        var drag = PauseSlider.Q(className: "unity-base-slider__drag-container");
        var at = new Event { button = 0, mousePosition = drag.worldBound.center };

        at.type = EventType.MouseDown;
        using (var down = PointerDownEvent.GetPooled(at))
        {
            down.target = drag;
            drag.SendEvent(down);
        }
        at.type = EventType.MouseUp;
        using (var up = PointerUpEvent.GetPooled(at))
        {
            up.target = drag;
            drag.SendEvent(up);
        }

        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public void ThePauseResetButton_GoesBackToOneSecondAndSaves()
    {
        PauseSlider.value = 2.5f;

        TestUtil.Send<ClickEvent>(Find("Pause/Head/Reset"));

        Assert.That(pause.Seconds, Is.EqualTo(1f));
        Assert.That(PauseSlider.value, Is.EqualTo(1f));
        Assert.That(TextOf("Pause/Head/Value"), Is.EqualTo("1.00 s"));
        Assert.That(saves, Is.EqualTo(1));
    }

    [Test]
    public async Task TheCards_AreInTheOrderOfThePrototype()
    {
        await LaidOut();

        var tops = new[] { "Timeline", "Utterances", "Pause", "Microphone", "Numbers" }.Select(c => Bounds(c).yMin).ToList();

        Assert.That(tops, Is.Ordered.Ascending);
    }

    static float[] Level(float seconds, float level) => Enumerable.Repeat(level, (int)Math.Round(seconds * Rate)).ToArray();

    void Feed(params float[][] parts)
    {
        var samples = parts.SelectMany(p => p).ToArray();
        detector.Process(samples, samples.Length);
        tab.Refresh();
    }
}
