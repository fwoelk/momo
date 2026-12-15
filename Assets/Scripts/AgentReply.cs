using System;

/// <summary>How far a reply of the agent has come (<see cref="AgentReply"/>).</summary>
public enum ReplyState { Sending, Working, Done, Failed, Aborted }

/// <summary>
/// The agent's reply to one message, while it streams in and once it is over: the text so far, what the agent does
/// meanwhile, and how it ended (#49). <see cref="IAgentSession.Send"/> returns it; the agent session that streams it
/// calls the methods that change it, which raise <see cref="Changed"/>. Once over, it does not change any more.
/// </summary>
public class AgentReply
{
    /// <summary>The message goes to the agent until its run starts, then the agent works on it.</summary>
    public ReplyState State { get; private set; } = ReplyState.Sending;
    /// <summary>The reply so far, holding remarks included; the whole reply once it is done.</summary>
    public string Text { get; private set; } = "";
    /// <summary>What the agent does while it works on the reply.</summary>
    public AgentActivity Activity { get; private set; }
    /// <summary>Why the reply failed or was aborted; null otherwise.</summary>
    public string Error { get; private set; }
    /// <summary>Whether the reply is done, failed or aborted.</summary>
    public bool IsOver => State >= ReplyState.Done;

    /// <summary>Called whenever the state, the text or the activity changes.</summary>
    public event Action Changed;

    /// <summary>The agent's run for the message has started: it works on the reply, thinking.</summary>
    public void Start()
    {
        if (State != ReplyState.Sending)
            return;
        State = ReplyState.Working;
        Changed?.Invoke();
    }

    /// <summary>More of the reply has arrived: <paramref name="soFar"/> is all of it so far.</summary>
    public void Write(string soFar)
    {
        if (IsOver || soFar == Text)
            return;
        Text = soFar;
        Changed?.Invoke();
    }

    public void DoActivity(AgentActivity activity)
    {
        if (IsOver || activity == Activity)
            return;
        Activity = activity;
        Changed?.Invoke();
    }

    /// <summary>The reply is complete: <paramref name="text"/> is all of it.</summary>
    public void Finish(string text) => End(ReplyState.Done, text, null);

    /// <summary>The reply failed, after what has arrived of it.</summary>
    public void Fail(string error) => End(ReplyState.Failed, Text, error);

    /// <summary>The run was aborted, after what has arrived of the reply.</summary>
    public void Abort(string reason) => End(ReplyState.Aborted, Text, reason);

    void End(ReplyState state, string text, string error)
    {
        if (IsOver)
            return;
        State = state;
        Text = text ?? Text;
        Activity = AgentActivity.Thinking;
        Error = error;
        Changed?.Invoke();
    }
}
