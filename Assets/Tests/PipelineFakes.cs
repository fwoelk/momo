using System;
using System.Collections.Generic;
using UnityEngine;

// Stand-ins for what Pipeline talks to, so its tests decide what each one answers, and when.

/// <summary>The agent session: every message waits until the test starts, streams, completes or fails its reply.</summary>
class FakeAgentSession : IAgentSession
{
    public readonly List<string> Sent = new List<string>();
    /// <summary>The replies of every message sent, in order; the test methods act on the last one.</summary>
    public readonly List<AgentReply> Replies = new List<AgentReply>();
    /// <summary>The looks posted back: the tool call's id and the JPEG, null for a camera that is off.</summary>
    public readonly List<(string toolCallId, byte[] jpeg)> Looks = new List<(string, byte[])>();

    AgentReply reply;
    AwaitableCompletionSource<List<(string role, string speaker, string text)>> lastMessages;

    /// <summary>Whether a reply is awaited.</summary>
    public bool Waiting => reply != null && !reply.IsOver;

    public AgentReply Send(string message)
    {
        Sent.Add(message);
        reply = new AgentReply();
        Replies.Add(reply);
        return reply;
    }

    /// <summary>The agent's run for the last message starts.</summary>
    public void StartRun() => reply.Start();

    /// <summary>More of the reply has arrived: all of it so far.</summary>
    public void Stream(string soFar) => reply.Write(soFar);

    /// <summary>What the agent does in its run.</summary>
    public AgentActivity Activity { set => reply.DoActivity(value); }

    /// <summary>The reply is complete.</summary>
    public void Reply(string text)
    {
        reply.Write(text);
        reply.Finish(text);
    }

    /// <summary>The reply fails, after what has arrived of it.</summary>
    public void Fail(string error) => reply.Fail(error);

    public Awaitable<List<(string role, string speaker, string text)>> LastMessagesAsync(int count)
    {
        lastMessages = new AwaitableCompletionSource<List<(string role, string speaker, string text)>>();
        return lastMessages.Awaitable;
    }

    public void GiveLastMessages(params (string role, string speaker, string text)[] messages) =>
        lastMessages.SetResult(new List<(string role, string speaker, string text)>(messages));

    public void FailLastMessages() => lastMessages.SetException(new Exception("No gateway"));

    public bool IsConnected { get; private set; }

    public event Action<bool> ConnectionChanged;
    public event Action<string, bool> UserReported;
    public event Action<string, float> EmotionReported;
    public event Action<string> GestureRequested;
    public event Action<string, string, string> LessonReported;
#pragma warning disable 67
    public event Action<string> LookRequested;
    public event Action WorkspaceChanged;
    public event Action WorkspaceFilesChanged;
    public event Action<string, string, float> WorkspaceItemScrollRequested;
    public event Action<string, string> WorkspaceItemScrollQueried;
#pragma warning restore 67

    public void Connect(bool connected = true)
    {
        IsConnected = connected;
        ConnectionChanged?.Invoke(connected);
    }

    public void ReportUser(string name, bool consent) => UserReported?.Invoke(name, consent);
    public void ReportEmotion(string category, float intensity) => EmotionReported?.Invoke(category, intensity);
    public void RequestGesture(string name) => GestureRequested?.Invoke(name);
    public void ReportLesson(string state, string language = null, string level = null) => LessonReported?.Invoke(state, language, level);
    public void RequestLook(string toolCallId) => LookRequested?.Invoke(toolCallId);
    public void NotifyWorkspaceChanged() => WorkspaceChanged?.Invoke();
    public void NotifyWorkspaceFilesChanged() => WorkspaceFilesChanged?.Invoke();

    public Awaitable PostLookAsync(string toolCallId, byte[] jpeg)
    {
        Looks.Add((toolCallId, jpeg));
        var result = new AwaitableCompletionSource();
        result.SetResult();
        return result.Awaitable;
    }
}

/// <summary>Collects what the app logs at level LOG while it is alive, and restores the configuration when disposed.</summary>
class LoggedLines : IDisposable
{
    public readonly List<string> Lines = new List<string>();
    readonly XrClawConfig before = XrClawConfig.Current;

    public LoggedLines()
    {
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"LOG\" }", out _);
        Application.logMessageReceived += Capture;
    }

    void Capture(string text, string stackTrace, LogType type) => Lines.Add(text);

    public void Dispose()
    {
        Application.logMessageReceived -= Capture;
        XrClawConfig.Current = before;
    }
}

/// <summary>Remembers every utterance it is asked to keep.</summary>
class FakeUtteranceKeeper : IUtteranceKeeper
{
    public readonly List<(int id, int samples, string transcript)> Kept = new List<(int, int, string)>();

    public void Keep(Utterance utterance, string transcript) => Kept.Add((utterance.Id, utterance.Samples.Length, transcript));
}

