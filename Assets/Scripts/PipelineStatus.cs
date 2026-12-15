using System;

/// <summary>
/// What the status window shows of the conversation pipeline (#136): the state of each <see cref="PipelineComponent"/>, what the
/// agent does, how many entries wait in front of each component, and the status line. A read model: <see cref="Pipeline"/>
/// reports into it, the status window only reads. It knows nothing of Unity.
/// <list type="bullet">
/// <item>A component is <see cref="ComponentState.Busy"/> while it works, otherwise <see cref="ComponentState.Failed"/> for
/// <see cref="FailureSeconds"/> after a failure (<see cref="Tick"/> counts them), otherwise idle. Several components can be
/// busy at once. A component that next succeeds is no longer failed.</item>
/// <item><see cref="WaitingBefore"/> is the number of entries that wait for a component: for the agent run only the complete
/// messages (the incomplete ones wait for their transcript or analysis).</item>
/// <item>The status line says (1) an error, in red, with its cause in brackets; otherwise (2) a backlog, that is a queue
/// with more than one entry, naming the queue nearest the user's ear (<see cref="WaitingToBeSpoken"/>,
/// <see cref="WaitingForMomo"/>, <see cref="WaitingToBeTranscribed"/>, <see cref="WaitingToBeAnalysed"/>); otherwise it is
/// blank. A normal conversation leaves it blank.</item>
/// </list>
/// </summary>
public class PipelineStatus
{
    /// <summary>How long a failed component stays red, in seconds, unless it succeeds before.</summary>
    public const float FailureSeconds = 5;
    /// <summary>How long a note stays in the status line, in seconds.</summary>
    public const float NoteSeconds = 4;

    // What failed, with the cause in brackets.
    public const string TranscriptionFailed = "Transcription failed (STT error)";
    public const string AnalysisFailed = "Voice analysis failed (voice analysis server error)";
    public const string SendingFailed = "Agent failed (OpenClaw error)";
    public const string ThinkingFailed = "Thinking failed (LLM error)";
    public const string WorkingFailed = "Working failed (tool error)";
    public const string RememberingFailed = "Remembering failed (memory error)";
    public const string SpeakingFailed = "Voice output failed (TTS error)";
    public const string Interrupted = "Interrupted by user (TTS stopped)";

    // A note, in grey: not a failure.
    public const string NotUnderstood = "Not understood: nothing sent";

    // What is waiting, with the number in front.
    public const string WaitingToBeSpoken = "{0} waiting to be spoken";
    public const string WaitingForMomo = "{0} waiting for Momo";
    public const string WaitingToBeTranscribed = "{0} waiting to be transcribed";
    public const string WaitingToBeAnalysed = "{0} waiting to be analysed";

    static readonly int Components = Enum.GetValues(typeof(PipelineComponent)).Length;

    readonly bool[] busy = new bool[Components];
    readonly float[] failedFor = new float[Components];   // seconds the red has left; 0: not failed
    readonly string[] failure = new string[Components];
    readonly int[] waiting = new int[Components];
    readonly int[] failedAt = new int[Components];   // order of the failures, the latest is the highest
    int failures;
    string note;
    float noteFor;   // seconds the note has left; 0: none
    AgentActivity activity;

    /// <summary>Called whenever something the status window shows has changed.</summary>
    public event Action Changed;

    public ComponentState StateOf(PipelineComponent component) =>
        busy[(int)component] ? ComponentState.Busy : failedFor[(int)component] > 0 ? ComponentState.Failed : ComponentState.Idle;

    /// <summary>What the agent does in its run, also after it failed; thinking when it has not run.</summary>
    public AgentActivity Activity => activity;

    /// <summary>How many entries wait in front of a component; 0 for the VAD, which has no queue.</summary>
    public int WaitingBefore(PipelineComponent component) => waiting[(int)component];

    /// <summary>The status line: its text, and whether it is an error (shown in red).</summary>
    public (string Text, bool IsError) Line
    {
        get
        {
            var latest = -1;
            foreach (PipelineComponent component in Enum.GetValues(typeof(PipelineComponent)))
                if (failedFor[(int)component] > 0 && (latest < 0 || failedAt[(int)component] > failedAt[latest]))
                    latest = (int)component;
            if (latest >= 0)
                return (failure[latest], true);
            if (noteFor > 0)
                return (note, false);
            // Nearest the user's ear first.
            foreach (var (component, text) in Backlogs)
                if (waiting[(int)component] > 1)
                    return (string.Format(text, waiting[(int)component]), false);
            return ("", false);
        }
    }

    static readonly (PipelineComponent, string)[] Backlogs =
    {
        (PipelineComponent.Tts, WaitingToBeSpoken),
        (PipelineComponent.Agent, WaitingForMomo),
        (PipelineComponent.SpeechToText, WaitingToBeTranscribed),
        (PipelineComponent.VoiceAnalysis, WaitingToBeAnalysed),
    };

    /// <summary>Lets <paramref name="seconds"/> pass: a failed component that has been red long enough is grey again.</summary>
    public void Tick(float seconds)
    {
        var changed = false;
        if (noteFor > 0)
        {
            noteFor = Math.Max(0, noteFor - seconds);
            changed = noteFor == 0;
        }
        for (var i = 0; i < Components; i++)
        {
            if (failedFor[i] <= 0)
                continue;
            failedFor[i] = Math.Max(0, failedFor[i] - seconds);
            changed |= failedFor[i] == 0;
        }
        if (changed)
            Changed?.Invoke();
    }

    // What Pipeline reports.

    public void Start(PipelineComponent component) => Set(component, true, clearFailure: false);

    /// <summary>The component has done its work successfully: it is grey, and not failed any more.</summary>
    public void Finish(PipelineComponent component) => Set(component, false, clearFailure: true);

    /// <summary>The component failed: it is red for <see cref="FailureSeconds"/>, and the status line says <paramref name="text"/>.</summary>
    public void Fail(PipelineComponent component, string text)
    {
        var i = (int)component;
        busy[i] = false;
        failedFor[i] = FailureSeconds;
        failure[i] = text;
        failedAt[i] = ++failures;
        Changed?.Invoke();
    }

    /// <summary>The status line says <paramref name="text"/>, in grey, for <see cref="NoteSeconds"/>, unless something failed.</summary>
    public void Note(string text)
    {
        note = text;
        noteFor = NoteSeconds;
        Changed?.Invoke();
    }

    public void SetWaiting(PipelineComponent component, int count)
    {
        if (waiting[(int)component] == count)
            return;
        waiting[(int)component] = count;
        Changed?.Invoke();
    }

    public void SetActivity(AgentActivity value)
    {
        if (activity == value)
            return;
        activity = value;
        Changed?.Invoke();
    }

    void Set(PipelineComponent component, bool isBusy, bool clearFailure)
    {
        var i = (int)component;
        var changed = busy[i] != isBusy || (clearFailure && failedFor[i] > 0);
        busy[i] = isBusy;
        if (clearFailure)
            failedFor[i] = 0;
        if (changed)
            Changed?.Invoke();
    }
}
