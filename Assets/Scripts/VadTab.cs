using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The VAD tab of the <see cref="SettingsWindow"/> (#196): what <see cref="UtteranceDetector"/> does, from the
/// <see cref="VadHistory"/> of an <see cref="IUtteranceSource"/>, controls to reset the microphone (#237), and the silence that ends an
/// utterance (#373). In five cards:
/// <list type="bullet">
/// <item>A level meter, −80…0 dBFS, with the current level (red while it counts as speech) and a tick and label for the
/// maximum, mean and median of the background noise detection window, the background noise level and the speech threshold;
/// next to it a <see cref="VadTimeline"/> of the last 30 s. The title says how much of the window is filled, and a line below
/// says when the timeline is paused (muted, text mode, no microphone).</item>
/// <item>The last <see cref="VadHistory.KeptUtterances"/> utterances, the most recent on top: a button that plays the audio as it was sent to speech
/// recognition, the number, the start of the transcript or [empty], and the time, length, how it ended and the level.</item>
/// <item>A slider for <see cref="PauseSettings.Seconds"/>, its value and a button back to the default. A change applies at once,
/// and is saved when the slider is let go.</item>
/// <item>The microphone controls (#237): an Automatic reopen toggle for the stuck-cursor watchdog
/// and two manual reset buttons (Reopen, Reset audio sys), in one row.</item>
/// <item>The numbers: the speech threshold, "at minimum" when it is the fixed minimum; the background noise level; how many
/// frames of the window are digital silence.</item>
/// </list>
/// It draws only while it is shown: <see cref="Refresh"/> is called for the open tab only.
/// It is drawn in the panel of the settings window (#280): its page "Vad" is in <c>SettingsWindow.uxml</c>, the five rows written out
/// there, with the hints as tooltips; the tab finds its elements by name and binds each new tree of the panel again.
/// </summary>
public class VadTab
{
    /// <summary>What the numbers say before the first frame, when there is no speech threshold yet.</summary>
    public const string NoValueYet = "no value yet";
    /// <summary>Said of a speech threshold that is the fixed minimum.</summary>
    public const string AtMinimum = "at minimum";
    /// <summary>What the tab says in text mode.</summary>
    public const string MicrophoneOffInTextMode = "Off in text mode";
    /// <summary>What the line under the timeline says while the microphone is muted.</summary>
    public const string MutedTimeline = "Muted · timeline paused";
    /// <summary>What the numbers say while the microphone is muted.</summary>
    public const string MutedNumbers = "Muted · paused";
    /// <summary>The transcript of an utterance that speech recognition has not returned yet.</summary>
    public const string Transcribing = "…";
    /// <summary>The transcript of an utterance that speech recognition returned empty.</summary>
    public const string Empty = "[empty]";
    /// <summary>The transcript of an utterance for which speech recognition failed.</summary>
    public const string Failed = "[failed]";
    /// <summary>The title of the card of the meter and the timeline.</summary>
    public static readonly string TimelineTitle = $"Last {VadHistory.TimelineSeconds:0} s";
    const int TranscriptChars = 30;
    /// <summary>The peak of the played audio; Momo's voice is about as loud.</summary>
    public const float PlayPeak = 0.9f;
    /// <summary>How long after muting the microphone a replay starts, in seconds: closing it can interrupt the audio output for a moment.</summary>
    public const float PlayDelay = 1.5f;
    /// <summary>How long after a replay the microphone stays muted, in seconds.</summary>
    public const float PlayTail = 0.3f;

    /// <summary>The names the tab looks up in the UXML: its page, the meter and the timeline in it.</summary>
    public const string PageName = "Vad", MeterPath = "Timeline/Plot/Meter", TimelinePath = "Timeline/Plot/Timeline";
    /// <summary>The names of the ticks and their labels on the meter, in the order of <see cref="MeterTick"/>: "TickMax", "LabelMax", ….</summary>
    public static readonly string[] TickNames = { "Max", "Mean", "Median", "Noise", "Speech" };
    /// <summary>The other elements the tab looks up in its page.</summary>
    public static string[] ElementPaths => new[]
        {
            "Timeline/Title", "Timeline/State", MeterPath, MeterPath + "/Fill", MeterPath + "/Unit", TimelinePath, "Numbers/Body",
            "Pause/Head/Title", "Pause/Head/Value", "Pause/Head/Reset", "Pause/SliderRow/Slider",
            "Microphone/Controls/AutoReopen", "Microphone/Controls/Reopen", "Microphone/Controls/ResetAudio",
        }
        .Concat(TickNames.SelectMany(t => new[] { MeterPath + "/Tick" + t, MeterPath + "/Label" + t }))
        .Concat(Enumerable.Range(0, VadHistory.KeptUtterances).SelectMany(i =>
            new[] { "Play", "Number", "Title", "Detail" }.Select(e => RowPath(i) + "/" + e)))
        .ToArray();

    /// <summary>The path of row <paramref name="index"/> of the last utterances, the top one 0.</summary>
    public static string RowPath(int index) => "Utterances/Row" + index;

    /// <summary>The class of the Automatic reopen checkbox while it is on.</summary>
    public const string CheckedClass = "checkbox--on";

    /// <summary>How an utterance ended, as the list says it.</summary>
    public static string EndedBy(UtteranceEnd end) => end == UtteranceEnd.Pause ? "pause" : $"{UtteranceDetector.MaxSeconds:0} s cut";
    /// <summary>The title of the timeline card, with how much of the background noise detection window is filled.</summary>
    public static string TimelineTitleWithFill(float fillSeconds) =>
        $"{TimelineTitle} · background noise window {Format(fillSeconds, "0.0")}/{UtteranceDetector.BackgroundNoiseDetectionWindowSeconds:0} s";
    /// <summary>The level <paramref name="rms"/> as the tab writes it.</summary>
    public static string Dbfs(float rms) => Format(VadHistory.Decibels(rms), "0") + " dBFS";

    static string Format(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>The height of the meter's scale, in panel pixels: the timeline's plot, the plot (190) less the timeline's fill bar.</summary>
    public const float MeterHeight = 190 - VadTimeline.PlotBottom;
    const float LabelHeight = 14;

    readonly SettingsWindowView view;
    readonly IUtteranceSource utterances;
    readonly Func<bool> voiceMode;
    readonly Action stopAgentVoice;
    readonly AudioSource player;
    readonly PauseSettings pause;
    readonly Action save;
    bool playing, mutedBeforePlaying;
    float playingUntil;   // Time.realtimeSinceStartup

    // The elements of the tree bound now; null until one is.
    Label timelineTitle, state, numbers, unit;
    VadTimeline timeline;
    VisualElement meterFill, autoReopen;
    Label pauseValue;
    Slider pauseSlider;
    (VisualElement tick, Label label)[] ticks;   // by MeterTick
    UtteranceRow[] rows;

    // The ticks of the meter, in this order.
    enum MeterTick { Max, Mean, Median, BackgroundNoiseLevel, SpeechThreshold }
    static readonly string[] TickTexts = { "max", "mean", "median", "noise", "speech" };

    static float ValueOf(VadStats stats, MeterTick tick) => tick switch
    {
        MeterTick.Max => stats.Max,
        MeterTick.Mean => stats.Mean,
        MeterTick.Median => stats.Median,
        MeterTick.BackgroundNoiseLevel => stats.BackgroundNoiseLevel,
        _ => stats.SpeechThreshold,
    };

    class UtteranceRow
    {
        public VisualElement Root;
        public Label Number, Title, Detail;
    }

    /// <summary>
    /// Builds the tab into the page "Vad" of <paramref name="view"/>, and the player of the utterances into its GameObject.
    /// <paramref name="stopAgentVoice"/>, if given, stops active agent speech before an audio subsystem reset (#237).
    /// <paramref name="pause"/> is what the slider sets, and <paramref name="save"/> keeps it.
    /// </summary>
    public VadTab(SettingsWindowView view, IUtteranceSource utterances, Func<bool> voiceMode, Action stopAgentVoice = null,
        PauseSettings pause = null, Action save = null)
    {
        this.pause = pause ?? new PauseSettings();
        this.save = save;
        this.view = view;
        this.utterances = utterances;
        this.voiceMode = voiceMode;
        this.stopAgentVoice = stopAgentVoice;
        player = new GameObject("Player", typeof(AudioSource)).GetComponent<AudioSource>();
        player.transform.SetParent(view.transform, false);
        player.playOnAwake = false;
        player.spatialBlend = 0;
        view.Bound += Bind;
        if (view.Ready)
            Bind();
    }

    void Bind()
    {
        var page = view.Find(PageName);
        VisualElement Find(string path) => SettingsWindowView.FindIn(page, path);
        timelineTitle = (Label)Find("Timeline/Title");
        state = (Label)Find("Timeline/State");
        numbers = (Label)Find("Numbers/Body");
        timeline = (VadTimeline)Find(TimelinePath);
        var meter = Find(MeterPath);
        meterFill = SettingsWindowView.FindIn(meter, "Fill");
        unit = (Label)SettingsWindowView.FindIn(meter, "Unit");
        ticks = TickNames.Select(t => (SettingsWindowView.FindIn(meter, "Tick" + t), (Label)SettingsWindowView.FindIn(meter, "Label" + t))).ToArray();
        pauseValue = (Label)Find("Pause/Head/Value");
        pauseSlider = (Slider)Find("Pause/SliderRow/Slider");
        pauseSlider.lowValue = PauseSettings.Min;
        pauseSlider.highValue = PauseSettings.Max;
        pauseSlider.RegisterValueChangedCallback(change =>
        {
            pause.Set(change.newValue);
            ShowPause();
        });
        // Saved when the slider's drag area gives up the pointer: the release itself does not reach the slider.
        pauseSlider.RegisterCallback<PointerCaptureOutEvent>(_ => save?.Invoke());
        SettingsWindowView.OnClick(Find("Pause/Head/Reset"), () =>
        {
            pause.Reset();
            ShowPause();
            save?.Invoke();
        });
        autoReopen = Find("Microphone/Controls/AutoReopen");
        SettingsWindowView.OnClick(autoReopen, () =>
        {
            utterances.AutoReopen = !utterances.AutoReopen;
            ShowMicrophone();
        });
        SettingsWindowView.OnClick(Find("Microphone/Controls/Reopen"), () => utterances.Reopen());
        SettingsWindowView.OnClick(Find("Microphone/Controls/ResetAudio"), ResetAudioSystem);
        rows = Enumerable.Range(0, VadHistory.KeptUtterances).Select(i =>
        {
            var root = Find(RowPath(i));
            SettingsWindowView.OnClick(SettingsWindowView.FindIn(root, "Play"), () => Play(i));
            return new UtteranceRow
            {
                Root = root, Number = (Label)root.Q("Number"), Title = (Label)root.Q("Title"), Detail = (Label)root.Q("Detail"),
            };
        }).ToArray();
        Refresh();
    }

    /// <summary>Shows what has changed; call every frame while the tab is shown.</summary>
    public void Refresh()
    {
        if (playing && (!utterances.Muted || Time.realtimeSinceStartup >= playingUntil))   // opened by the user, or over
            Stop();
        if (timeline == null)
            return;
        var history = utterances.History;
        var stats = history.Stats;
        timelineTitle.text = TimelineTitleWithFill(stats.FillSeconds);
        var paused = !voiceMode() ? MicrophoneOffInTextMode
            : utterances.State == ListeningState.NoMicrophone ? StatusWindow.NoMicrophoneStatus
            : utterances.Muted ? MutedTimeline : "";
        state.text = paused;
        numbers.text = paused == MutedTimeline ? MutedNumbers : paused != "" ? paused : NumbersText(stats, history);
        timeline.Draw(history);
        ShowMeter(history, stats);
        ShowMicrophone();
        ShowRows(history);
        ShowPause();
    }

    void ShowPause()
    {
        pauseSlider.SetValueWithoutNotify(pause.Seconds);
        pauseValue.text = Format(pause.Seconds, "0.00") + " s";
        SettingsWindowView.EnableWhileUsable(pauseSlider);
    }

    void ShowMicrophone() => autoReopen.EnableInClassList(CheckedClass, utterances.AutoReopen);

    void ResetAudioSystem()
    {
        var unmuteAfter = playing && !mutedBeforePlaying;
        if (playing)
        {
            playing = false;
            player.Stop();
        }
        stopAgentVoice?.Invoke();
        utterances.ResetAudioSystem();
        // Restore unmuted state after ResetAudioSystem so no spurious Microphone.Start runs before AudioSettings.Reset (#237).
        if (unmuteAfter && utterances.Muted)
            utterances.Muted = false;
    }

    static string NumbersText(VadStats stats, VadHistory history)
    {
        var threshold = !stats.HasValue ? NoValueYet : Dbfs(stats.SpeechThreshold) + (stats.AtMinimum ? $" ({AtMinimum})" : "");
        var noise = stats.HasValue ? Dbfs(stats.BackgroundNoiseLevel) : NoValueYet;
        var window = Math.Min(history.Frames.Count, VadHistory.WindowFrames);
        return $"Speech threshold: {threshold}\nBackground noise level: {noise}\nDigital silence: {stats.DigitalSilenceFrames} of {window} frames";
    }

    // The fill, the ticks, their labels and the unit, at their levels on the meter's scale, from its bottom.
    void ShowMeter(VadHistory history, VadStats stats)
    {
        var frames = history.Frames;
        meterFill.style.height = VadTimeline.YOf(history.CurrentLevelDb, MeterHeight);
        meterFill.style.backgroundColor = frames.Count > 0 && frames[frames.Count - 1].Loud ? UiKit.Colors.LevelHot : UiKit.Colors.TextDim;
        var shown = Enum.GetValues(typeof(MeterTick)).Cast<MeterTick>()
            .Where(tick => stats.HasValue && !float.IsInfinity(ValueOf(stats, tick))).ToList();
        foreach (var (tick, label) in ticks)
            tick.style.display = label.style.display = DisplayStyle.None;
        // From the top; a label that would cover the one above moves down.
        var lowest = float.PositiveInfinity;
        var noiseLabelY = float.NaN;
        foreach (var shownTick in shown.OrderByDescending(t => ValueOf(stats, t)))
        {
            var db = VadHistory.Decibels(ValueOf(stats, shownTick));
            var y = VadTimeline.YOf(db, MeterHeight);
            var labelY = Mathf.Min(y, lowest - LabelHeight);
            lowest = labelY;
            var (tick, label) = ticks[(int)shownTick];
            tick.style.display = label.style.display = DisplayStyle.Flex;
            tick.style.bottom = y - 1;   // 2 high, its middle at y
            label.text = $"{TickTexts[(int)shownTick]} {Format(db, "0")}";
            label.style.bottom = labelY - LabelHeight / 2;
            if (shownTick == MeterTick.BackgroundNoiseLevel)
                noiseLabelY = labelY;
        }
        // The unit stands below the label of the background noise level.
        unit.style.display = float.IsNaN(noiseLabelY) ? DisplayStyle.None : DisplayStyle.Flex;
        if (!float.IsNaN(noiseLabelY))
            unit.style.bottom = noiseLabelY - LabelHeight - LabelHeight / 2;
    }

    void ShowRows(VadHistory history)
    {
        var records = history.Utterances;
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var active = i < records.Count;
            row.Root.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active)
                continue;
            var utterance = RecordOf(i);
            row.Number.text = "u" + utterance.Number;
            row.Title.text = TranscriptStart(utterance);
            row.Detail.text = $"{utterance.Time:HH:mm:ss} · {Format(utterance.Seconds, "0.0")} s · ended by {EndedBy(utterance.EndedBy)} · {Format(utterance.LevelDb, "0.0")} dBFS";
        }
    }

    static string TranscriptStart(UtteranceRecord utterance)
    {
        if (utterance.TranscriptionFailed)
            return Failed;
        if (utterance.Transcript == null)
            return Transcribing;
        if (utterance.IsEmpty)
            return Empty;
        var text = utterance.Transcript.Trim();
        return text.Length <= TranscriptChars ? text : text.Substring(0, TranscriptChars).TrimEnd() + "…";
    }

    /// <summary>An utterance is being replayed, so the microphone is muted by the tab.</summary>
    public bool IsPlaying => playing;

    /// <summary>
    /// Stops the replay of an utterance and gives the microphone back as it was; called when the tab is left. If the user
    /// has opened the microphone meanwhile (the mic button), it stays open: the click is not overwritten.
    /// </summary>
    public void Stop()
    {
        if (!playing)
            return;
        playing = false;
        player.Stop();
        if (utterances.Muted)
            utterances.Muted = mutedBeforePlaying;
    }

    // The recording is quiet next to Momo's voice, which is near full scale: it is raised to the same peak for playback,
    // by a constant factor, so its shape is kept. Silence stays silent.
    static float[] Louder(float[] samples)
    {
        var peak = samples.Length == 0 ? 0 : samples.Max(Math.Abs);
        if (peak <= 0)
            return samples;
        var gain = PlayPeak / peak;
        return samples.Select(s => s * gain).ToArray();
    }

    // Plays the audio as it was sent to speech recognition; nothing is written to disk. The microphone is muted
    // meanwhile, so the playback is not heard as an utterance of the user.
    void Play(int row)
    {
        var utterance = RecordOf(row);
        if (utterance == null)
            return;
        if (player.clip != null)
            UnityEngine.Object.Destroy(player.clip);
        var clip = AudioClip.Create("Utterance u" + utterance.Number, utterance.Samples.Length, 1, utterance.SampleRate, false);
        clip.SetData(Louder(utterance.Samples), 0);
        player.clip = clip;
        if (!playing)
        {
            mutedBeforePlaying = utterances.Muted;
            utterances.Muted = true;
            playing = true;
        }
        // Muting closes the microphone, which can interrupt the audio output for a moment: start a little later.
        player.PlayDelayed(PlayDelay);
        playingUntil = Time.realtimeSinceStartup + PlayDelay + clip.length + PlayTail;
        AppLog.Log($"VAD tab: playing utterance u{utterance.Number}, {utterance.Seconds:0.0} s, peak {utterance.Samples.Max(Math.Abs):0.000}");
    }

    // The utterance of a row: the top row is the newest; null where the row is empty.
    UtteranceRecord RecordOf(int row)
    {
        var records = utterances.History.Utterances;
        return row < records.Count ? records[records.Count - 1 - row] : null;
    }
}