/// <summary>
/// Speech recognition that returns <see cref="Transcript"/>, or throws if it is null; with <see cref="Holds"/> every
/// request waits for <see cref="Release()"/>, or for <see cref="ReleaseOldest"/> with a transcript of its own.
/// </summary>
class FakeTranscriber : ISpeechToText
{
    public string Transcript = "Hello Momo";
    public string Language;
    public bool Holds;
    public int Requests { get; private set; }
    readonly List<AwaitableCompletionSource<Transcription>> pending = new List<AwaitableCompletionSource<Transcription>>();

    public Awaitable<Transcription> TranscribeAsync(float[] samples, int sampleRate)
    {
        Requests++;
        var source = new AwaitableCompletionSource<Transcription>();
        pending.Add(source);
        if (!Holds)
            Release();
        return source.Awaitable;
    }

    /// <summary>Answers every request that waits with <see cref="Transcript"/>.</summary>
    public void Release()
    {
        while (pending.Count > 0)
            ReleaseOldest(Transcript);
    }

    /// <summary>Answers the oldest request that waits with <paramref name="transcript"/>, or fails it if that is null.</summary>
    public void ReleaseOldest(string transcript)
    {
        var source = pending[0];
        pending.RemoveAt(0);
        if (transcript != null)
            source.SetResult(new Transcription(transcript, Language));
        else
            source.SetException(new Exception("Whisper is down"));
    }
}

/// <summary>
/// Controllable workspace and user-attention cue source for <see cref="PipelineTests"/> (#220, ADR 0021).
/// </summary>
class FakeWorkspaceCueSource : IWorkspaceCueSource
{
    public List<WorkspaceCueItem> Items { get; } = new List<WorkspaceCueItem>();
    public IReadOnlyList<WorkspaceCueItem> OpenItems => Items;
    public string PointingAt { get; set; }
    public string LookingAt { get; set; }
}

/// <summary>
/// A voice analysis server that answers every utterance with <see cref="Recognition"/>, or fails if it is null. It keeps the
/// voiceprints stored with it, lists <see cref="Users"/> and deletes users; each of these fails while its flag is set.
/// With <see cref="HoldsStores"/>, storing waits for <see cref="ReleaseStores"/>.
/// </summary>
class FakeVoiceAnalysisServer : IVoiceAnalysis
{
    public VoiceAnalysisServer.Recognition Recognition = Recognized(0.9f, 0.8f, 0.7f);
    public int Requests { get; private set; }

    /// <summary>Every storing asked for: the user and how many voiceprints, in order.</summary>
    public readonly List<(string user, int voiceprints)> Stored = new List<(string, int)>();
    public bool StoreFails;
    public bool HoldsStores;
    readonly List<(AwaitableCompletionSource<int> result, string user)> heldStores = new List<(AwaitableCompletionSource<int>, string)>();

    public UserRecognition.StoredUser[] Users = new UserRecognition.StoredUser[0];
    public bool ListFails;
    public int ListRequests { get; private set; }

    public readonly List<string> Deleted = new List<string>();
    public bool DeleteFails;

    /// <summary>With this set, every recognition waits for <see cref="ReleaseOldest"/>.</summary>
    public bool HoldsRecognitions;
    readonly List<AwaitableCompletionSource<VoiceAnalysisServer.Recognition>> heldRecognitions = new List<AwaitableCompletionSource<VoiceAnalysisServer.Recognition>>();

    public Awaitable<VoiceAnalysisServer.Recognition> RecognizeAsync(float[] samples, int sampleRate)
    {
        Requests++;
        var result = new AwaitableCompletionSource<VoiceAnalysisServer.Recognition>();
        if (HoldsRecognitions)
            heldRecognitions.Add(result);
        else
            Answer(result, Recognition);
        return result.Awaitable;
    }

    /// <summary>Answers the oldest recognition that waits with <paramref name="recognition"/>, or fails it if that is null.</summary>
    public void ReleaseOldest(VoiceAnalysisServer.Recognition recognition)
    {
        var result = heldRecognitions[0];
        heldRecognitions.RemoveAt(0);
        Answer(result, recognition);
    }

    static void Answer(AwaitableCompletionSource<VoiceAnalysisServer.Recognition> result, VoiceAnalysisServer.Recognition recognition)
    {
        if (recognition != null)
            result.SetResult(recognition);
        else
            result.SetException(new Exception("Voice analysis server is down"));
    }

    public Awaitable<int> StoreAsync(string user, IEnumerable<float[]> voiceprints)
    {
        var n = new List<float[]>(voiceprints).Count;
        Stored.Add((user, n));
        var result = new AwaitableCompletionSource<int>();
        if (HoldsStores)
            heldStores.Add((result, user));
        else
            Answer(result, user);
        return result.Awaitable;
    }

    /// <summary>Answers the storing that waits, failing it if <see cref="StoreFails"/> is set.</summary>
    public void ReleaseStores()
    {
        foreach (var (result, user) in heldStores)
            Answer(result, user);
        heldStores.Clear();
    }

