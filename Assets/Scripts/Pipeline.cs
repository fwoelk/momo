using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The conversation of the user and the agent as four stages joined by queues (GLOSSARY.md, #136, #299, docs/developers/pipeline.md):
/// Input (VAD) → Analysis (speech-to-text and voice analysis) → Agent (agent run) → Output (TTS). Each component works at its own pace, so the user can keep
/// talking while earlier utterances are still being transcribed, thought about or spoken. "Parallel" means independent
/// async work on Unity's main thread: <see cref="Update"/> only starts the work of every free component that has an entry
/// waiting. <see cref="ConversationCoordinator"/> creates it and calls <see cref="Update"/> every frame; the windows read
/// <see cref="Status"/> and <see cref="Log"/> and send commands here. It knows nothing of Unity's components.
/// <list type="bullet">
/// <item>The VAD gives every utterance a running number and puts it into <c>sttQueue</c> and <c>analysisQueue</c>, and
/// reserves its place in the order with an empty entry in <c>messageQueue</c>. Speech-to-text (text) and voice analysis (emotion
/// and who speaks, <see cref="UserRecognition"/>) write their results into that entry by number. The agent run takes the
/// oldest entry once it is complete, so the order of the utterances is kept; a slow analysis holds up the later ones. A
/// failed transcription, or an empty one, removes the entry; a failed analysis completes it without (speaker unknown,
/// no voice emotion).</item>
/// <item>Every message goes to the one agent session of all users with a cue line that is neither shown nor spoken
/// (<see cref="Cue"/>, ADR 0014, ADR 0021): it names the user, says whether a conversation starts
/// (<see cref="ConversationStart"/>), includes the recognized <c>voice_emotion</c> for analysed spoken utterances (#45),
/// and when shared workspace items are open includes the compact item list plus
/// utterance-time <c>pointing_at</c> and <c>looking_at</c> targets that dwelled for at least
/// <see cref="AttentionDwellSeconds"/> (0.25 s). At the start of the application the agent opens the conversation
/// by itself, after the last messages of the agent session are shown.</item>
/// <item>The agent run is one component (ADR 0015): the reply streams in, is shown as one growing entry of the log, and goes
/// on to <c>ttsQueue</c> as soon as the run starts. The TTS speaks it sentence by sentence while it streams in
/// (<see cref="ISpeechSynthesis.Reply"/>, issues #30, #53), after the waiting snippet; a holding remark before a tool is
/// simply the start of it. If the stream breaks, what was spoken stays spoken, and what was shown stays with an error
/// below it. While the run is in a tool, a complete message that waits is steered into the run (ADR 0016); otherwise it
/// waits for the run to end.</item>
/// <item>In voice mode, the default, all of the above applies. In text mode the user only types: nothing goes to speech
/// recognition or the voice analysis server, replies are not spoken, and every message is a guest's. A switch stops the agent's
/// voice, drops what waits to be spoken, transcribed or analysed, and a reply that arrives after it is not spoken; back in
/// voice mode the voice is unknown again.</item>
/// <item>A component that fails shows red in <see cref="Status"/> and drops its entry; the others carry on.</item>
/// </list>
/// </summary>
public class Pipeline : IDisposable
{
    /// <summary>The persona in agent/ (ADR 0011), as the log names it.</summary>
    public const string AgentName = "Momo";
    const int SpeechContextLength = 30;

    readonly IAgentSession agent;
    readonly ISpeechToText speechToText;
    readonly LessonLanguage lessonLanguage;   // switches the conversation language for a lesson (#353); may be null
    readonly SttSettings stt;   // takes the language detected for each utterance; may be null
    readonly IUtteranceSource utterances;
    readonly IVoiceAnalysis voiceAnalysis;
    readonly UtteranceLog utteranceLog;   // null without voice analysis (#236)
    readonly ISpeechSynthesis voice;
    readonly Func<DateTime> now;
    readonly TimeSpan conversationStartAfter;
    readonly int restoredMessages;
    readonly IUtteranceKeeper emptyTranscriptKeeper;
    readonly IWorkspaceCueSource workspace;
    readonly LookTaker lookTaker;   // only where there is a camera: the headset (#293, ADR 0025)

    readonly List<Utterance> sttQueue = new List<Utterance>();
    readonly List<Utterance> analysisQueue = new List<Utterance>();
    readonly List<Message> messageQueue = new List<Message>();
    readonly List<Answer> ttsQueue = new List<Answer>();

    /// <summary>Minimum continuous dwell time before pointing or gaze latches onto a workspace item during an utterance (#224).</summary>
    public const float AttentionDwellSeconds = 0.25f;

    InteractionMode mode;
    int lastId;
    bool listening, transcribing, analysing;
    AttentionDwell pointingDwell, lookingDwell;
    DateTime? lastActivity;   // time of the last message or reply; null before the first
    AgentRun run;   // the run in progress; null while the agent is free
    Speech speech;   // the answer being spoken; null while the voice is free
    readonly SpeechReports speechReports = new SpeechReports();   // how the replies were spoken, for the next message (#140)

    struct AttentionDwell
    {
        string candidate;
        float elapsed;

        public string Latched { get; private set; }

        public void Reset()
        {
            candidate = null;
            elapsed = 0f;
            Latched = null;
        }

        public void Sample(string target, float deltaSeconds)
        {
            if (string.IsNullOrEmpty(target))
            {
                candidate = null;
                elapsed = 0f;
                return;
            }
            if (target != candidate)
            {
                candidate = target;
                elapsed = 0f;
            }
            if (deltaSeconds > 0f)
                elapsed += deltaSeconds;
            if (elapsed >= AttentionDwellSeconds)
                Latched = candidate;
        }
    }

    // What the voice analysis server recognized in an utterance; Recognition is null if the analysis failed (user unknown, no voice emotion).
    class Analysis
    {
        public VoiceAnalysisServer.Recognition Recognition { get; }
        public float Seconds { get; }

        public Analysis(VoiceAnalysisServer.Recognition recognition, float seconds)
        {
            Recognition = recognition;
            Seconds = seconds;
        }
    }

    // An entry of the message queue: a message for the agent. A spoken one starts empty, reserving the place of its utterance,
    // and is complete when its text and its analysis are in; a typed one, and the opening of the conversation, are complete at once.
    class Message
    {
        public int Id { get; }
        public string Text { get; private set; }
        public Analysis Analysis { get; private set; }
        // The language Whisper detected in the utterance, only under STT Auto; null otherwise (#363).
        public string SpokenLanguage { get; private set; }
        public bool IsTyped { get; }
        // The agent opens the conversation by itself (no text, no user line in the log, no waiting snippet).
        public bool IsOpening { get; }
        // Manifest id of the workspace item pointed at during this utterance or typed message; null if none (#220, ADR 0021).
        public string PointingAt { get; }
        // Manifest id of the workspace item looked at during this utterance or typed message; null if none (#220, ADR 0021).
        public string LookingAt { get; }
        bool hasText, hasAnalysis;

        public bool IsComplete => hasText && hasAnalysis;

        public Message(int id, bool analysed, string pointingAt = null, string lookingAt = null)
        {
            Id = id;
            hasAnalysis = !analysed;
            PointingAt = pointingAt;
            LookingAt = lookingAt;
        }

        public Message(string text, bool opening, string pointingAt = null, string lookingAt = null)
        {
            Text = text;
            IsTyped = !opening;
            IsOpening = opening;
            PointingAt = pointingAt;
            LookingAt = lookingAt;
            hasText = hasAnalysis = true;
        }

        public void SetText(string text, string spokenLanguage = null)
        {
            Text = text;
            SpokenLanguage = spokenLanguage;
            hasText = true;
        }

        public void SetAnalysis(Analysis analysis)
        {
            Analysis = analysis;
            hasAnalysis = true;
        }
    }

    // The run of the agent for a message: its reply, and what the agent did last while it worked.
    class AgentRun
    {
        public AgentReply Reply;
        public AgentActivity Activity;
        public bool Started;
        public string Arrived = "";
        public ConversationLog.Entry Entry;   // the entry of the reply in the log
        public IReadOnlyList<SpeechReport> Reports;   // sent with the message, to go back if it is not sent
        public Answer Answer;   // the reply's entry of the TTS queue; null when the reply is not spoken
    }

    // An entry of the TTS queue: the agent's reply, which may still be streaming in, to be spoken.
    class Answer
    {
        public AgentReply Reply { get; }
        public bool WithWaitingSnippet { get; }
        public string Gesture;   // the head gesture held until the voice of the reply starts (#365); a later one replaces it

        public Answer(AgentReply reply, bool withWaitingSnippet)
        {
            Reply = reply;
            WithWaitingSnippet = withWaitingSnippet;
        }
    }

    class Speech
    {
        public Answer Answer;
        public ISpokenReply Spoken;
        public string Arrived = "";
        public bool Completed;
        public bool Started;   // the TTS shows busy from the first piece that plays, not while the agent still thinks
    }

    /// <param name="agent">The agent session.</param>
    /// <param name="speechToText">Transcribes utterances; null if there is no microphone to hear them.</param>
    /// <param name="utterances">Reports the user's utterances; null if there is no microphone.</param>
    /// <param name="voiceAnalysis">Recognizes emotion and user of every utterance; may be null.</param>
    /// <param name="voice">Speaks the replies; null if they are only shown.</param>
    /// <param name="now">The time now, in UTC.</param>
    /// <param name="conversationStartAfter">The silence since the last message or reply after which the next message starts a conversation.</param>
    /// <param name="restoredMessages">How many of the last messages of the agent session are shown at the start.</param>
    /// <param name="sequentialTurns">One turn at a time: nothing is heard or typed until the reply to the last message has been
    /// spoken, so no queue holds more than one entry.</param>
    /// <param name="emptyTranscriptKeeper">Keeps the utterances that are transcribed to nothing; may be null.</param>
    /// <param name="workspace">Supplies open shared workspace items and user pointing/gaze targets for cues; may be null (#220, ADR 0021).</param>
    /// <param name="affectLog">Records the affect engine's discrete events (#255); null keeps entries in memory only.</param>
    /// <param name="stt">Takes the language Whisper detects for each utterance (#361); may be null.</param>
    /// <param name="takeLook">Takes a look's picture on the headset; null where there is no camera, so no look is answered (#293, ADR 0025).</param>
    public Pipeline(IAgentSession agent, ISpeechToText speechToText, IUtteranceSource utterances, IVoiceAnalysis voiceAnalysis,
        ISpeechSynthesis voice, Func<DateTime> now, TimeSpan conversationStartAfter, int restoredMessages, bool sequentialTurns = false,
        IUtteranceKeeper emptyTranscriptKeeper = null, IWorkspaceCueSource workspace = null, AffectLog affectLog = null,
        Func<Awaitable<byte[]>> takeLook = null, SttSettings stt = null, LessonLanguage lessonLanguage = null)
    {
        this.stt = stt;
        this.lessonLanguage = lessonLanguage;
        SequentialTurns = sequentialTurns;
        this.agent = agent;
        this.speechToText = speechToText;
        this.utterances = utterances;
        this.voiceAnalysis = voiceAnalysis;
        this.voice = voice;
        this.now = now;
        this.conversationStartAfter = conversationStartAfter;
        this.restoredMessages = restoredMessages;
        this.emptyTranscriptKeeper = emptyTranscriptKeeper;
        this.workspace = workspace;
        AffectLog = affectLog ?? new AffectLog(null, now);
        UserRecognition = new UserRecognition(score => voiceAnalysis.ZoneOf(score), voiceAnalysis);
        UserRecognition.UserDeleted += AffectLog.Forget;   // a deleted user's name and words leave the affect log too (#255)
        if (voiceAnalysis != null)
        {
            utteranceLog = new UtteranceLog(voiceAnalysis, now, score => voiceAnalysis.ZoneOf(score));
            UserRecognition.Settled += utteranceLog.Settled;
            UserRecognition.Stored += utteranceLog.Stored;
        }
        agent.UserReported += OnUserReported;
        agent.EmotionReported += OnEmotionReported;
        agent.GestureRequested += OnGestureRequested;
        agent.LessonReported += OnLessonReported;
        if (takeLook != null)
            lookTaker = new LookTaker(agent, takeLook, Status, Log, () => Camera, now);
        if (utterances != null)
            utterances.UtteranceDetected += OnUtterance;
        Status.Changed += LogChange;
    }

    /// <summary>Stops following the agent session and the microphone, and asking for the stored users.</summary>
    public void Dispose()
    {
        FlushAllPendingResonances();
        UserRecognition.Dispose();
        lookTaker?.Dispose();
        agent.UserReported -= OnUserReported;
        agent.EmotionReported -= OnEmotionReported;
        agent.GestureRequested -= OnGestureRequested;
        agent.LessonReported -= OnLessonReported;
        if (utterances != null)
            utterances.UtteranceDetected -= OnUtterance;
        Status.Changed -= LogChange;
    }

    /// <summary>What the status window shows.</summary>
    public PipelineStatus Status { get; } = new PipelineStatus();

    /// <summary>What the chat window shows.</summary>
    public ConversationLog Log { get; } = new ConversationLog();

    /// <summary>Who the user is, and the speaker of their messages.</summary>
    public UserRecognition UserRecognition { get; }

    /// <summary>Called whenever a message goes to the agent from the user, spoken or typed.</summary>
    public event Action MessageSent;

    /// <summary>Momo's affect state; ticked every frame (Loop 1). The smiley's destination follows <see cref="AffectEngine.Current"/> (docs/adr/0022).</summary>
    public AffectEngine Affect { get; } = new AffectEngine(EmotionTranslations.Create(EmotionModel.Plutchik));

    /// <summary>Structured event log of the affect engine (#255), also read by the Affect log window (#256).</summary>
    public AffectLog AffectLog { get; }

    readonly Dictionary<int, AffectLogEntry> pendingResonances = new Dictionary<int, AffectLogEntry>();
    string lastMessageSpeaker;
    string lastMessageTranscript;

    /// <summary>Records the affect engine's initial state in <see cref="AffectLog"/> (#255), once saved settings have been applied.</summary>
    public void RecordAffectStart() => AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.StartKind));

    /// <summary>
    /// The Emotional reaction setting (#245, docs/adr/0022): On by default; saved in xrclaw.json and applied at the
    /// start (#264, <see cref="XrClawConfig.ApplyAffect"/>); it is the engine's <see cref="AffectEngine.Reacting"/> (#265).
    /// Off is the non-empathic control condition: the engine's clock runs on but nothing decays, it takes no
    /// <see cref="Impulse"/>, and Momo stays at her temperament unless the Affect tab sets the current emotion
    /// (<see cref="AffectEngine.Current"/>). Every later loop (voice emotion resonance, the agent's report, the
    /// <c>agent_mood</c> cue field) checks this before it touches <see cref="Affect"/>. A switch in either direction
    /// resets the engine to the temperament and is logged.
    /// </summary>
    public bool EmotionalReaction
    {
        get => Affect.Reacting;
        set
        {
            if (value == Affect.Reacting)
                return;
            var wasPaused = Affect.Paused;
            Affect.Reacting = value;
            AppLog.Log("Affect: emotional reaction " + (value ? "on" : "off"));
            AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.EmotionalReactionKind));
            if (wasPaused && !Affect.Paused)   // Off ends a pause: the clock runs again
                AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.ClockKind));
        }
    }

    /// <summary>An emotional impulse towards the PAD point <paramref name="target"/> with weight <paramref name="weight"/>, from <paramref name="source"/>; logged.</summary>
    public void Impulse(Vector3 target, float weight, string source, string category = null)
    {
        var applied = EmotionalReaction;
        if (!applied)
            AppLog.Log($"Affect: impulse from {source} ignored, emotional reaction is off");
        else
        {
            Affect.Impulse(target, weight);
            if (AppLog.LogEnabled)
                AppLog.Log($"Affect: impulse from {source} to ({target.x:0.00}, {target.y:0.00}, {target.z:0.00}) with weight {weight:0.00}; " +
                    $"current emotion ({Affect.Current.x:0.00}, {Affect.Current.y:0.00}, {Affect.Current.z:0.00}), mood {Affect.MoodCategory}");
        }
        var entry = AffectLog.Snapshot(Affect, AffectLog.ArtificialImpulseKind);
        entry.applied = applied;
        entry.reason = applied ? null : AffectLog.ReactionOffReason;
        entry.target = AffectLog.Pad(target);
        entry.weight = Mathf.Clamp01(weight);
        entry.source = source;
        entry.category = category;
        AffectLog.Record(entry);
    }

    /// <summary>
    /// Sends the mood and the current emotion to the temperament at once (the Affect tab's Reset, #263); logged.
    /// </summary>
    public void ResetAffect()
    {
        Affect.Reset();
        AppLog.Log("Affect: reset, mood and current emotion jump to the temperament");
        AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.ResetKind));
    }

    /// <summary>Pauses or resumes the affect engine's clock and logs the change (#255).</summary>
    public void SetAffectPaused(bool paused)
    {
        if (Affect.Paused == paused)
            return;
        Affect.Paused = paused;
        AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.ClockKind));
    }

    /// <summary>Logs the affect engine's current simulation speed once a slider drag finishes (#255).</summary>
    public void CommitAffectSpeed() => AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.ClockKind));

    /// <summary>Logs the affect engine's temperament once a slider drag or category pick finishes (#255).</summary>
    public void CommitTemperament() => AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.TemperamentKind));

    /// <summary>Logs the direct current emotion edit once a slider drag or category pick finishes while Emotional reaction is Off (#255).</summary>
    public void CommitCurrentEmotion() => AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.CurrentSetKind));

    /// <summary>Logs the affect engine's half-lives once a slider drag finishes (#255).</summary>
    public void CommitHalfLives() => AffectLog.Record(AffectLog.Snapshot(Affect, AffectLog.HalfLivesKind));

    /// <summary>
    /// Momo's last report_emotion that moved the affect state (the Affect tab's Automatic emotion impulse, #263): its category,
    /// its intensity and its target PAD point; null before the first.
    /// </summary>
    public (string category, float intensity, Vector3 target)? LastEmotionReport { get; private set; }

    /// <summary>Voice emotion of the last utterance with a transcript; null if there is none.</summary>
    public VoiceAnalysisServer.Emotion VoiceEmotion { get; private set; }
    /// <summary>Beginning of the sentence <see cref="VoiceEmotion"/> was recognized in.</summary>
    public string VoiceEmotionContext { get; private set; }
    /// <summary>What the voice analysis server recognized in the last utterance; null if there is none.</summary>
    public VoiceAnalysisServer.Recognition LastRecognition { get; private set; }
    /// <summary>The transcript of the last utterance whose speaker was decided from its recognition; null before one.</summary>
    public string LastRecognizedText { get; private set; }
    /// <summary>Length of the last utterance with a <see cref="LastRecognition"/>, in seconds.</summary>
    public float LastUtteranceSeconds { get; private set; }

    /// <summary>The seconds a mode switch waits for the pipeline to run empty, before it drops what is left.</summary>
    public const float SwitchTimeoutSeconds = 30;

    /// <summary>
    /// Voice or text mode; voice at the start. The modes exclude each other: the user speaks or types. A switch changes
    /// the mode at once, but <see cref="Switching"/> lasts until what is in the pipeline has been answered and spoken
    /// (<see cref="SwitchTimeoutSeconds"/> at most); only then the input of the new mode works. Voice mode makes the voice
    /// unknown again, as someone else may have taken over.
    /// </summary>
    public InteractionMode Mode
    {
        get => mode;
        set
        {
            if (value == mode)
                return;
            mode = value;
            AppLog.Log($"Pipeline: switch to {mode} mode triggered");
            if (listening)
            {
                listening = false;
                Status.Finish(PipelineComponent.Vad);
            }
            pointingDwell.Reset();
            lookingDwell.Reset();
            if (mode == InteractionMode.Voice)
                UserRecognition.Choose(null);
            Switching = true;
            switchSeconds = 0;
            AppLog.Log($"Pipeline: switching to {mode} mode, waiting for {Pending}");
        }
    }

    /// <summary>
    /// True after a mode switch until the pipeline has run empty: the microphone is closed, nothing can be typed or
    /// switched, and what was said before the switch is still answered and spoken.
    /// </summary>
    public bool Switching { get; private set; }

    float switchSeconds;

    /// <summary>With sequential turns: a turn is under way, from the first thing heard or typed to the last word spoken.</summary>
    public bool TurnRunning => SequentialTurns && !Drained;

    /// <summary>
    /// One turn at a time: nothing is heard or typed until the reply to the last message has been spoken. It can be
    /// changed at any time and takes effect at once.
    /// </summary>
    public bool SequentialTurns
    {
        get => sequentialTurns;
        set
        {
            if (value == sequentialTurns)
                return;
            sequentialTurns = value;
            AppLog.Log("Pipeline: sequential turns " + (value ? "on" : "off"));
        }
    }

    bool sequentialTurns;

    /// <summary>
    /// The Camera switch (#294, ADR 0025): On by default, so the agent may take looks where there is a camera. With it
    /// Off, the cue line tells the agent the camera is off and <see cref="LookTaker"/> answers every look with <c>off</c>.
    /// It can be changed at any time and takes effect at once.
    /// </summary>
    public bool Camera
    {
        get => cameraOn;
        set
        {
            if (value == cameraOn)
                return;
            cameraOn = value;
            AppLog.Log("Pipeline: camera " + (value ? "on" : "off"));
        }
    }

    bool cameraOn = true;

    /// <summary>Whether the microphone is closed and typing refused: a mode switch or, with sequential turns, a turn is under way.</summary>
    public bool InputClosed => Switching || TurnRunning;

    bool Drained => !transcribing && !analysing && sttQueue.Count == 0 && analysisQueue.Count == 0
        && messageQueue.Count == 0 && run == null && ttsQueue.Count == 0 && speech == null;

    string Pending => $"{sttQueue.Count + (transcribing ? 1 : 0)} to transcribe, {analysisQueue.Count + (analysing ? 1 : 0)} to analyse, "
        + $"{messageQueue.Count} messages, {(run != null ? 1 : 0)} agent run, {ttsQueue.Count + (speech != null ? 1 : 0)} answers to speak";

    // Ends a switch when the pipeline is empty, or drops what is left after the timeout.
    void FollowSwitch(float deltaSeconds)
    {
        if (!Switching)
            return;
        switchSeconds += deltaSeconds;
        if (!Drained)
        {
            if (switchSeconds < SwitchTimeoutSeconds)
                return;
            AppLog.Warn($"Pipeline: switch to {mode} mode timed out after {SwitchTimeoutSeconds:0} s; dropping {Pending}");
            Abandon();
        }
        Switching = false;
        AppLog.Log($"Pipeline: switch to {mode} mode finished after {switchSeconds:0.0} s");
    }

    // Drops everything that waits or runs; a transcription or analysis under way ends by itself.
    void Abandon()
    {
        sttQueue.Clear();
        analysisQueue.Clear();
        messageQueue.Clear();
        FlushAllPendingResonances();
        foreach (var answer in ttsQueue)
            ReleaseGesture(answer, false);
        ReleaseGesture(speech?.Answer, false);
        ttsQueue.Clear();
        voice?.Stop();
        if (speech != null)
        {
            if (speech.Spoken.Outcome == SpeechOutcome.Stopped)
                speechReports.Add(speech.Answer.Reply.Text, speech.Spoken);
            speech = null;
            Status.Finish(PipelineComponent.Tts);
        }
        if (run != null)
        {
            if (!run.Started)
                speechReports.Return(run.Reports);
            run.Reply.Changed -= Follow;
            run = null;
            Status.Finish(PipelineComponent.Agent);
            Status.SetActivity(AgentActivity.Thinking);
        }
    }

    /// <summary>
    /// Lists the stored users (<see cref="UserRecognition.Start"/>) and shows the last messages of the agent session,
    /// then lets the agent open the conversation by itself if <paramref name="openAtStart"/>.
    /// </summary>
    public async Awaitable StartAsync(bool openAtStart = false)
    {
        UserRecognition.Start();
        if (restoredMessages > 0)
            await ShowLastMessages();
        // Only after the last messages: the opening would otherwise be among them.
        if (openAtStart && lastActivity == null && run == null && messageQueue.Count == 0)
            messageQueue.Add(new Message("", opening: true));
    }

    // Shows how the conversation with the agent ended last time: its session outlives this application.
    async Awaitable ShowLastMessages()
    {
        try
        {
            var earlier = new List<ConversationLog.Entry>();
            foreach (var (role, speaker, text) in await agent.LastMessagesAsync(restoredMessages))
                earlier.Add(role == "user" ? new ConversationLog.Entry(speaker ?? "You", text)
                    : new ConversationLog.Entry(AgentName, SpokenText.ForDisplay(text)));
            Log.InsertAbove(earlier);
        }
        catch (Exception e)
        {
            AppLog.Warn("OpenClaw: the last messages could not be loaded: " + e.Message);
        }
    }

    /// <summary>Empties the log; the agent session stays, with what the agent remembers.</summary>
    public void Clear() => Log.Clear();

    /// <summary>Puts a typed message, trimmed, into the message queue; returns false if it is empty or the mode is being switched.</summary>
    public bool SendText(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return false;
        if (InputClosed)
        {
            AppLog.Log($"Pipeline: typed message refused, {(Switching ? "the mode is being switched" : "a turn is under way")}");
            return false;
        }
        messageQueue.Add(new Message(text, opening: false, pointingAt: workspace?.PointingAt, lookingAt: workspace?.LookingAt));
        AppLog.Log($"Pipeline: typed message of {text.Length} characters queued");
        return true;
    }

    /// <summary>Starts the work of every free component that has an entry waiting; call it every frame with the time since the last.</summary>
    public void Update(float deltaSeconds)
    {
        Affect.Tick(deltaSeconds);   // also while Off: the clock runs, the engine decides what decays
        FollowHearing(deltaSeconds);
        if (!transcribing && sttQueue.Count > 0)
        {
            var next = sttQueue[0];
            sttQueue.RemoveAt(0);
            _ = Transcribe(next);
        }
        if (!analysing && analysisQueue.Count > 0)
        {
            var next = analysisQueue[0];
            analysisQueue.RemoveAt(0);
            _ = Analyse(next);
        }
        if (messageQueue.Count > 0 && messageQueue[0].IsComplete)
        {
            if (run == null)
                StartRun();
            else if (run.Reply.IsOver == false && run.Activity != AgentActivity.Thinking)
                Steer();
        }
        FollowSpeech();
        FollowSwitch(deltaSeconds);
        Status.SetWaiting(PipelineComponent.SpeechToText, sttQueue.Count);
        Status.SetWaiting(PipelineComponent.VoiceAnalysis, analysisQueue.Count);
        Status.SetWaiting(PipelineComponent.Agent, messageQueue.Count(m => m.IsComplete));
        Status.SetWaiting(PipelineComponent.Tts, ttsQueue.Count);
        Status.Tick(deltaSeconds);
    }

    // VAD: busy while the user speaks, as the microphone reports it.
    // While speech is active, capture pointing/gaze targets that dwell for at least AttentionDwellSeconds
    // so brief sweeps do not latch (#224) while deliberate targets survive lowering a hand before STT finishes (#220).
    void FollowHearing(float deltaSeconds)
    {
        var hearing = utterances != null && mode == InteractionMode.Voice && utterances.State == ListeningState.HearingSpeech;
        if (hearing)
        {
            if (!listening)
            {
                listening = true;
                pointingDwell.Reset();
                lookingDwell.Reset();
                Status.Start(PipelineComponent.Vad);
            }
            SampleAttention(deltaSeconds);
            return;
        }
        if (!listening)
            return;
        listening = false;
        Status.Finish(PipelineComponent.Vad);
    }

    void SampleAttention(float deltaSeconds)
    {
        if (workspace == null)
            return;
        pointingDwell.Sample(workspace.PointingAt, deltaSeconds);
        lookingDwell.Sample(workspace.LookingAt, deltaSeconds);
    }

    // An utterance of the user (mono samples, -1..1): in voice mode only.
    void OnUtterance(float[] samples, int sampleRate)
    {
        if (mode != InteractionMode.Voice || InputClosed || speechToText == null)
        {
            pointingDwell.Reset();
            lookingDwell.Reset();
            AppLog.Log($"Pipeline: utterance ignored ({(mode != InteractionMode.Voice ? "text mode" : Switching ? "mode is being switched" : TurnRunning ? "a turn is under way" : "no speech recognition")})");
            return;
        }
        var pointingAt = pointingDwell.Latched;
        var lookingAt = lookingDwell.Latched;
        pointingDwell.Reset();
        lookingDwell.Reset();
        listening = false;
        Status.Finish(PipelineComponent.Vad);
        var utterance = new Utterance(++lastId, samples, sampleRate);
        sttQueue.Add(utterance);
        if (voiceAnalysis != null)
            analysisQueue.Add(utterance);
        messageQueue.Add(new Message(utterance.Id, analysed: voiceAnalysis != null, pointingAt: pointingAt, lookingAt: lookingAt));
        AppLog.Log($"Pipeline: utterance {utterance.Id} of {(float)samples.Length / sampleRate:0.0} s heard, queued for transcription{(voiceAnalysis != null ? " and analysis" : "")}");
    }

    async Awaitable Transcribe(Utterance utterance)
    {
        transcribing = true;
        Status.Start(PipelineComponent.SpeechToText);
        string text = null;
        string spokenLanguage = null;
        string error = null;
        try
        {
            var transcription = await speechToText.TranscribeAsync(utterance.Samples, utterance.SampleRate);
            text = transcription.Text;
            stt?.SetDetected(transcription.Language);
            if (stt?.Language == SttSettings.Auto)
                spokenLanguage = transcription.Language;
        }
        catch (Exception e)
        {
            error = e.Message;
            AppLog.Error("Speech recognition: " + e);
        }
        transcribing = false;
        // The entry is gone after a switch that timed out.
        var entry = messageQueue.Find(m => m.Id == utterance.Id);
        AppLog.Log($"Pipeline: transcript of utterance {utterance.Id}: {text?.Length ?? 0} characters, failed {error != null}");
        if (error != null)
        {
            Log.Add("Error", error);
            utterances?.History.SetTranscriptionFailed(utterance.Samples);
            Status.Fail(PipelineComponent.SpeechToText, PipelineStatus.TranscriptionFailed);
            messageQueue.Remove(entry);
            FlushResonance(utterance.Id, SpeakerForUncomposedUtterance(), "");
            return;
        }
        Status.Finish(PipelineComponent.SpeechToText);
        utterances?.History.SetTranscript(utterance.Samples, text);
        if (ISpeechToText.IsEmpty(text))
        {
            AppLog.Log("Pipeline: empty transcript, nothing is sent");
            Status.Note(PipelineStatus.NotUnderstood);
            emptyTranscriptKeeper?.Keep(utterance, text);   // (#167)
            messageQueue.Remove(entry);
            FlushResonance(utterance.Id, SpeakerForUncomposedUtterance(), "");
            return;
        }
        entry?.SetText(text, spokenLanguage);
        LogIfComplete(entry);
    }

    static void LogIfComplete(Message message)
    {
        if (message != null && message.IsComplete)
            AppLog.Log($"Pipeline: message of utterance {message.Id} is complete");
    }

    async Awaitable Analyse(Utterance utterance)
    {
        analysing = true;
        Status.Start(PipelineComponent.VoiceAnalysis);
        var seconds = (float)utterance.Samples.Length / utterance.SampleRate;
        VoiceAnalysisServer.Recognition recognition = null;
        try
        {
            recognition = await voiceAnalysis.RecognizeAsync(utterance.Samples, utterance.SampleRate);
        }
        catch (Exception e)
        {
            AppLog.Error("Voice analysis server: " + e.Message);
        }
        analysing = false;
        LastRecognition = recognition;
        LastUtteranceSeconds = seconds;
        var entry = messageQueue.Find(m => m.Id == utterance.Id);
        if (AppLog.LogEnabled)   // also for an empty transcript, to compare the two (#167)
            AppLog.Log($"Pipeline: analysis of utterance {utterance.Id} {(recognition != null ? "is in (" + FormatRecognition(recognition) + ")" : "failed, the message goes on without it")}");
        if (recognition == null)
            Status.Fail(PipelineComponent.VoiceAnalysis, PipelineStatus.AnalysisFailed);
        else
        {
            Status.Finish(PipelineComponent.VoiceAnalysis);
            Resonate(utterance.Id, recognition, hasPendingMessage: entry != null);
        }
        entry?.SetAnalysis(new Analysis(recognition, seconds));
        LogIfComplete(entry);
    }

    // Loop 2, the low road (#246, docs/adr/0022): the face leans towards a clearly emotional voice emotion at once.
    // Snapshots the affect log entry immediately and holds it until transcription/speaker resolution completes (#255).
    void Resonate(int utteranceId, VoiceAnalysisServer.Recognition recognition, bool hasPendingMessage)
    {
        var finite = float.IsFinite(recognition.pleasure) && float.IsFinite(recognition.arousal) && float.IsFinite(recognition.dominance);
        var u = finite ? new Vector3(recognition.pleasure, recognition.arousal, recognition.dominance) : Vector3.zero;
        bool applied = false;
        string reason = null;
        if (!EmotionalReaction)
        {
            reason = AffectLog.ReactionOffReason;
        }
        else if (!finite)
        {
            AppLog.Log("Affect: resonance with voice emotion, ignored (non-finite)");
            reason = AffectLog.NonFiniteReason;
        }
        else
        {
            applied = Affect.Resonate(u);
            if (!applied)
                reason = AffectLog.BelowThresholdReason;
            AppLog.Log($"Affect: resonance with voice emotion, norm {u.magnitude:0.00}, {(applied ? "applied" : "ignored")}");
        }
        var logEntry = AffectLog.Snapshot(Affect, AffectLog.ResonanceKind);
        logEntry.utteranceId = utteranceId;
        logEntry.applied = applied;
        logEntry.reason = reason;
        if (finite)
        {
            logEntry.voiceEmotion = AffectLog.Pad(u);
            logEntry.norm = u.magnitude;
        }
        if (hasPendingMessage)
            pendingResonances[utteranceId] = logEntry;
        else
        {
            logEntry.speaker = SpeakerForUncomposedUtterance();
            logEntry.transcript = "";
            AffectLog.Record(logEntry);
        }
    }

    void FlushResonance(int utteranceId, string speaker, string transcript)
    {
        if (!pendingResonances.Remove(utteranceId, out var entry))
            return;
        entry.speaker = speaker;
        entry.transcript = transcript ?? "";
        AffectLog.Record(entry);
    }

    void FlushAllPendingResonances()
    {
        if (pendingResonances.Count == 0)
            return;
        var speaker = SpeakerForUncomposedUtterance();
        foreach (var entry in pendingResonances.Values)
        {
            entry.speaker = speaker;
            entry.transcript = "";
            AffectLog.Record(entry);
        }
        pendingResonances.Clear();
    }

    static string NormalizeSpeaker(string speakerCue) =>
        speakerCue == UserRecognition.UnknownVoice ? AffectLog.UnknownSpeaker : speakerCue;

    string SpeakerForUncomposedUtterance() => NormalizeSpeaker(UserRecognition.SpeakerCue);

    static string FormatRecognition(VoiceAnalysisServer.Recognition r) =>
        $"pleasure {r.pleasure:0.00}, arousal {r.arousal:0.00}, dominance {r.dominance:0.00}, "
        + (r.matches != null && r.matches.Length > 0 ? $"best match {r.matches[0].user} {r.matches[0].score:0.00}" : "no match");

    bool SilenceIsLong => lastActivity is DateTime last && now() - last >= conversationStartAfter;

    // The agent takes the oldest message, which is complete.
    void StartRun()
    {
        var message = messageQueue[0];
        messageQueue.RemoveAt(0);
        var reports = speechReports.Take();
        var cue = Compose(message, reports);
        AppLog.Log($"Pipeline: sending the message to the agent, connected {agent.IsConnected}");
        var reply = agent.Send(cue);
        run = new AgentRun { Reply = reply, Reports = reports };
        Status.Start(PipelineComponent.Agent);
        Status.SetActivity(AgentActivity.Thinking);
        // A reply to a spoken message is spoken, and any reply in voice mode; the waiting snippet fills the wait for the reply of a message of the user.
        if (voice != null && Voiced(message))
        {
            run.Answer = new Answer(reply, withWaitingSnippet: !message.IsOpening);
            ttsQueue.Add(run.Answer);
        }
        reply.Changed += Follow;
        // The reply may be over already, if the message could not be sent.
        Follow();
    }

    // Words that come while the run is in a tool reach the agent at its next model call (ADR 0016, ADR 0015).
    void Steer()
    {
        var message = messageQueue[0];
        messageQueue.RemoveAt(0);
        AppLog.Log("Pipeline: steering a message into the run");
        var reports = speechReports.Take();
        var steered = agent.Send(Compose(message, reports));
        void Failed()
        {
            if (!steered.IsOver)
                return;
            steered.Changed -= Failed;
            if (steered.State != ReplyState.Done)
            {
                speechReports.Return(reports);
                Log.Add("Error", steered.Error);
                AppLog.Error("OpenClaw: a steered message failed: " + steered.Error);
            }
        }
        steered.Changed += Failed;
        Failed();
    }

    // What was said stays voiced after a switch to text mode; typed messages and the opening follow the mode.
    bool Voiced(Message message) => !message.IsTyped && !message.IsOpening || mode == InteractionMode.Voice;

    // Shows the message in the log and builds the text that goes to the agent: the cue line, then the words.
    string Compose(Message message, IReadOnlyList<SpeechReport> reports)
    {
        // On only on the headset with the Camera switch On in voice mode (#294, ADR 0025).
        var camera = lookTaker != null && cameraOn && mode == InteractionMode.Voice;
        if (message.IsOpening)
        {
            lastMessageSpeaker = null;
            lastMessageTranscript = null;
            return Cue.Message("", conversationStart: ConversationStart.AppStarted, workspace: workspace?.OpenItems, speechReports: reports,
                agentMood: CurrentMood(), camera: camera, lesson: lesson);
        }
        var voiced = Voiced(message);
        string newUser = null;
        // After a long silence a guest is an unknown voice again, whether or not the voice is recognized.
        if (voiced && SilenceIsLong)
            UserRecognition.AfterLongSilence();
        VoiceAnalysisServer.Emotion voiceEmotion = null;
        if (!message.IsTyped)
        {
            var recognition = message.Analysis?.Recognition;
            VoiceEmotion = recognition;
            voiceEmotion = recognition;
            if (recognition != null)
            {
                var before = UserRecognition.User;
                UserRecognition.Hear(recognition.matches, recognition.voiceprint, message.Analysis.Seconds);
                utteranceLog?.Heard(recognition, message.Analysis.Seconds, message.Text, UserRecognition.SpeakerCue);
                if (UserRecognition.User != null && UserRecognition.User != before)
                    newUser = UserRecognition.User;
                LastRecognizedText = message.Text;
                VoiceEmotionContext = message.Text.Length <= SpeechContextLength ? message.Text : message.Text.Substring(0, SpeechContextLength) + "...";
            }
        }
        var speakerCue = voiced ? UserRecognition.SpeakerCue : UserRecognition.Guest;
        var speaker = NormalizeSpeaker(speakerCue);
        if (!message.IsTyped)
            FlushResonance(message.Id, speaker, message.Text);
        lastMessageSpeaker = speaker;
        lastMessageTranscript = message.Text;
        var conversationStart = lastActivity is DateTime last
            ? ConversationStart.Of(now() - last, conversationStartAfter, newUser)
            : ConversationStart.Of(TimeSpan.Zero, TimeSpan.MaxValue, newUser);
        lastActivity = now();
        MessageSent?.Invoke();
        Log.Add(voiced ? UserRecognition.Speaker : UserRecognition.Guest, message.Text);
        return Cue.Message(
            message.Text,
            speakerCue,
            conversationStart,
            workspace?.OpenItems,
            message.PointingAt,
            message.LookingAt,
            reports,
            voiceEmotion,
            CurrentMood(),
            camera,
            message.SpokenLanguage,
            lesson);
    }

    // The lesson of the agent's last report_lesson start, for the lesson cue field until its end (#351, ADR 0028); not persisted,
    // so a new pipeline (a conversation hub restart) has none.
    LessonCue lesson;

    void OnLessonReported(string state, string language, string level)
    {
        lesson = state == "start" ? new LessonCue(language, level) : null;
        SwitchConversationLanguage(state == "start" ? language : null);
        AppLog.Log(lesson != null ? $"Lesson: start {language} {level}" : "Lesson: end");
    }

    // A lesson start sets the conversation language to the lesson's, its end restores the remembered one (#353, ADR 0028);
    // the chat window says so when it changed.
    void SwitchConversationLanguage(string lessonLanguageName)
    {
        if (lessonLanguage == null || stt == null)
            return;
        var before = stt.Language;
        if (lessonLanguageName != null)
            lessonLanguage.Start(lessonLanguageName);
        else
            lessonLanguage.End();
        if (stt.Language != before)
            Log.Add(LessonWho, lessonLanguageName != null ? LanguageForTheLesson(stt.Language) : LanguageAgain(stt.Language));
    }

    /// <summary>The chat window's name for the lines about a lesson.</summary>
    public const string LessonWho = "Lesson";

    /// <summary>The chat line when a lesson start has changed the conversation language to <paramref name="language"/>.</summary>
    public static string LanguageForTheLesson(string language) => $"The conversation language is {language} for the lesson.";

    /// <summary>The chat line when a lesson end has restored the conversation language <paramref name="language"/>.</summary>
    public static string LanguageAgain(string language) => $"The conversation language is {language} again.";

    // Momo's Mood for the agent_mood cue field; none while Emotional reaction is Off (#248).
    AgentMood? CurrentMood()
    {
        if (!EmotionalReaction)
            return null;
        var m = Affect.Mood;
        return new AgentMood(Affect.MoodCategory, m.x, m.y, m.z);
    }

    // Shows the reply while it streams, and ends the run.
    void Follow()
    {
        var reply = run.Reply;
        if (reply.Text != run.Arrived)
        {
            run.Arrived = reply.Text;
            if (!string.IsNullOrWhiteSpace(reply.Text))
            {
                if (run.Entry == null)
                    run.Entry = Log.Add(AgentName, "");
                Log.Grow(run.Entry, SpokenText.ForDisplay(reply.Text));
            }
        }
        if (!reply.IsOver)
        {
            run.Activity = reply.Activity;
            // The run has started: the agent got the message, and works on it.
            run.Started |= reply.State == ReplyState.Working;
            Status.SetActivity(reply.Activity);
            return;
        }
        reply.Changed -= Follow;
        if (reply.State == ReplyState.Done)
        {
            lastActivity = now();
            AppLog.Log($"Pipeline: the agent's reply is complete, {reply.Text.Length} characters");
            Status.Finish(PipelineComponent.Agent);
            Status.SetActivity(AgentActivity.Thinking);
        }
        else
        {
            // What was shown and spoken stays, with the error below it.
            Log.Add("Error", reply.Error);
            if (!run.Started)
                speechReports.Return(run.Reports);   // better to tell the agent twice than never
            AppLog.Error($"OpenClaw: the agent's reply failed ({(run.Started ? run.Activity.ToString() : "sending")}): {reply.Error}");
            Status.Fail(PipelineComponent.Agent, !run.Started ? PipelineStatus.SendingFailed : run.Activity switch
            {
                AgentActivity.LookingUp => PipelineStatus.WorkingFailed,
                AgentActivity.Remembering => PipelineStatus.RememberingFailed,
                _ => PipelineStatus.ThinkingFailed,
            });
        }
        run = null;
    }

    // TTS: the voice speaks the reply of the oldest answer while it streams in, then the next one.
    void FollowSpeech()
    {
        if (speech == null)
        {
            if (ttsQueue.Count == 0)
                return;
            var answer = ttsQueue[0];
            ttsQueue.RemoveAt(0);
            speech = new Speech { Answer = answer, Spoken = voice.Reply(answer.WithWaitingSnippet) };
        }
        var reply = speech.Answer.Reply;
        if (reply.Text != speech.Arrived)
        {
            speech.Arrived = reply.Text;
            speech.Spoken.Arrived(reply.Text);
        }
        if (reply.IsOver && !speech.Completed)
        {
            speech.Completed = true;
            speech.Spoken.Complete();
        }
        var outcome = speech.Spoken.Outcome;
        if (!speech.Started && outcome != SpeechOutcome.Waiting)
        {
            speech.Started = true;
            Status.Start(PipelineComponent.Tts);
            // A reply that is over without a word to say plays it only when the agent finished it, not when it failed.
            ReleaseGesture(speech.Answer, outcome == SpeechOutcome.Speaking || (outcome == SpeechOutcome.Done && reply.State == ReplyState.Done));
        }
        if (outcome is SpeechOutcome.Done or SpeechOutcome.Failed or SpeechOutcome.Stopped)
            speechReports.Add(reply.Text, speech.Spoken);
        switch (outcome)
        {
            case SpeechOutcome.Done:
                AppLog.Log("Pipeline: the reply has been spoken in full");
                Status.Finish(PipelineComponent.Tts);
                break;
            case SpeechOutcome.Failed:
                AppLog.Error("Voice output: speaking the reply failed");
                Status.Fail(PipelineComponent.Tts, PipelineStatus.SpeakingFailed);
                break;
            case SpeechOutcome.Stopped:   // the user interrupted it
                AppLog.Log("Pipeline: the speech was interrupted by the user");
                Status.Fail(PipelineComponent.Tts, PipelineStatus.Interrupted);
                break;
            default:
                return;
        }
        speech = null;
    }

    // The agent has found out who speaks (introductions in agent/AGENTS.md).
    void OnUserReported(string name, bool consent) => UserRecognition.Introduce(name, consent);

    // The high road of Loop 3 (#247): the agent's report_emotion moves the current emotion and pulls the mood. Logged, ignored while Off.
    void OnEmotionReported(string category, float intensity)
    {
        var report = $"Affect: report_emotion {category} {intensity:0.00}";
        bool applied;
        string reason = null;
        bool hasTarget;
        Vector3 target;
        if (!EmotionalReaction)
        {
            AppLog.Log(report + " ignored, emotional reaction is off");
            applied = false;
            reason = AffectLog.ReactionOffReason;
            hasTarget = Affect.TryGetReportTarget(category, out target);
        }
        else
        {
            applied = Affect.Report(category, intensity, out target);
            hasTarget = applied;
            if (applied)
                LastEmotionReport = (category, intensity, target);
            else
                reason = AffectLog.UnknownCategoryReason;
            AppLog.Log(report);
        }
        var entry = AffectLog.Snapshot(Affect, AffectLog.AutomaticImpulseKind);
        entry.category = category;
        entry.intensity = intensity;
        entry.applied = applied;
        entry.reason = reason;
        if (hasTarget)
            entry.target = AffectLog.Pad(target);
        entry.speaker = lastMessageSpeaker;
        entry.transcript = lastMessageTranscript;
        AffectLog.Record(entry);
        if (EmotionalReaction)
            AffectChanged?.Invoke();
    }

    // The agent's head gesture (#7) belongs to its spoken reply (#365): it is held until the voice of the reply starts. One of a
    // reply that is not spoken, or whose voice has started or is over already, plays at once, and so does one while Emotional
    // reaction is Off, which ignores it.
    void OnGestureRequested(string name)
    {
        var answer = run?.Answer;
        var waiting = answer != null && (ttsQueue.Contains(answer) || (speech?.Answer == answer && !speech.Started));
        if (!waiting || !EmotionalReaction)
        {
            PlayGesture(name);
            return;
        }
        if (answer.Gesture != null)
            AppLog.Log($"Head gesture: {answer.Gesture} replaced by {name}");
        AppLog.Log($"Head gesture: {name} held until the reply is spoken");
        answer.Gesture = name;
    }

    // Plays the head gesture held for the reply when its voice has started, or when it has nothing to say; drops it when the
    // reply was cut off or failed before it was heard, or the queues were dropped.
    void ReleaseGesture(Answer answer, bool play)
    {
        if (answer?.Gesture == null)
            return;
        if (play)
            PlayGesture(answer.Gesture);
        else
            AppLog.Log($"Head gesture: {answer.Gesture} dropped, the reply was not spoken");
        answer.Gesture = null;
    }

    /// <summary>
    /// Plays a head gesture, such as "nod" (#7): the buttons of the Affect tab come here at once, the agent's tool <c>gesture</c>
    /// when the voice of its reply starts (#365), at once when the reply is not spoken or its voice has started; it is dropped
    /// when the reply is cut off or fails before it is heard. Logged, and ignored while Emotional reaction is Off, like the
    /// agent's emotion report. <see cref="GesturePlayed"/> says which.
    /// </summary>
    public void PlayGesture(string name)
    {
        if (!EmotionalReaction)
        {
            AppLog.Log($"Head gesture: {name} ignored, emotional reaction is off");
            return;
        }
        AppLog.Log($"Head gesture: {name}");
        GesturePlayed?.Invoke(name);
    }

    /// <summary>A head gesture is to be played, from <see cref="PlayGesture"/>; whoever shows it, the sphere, plays it.</summary>
    public event Action<string> GesturePlayed;

    /// <summary>Called after a signal of the agent (its emotion report) moved the affect state, so the smiley can head for it at once, before the reply's first sentence is spoken (#247).</summary>
    public event Action AffectChanged;

    string loggedStatus;

    // Logs the states and the status line whenever the status changes (log level LOG, #130, #124).
    void LogChange()
    {
        if (!AppLog.LogEnabled)
            return;
        var states = string.Join(", ", Enum.GetValues(typeof(PipelineComponent)).Cast<PipelineComponent>()
            .Select(s => $"{s} {Status.StateOf(s)}{(Status.WaitingBefore(s) > 0 ? " (" + Status.WaitingBefore(s) + " waiting)" : "")}"));
        var line = $"Pipeline: {states}; status \"{Status.Line.Text}\" ({(Status.Line.IsError ? "red" : "dim")})";
        if (line == loggedStatus)
            return;
        loggedStatus = line;
        AppLog.Log(line);
    }
}
