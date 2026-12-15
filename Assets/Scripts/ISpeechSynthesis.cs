/// <summary>The agent's voice as <see cref="Pipeline"/> uses it; <see cref="AgentVoice"/> is the real one.</summary>
public interface ISpeechSynthesis
{
    /// <summary>
    /// Starts to speak a reply, stopping the one spoken before; with <paramref name="withWaitingSnippet"/> a short
    /// recorded sound fills the wait for it.
    /// </summary>
    ISpokenReply Reply(bool withWaitingSnippet);

    /// <summary>Stops the waiting snippet and all speech: the reply being spoken ends as stopped.</summary>
    void Stop();
}

/// <summary>How far a <see cref="ISpokenReply"/> has come.</summary>
public enum SpeechOutcome { Waiting, Speaking, Done, Failed, Stopped }

/// <summary>
/// A reply the agent's voice speaks while it streams in (#30, #53): it is cut into pieces, each spoken as soon as it
/// has arrived, in the emotion taken from the smiley when the first piece arrives.
/// </summary>
public interface ISpokenReply
{
    /// <summary>
    /// Waiting until the first piece starts to play; speaking until the reply is complete and all of it has been
    /// played; done; failed if any piece failed to be synthesized; stopped if it was stopped before it was done.
    /// </summary>
    SpeechOutcome Outcome { get; }

    /// <summary>Every piece that has started to play, also one that was cut off, as it was spoken.</summary>
    string SpokenSoFar { get; }

    /// <summary>Why the reply failed (#140): "unreachable", "timeout" or "server error 500"; null unless it failed.</summary>
    string FailureReason { get; }

    /// <summary>Call with the reply so far whenever more of it has arrived; what can be spoken now is queued at once.</summary>
    void Arrived(string soFar);

    /// <summary>Call once the reply is complete: the rest of it is spoken.</summary>
    void Complete();

    /// <summary>Stops speaking this reply; it ends as stopped, unless it is over already.</summary>
    void Stop();
}
