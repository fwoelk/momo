using System;
using System.Collections.Generic;

/// <summary>
/// How one reply of the agent was spoken, for the <c>speech_reports</c> field of the cue line (#140, ADR 0014, agent/AGENTS.md):
/// <see cref="Reply"/> names the reply by its opening words, <see cref="Outcome"/> is <c>done</c>, <c>failed</c> or
/// <c>interrupted</c>; <see cref="Spoken"/> is what was spoken (failed and interrupted only) and <see cref="Reason"/>
/// why it failed (failed only); both are null otherwise.
/// </summary>
public readonly struct SpeechReport
{
    /// <summary>The first <see cref="SpeechReports.OpeningWords"/> words of the reply, which name it.</summary>
    public string Reply { get; }
    /// <summary>"done", "failed" or "interrupted".</summary>
    public string Outcome { get; }
    /// <summary>What was spoken before the reply ended; null for a done reply.</summary>
    public string Spoken { get; }
    /// <summary>Why the reply failed, e.g. "timeout"; null unless it failed.</summary>
    public string Reason { get; }

    /// <summary>A report of a reply named by its opening words.</summary>
    public SpeechReport(string reply, string outcome, string spoken = null, string reason = null)
    {
        Reply = reply;
        Outcome = outcome;
        Spoken = spoken;
        Reason = reason;
    }
}

/// <summary>
/// The speech reports that wait for the next message to the agent (#140): one for every reply that was spoken since the
/// last message that went out, oldest first. <see cref="Take"/> hands them over with the message; <see cref="Return"/>
/// puts them back if that message was not sent, so a report is gone only once the agent has got it.
/// </summary>
public class SpeechReports
{
    /// <summary>How many words of a reply name it in its report.</summary>
    public const int OpeningWords = 6;

    List<SpeechReport> pending = new List<SpeechReport>();

    /// <summary>
    /// Adds the report of a reply that is over (done, failed or stopped); a reply that has no words is not reported.
    /// </summary>
    public void Add(string replyText, ISpokenReply spoken)
    {
        var opening = Opening(replyText);
        if (opening.Length == 0)
            return;
        pending.Add(spoken.Outcome switch
        {
            SpeechOutcome.Done => new SpeechReport(opening, "done"),
            SpeechOutcome.Failed => new SpeechReport(opening, "failed", spoken.SpokenSoFar, spoken.FailureReason),
            _ => new SpeechReport(opening, "interrupted", spoken.SpokenSoFar),
        });
    }

    /// <summary>The waiting reports, which are no longer waiting.</summary>
    public IReadOnlyList<SpeechReport> Take()
    {
        var taken = pending;
        pending = new List<SpeechReport>();
        return taken;
    }

    /// <summary>Puts reports that were taken but not sent back in front of the waiting ones.</summary>
    public void Return(IReadOnlyList<SpeechReport> reports)
    {
        if (reports.Count > 0)
            pending.InsertRange(0, reports);
    }

    static string Opening(string text)
    {
        var words = (text ?? "").Split((char[])null, OpeningWords + 1, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words, 0, Math.Min(words.Length, OpeningWords));
    }
}