    // How many voiceprints the user has in all: as many as were stored, on top of those in Users.
    void Answer(AwaitableCompletionSource<int> result, string user)
    {
        if (StoreFails)
        {
            result.SetException(new Exception("Storing the voiceprints failed (502)"));
            return;
        }
        var count = 0;
        foreach (var stored in Users)
            if (stored.user == user)
                count += stored.count;
        foreach (var (u, n) in Stored)
            if (u == user)
                count += n;
        result.SetResult(count);
    }

    public Awaitable<UserRecognition.StoredUser[]> ListUsersAsync()
    {
        ListRequests++;
        var result = new AwaitableCompletionSource<UserRecognition.StoredUser[]>();
        if (ListFails)
            result.SetException(new Exception("Listing the stored users failed (501)"));
        else
            result.SetResult(Users);
        return result.Awaitable;
    }

    /// <summary>Deletes the user; returns the name as given.</summary>
    public Awaitable<string> DeleteAsync(string user)
    {
        var result = new AwaitableCompletionSource<string>();
        if (DeleteFails)
        {
            result.SetException(new Exception("Deleting " + user + " failed (502): deleting the user memory failed"));
            return result.Awaitable;
        }
        Deleted.Add(user);
        result.SetResult(user);
        return result.Awaitable;
    }

    /// <summary>Every record of the utterance log asked for, in order.</summary>
    public readonly List<UtteranceLogRecord> Logged = new List<UtteranceLogRecord>();
    /// <summary>Every store record of the utterance log asked for, in order (#206).</summary>
    public readonly List<StoreLogRecord> LoggedStores = new List<StoreLogRecord>();
    public bool LogFails;

    public Awaitable LogAsync(StoreLogRecord record)
    {
        LoggedStores.Add(record);
        var result = new AwaitableCompletionSource();
        result.SetResult();
        return result.Awaitable;
    }

    public Awaitable LogAsync(UtteranceLogRecord record)
    {
        var result = new AwaitableCompletionSource();
        if (LogFails)
            result.SetException(new Exception("Logging the utterance failed (502)"));
        else
        {
            Logged.Add(record);
            result.SetResult();
        }
        return result.Awaitable;
    }

    /// <summary>Stored users with their number of voiceprints.</summary>
    public static UserRecognition.StoredUser[] StoredUsers(params (string user, int count)[] users)
    {
        var result = new UserRecognition.StoredUser[users.Length];
        for (var i = 0; i < users.Length; i++)
            result[i] = new UserRecognition.StoredUser { user = users[i].user, count = users[i].count };
        return result;
    }

    // The default thresholds of VoiceAnalysisServer.
    public UserRecognition.Zone ZoneOf(float score) => score >= 0.44f ? UserRecognition.Zone.Sure : score >= 0.33f ? UserRecognition.Zone.Unsure : UserRecognition.Zone.Below;

    /// <summary>A recognition with the emotion, the voiceprint (0.6, 0.8) and the matches, highest first.</summary>
    public static VoiceAnalysisServer.Recognition Recognized(float pleasure, float arousal, float dominance, params (string user, float score)[] matches)
    {
        var result = new VoiceAnalysisServer.Recognition
        {
            pleasure = pleasure,
            arousal = arousal,
            dominance = dominance,
            voiceprint = new[] { 0.6f, 0.8f },
            matches = new UserRecognition.Match[matches.Length],
        };
        for (var i = 0; i < matches.Length; i++)
            result.matches[i] = new UserRecognition.Match { user = matches[i].user, score = matches[i].score };
        return result;
    }
}

/// <summary>The agent's voice: notes the replies it is asked to speak; the test sets how far each has come.</summary>
class FakeAgentVoice : ISpeechSynthesis
{
    public readonly List<FakeSpokenReply> Replies = new List<FakeSpokenReply>();
    public int Stopped { get; private set; }

    /// <summary>Stops the reply before, as the real voice does.</summary>
    public ISpokenReply Reply(bool withWaitingSnippet)
    {
        foreach (var before in Replies)
            before.Stop();
        var reply = new FakeSpokenReply(withWaitingSnippet);
        Replies.Add(reply);
        return reply;
    }

    public void Stop()
    {
        Stopped++;
        foreach (var reply in Replies)
            reply.Stop();
    }
}

/// <summary>A reply of the <see cref="FakeAgentVoice"/>: notes what arrived of it.</summary>
class FakeSpokenReply : ISpokenReply
{
    public readonly bool WithWaitingSnippet;
    public readonly List<string> Arrivals = new List<string>();
    public bool IsComplete { get; private set; }

    public FakeSpokenReply(bool withWaitingSnippet) => WithWaitingSnippet = withWaitingSnippet;

    public SpeechOutcome Outcome { get; set; }
    public string SpokenSoFar { get; set; } = "";
    public string FailureReason { get; set; }

    public void Arrived(string soFar) => Arrivals.Add(soFar);
    public void Complete() => IsComplete = true;

    public void Stop()
    {
        if (Outcome is SpeechOutcome.Waiting or SpeechOutcome.Speaking)
            Outcome = SpeechOutcome.Stopped;
    }
}
