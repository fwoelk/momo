using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>One line of the utterance log on the voice analysis server (#236): what was heard, who the client took the speaker to be, and the words.</summary>
[Serializable]
public class UtteranceLogRecord
{
    public string time;
    public float seconds;
    public float[] voiceprint;
    public UserRecognition.Match[] matches;
    /// <summary>The speaker of the cue at that moment: <c>Anna</c> or <c>Anna?</c>; for an unknown voice, the name it consented to.</summary>
    public string speaker;
    /// <summary>Where the best match lies against the thresholds: Sure, Unsure or Below.</summary>
    public string zone;
    /// <summary>The transcript.</summary>
    public string text;
}

/// <summary>
/// A store record of the utterance log (#206): the voiceprints the client added to a user's stored voiceprint, and those
/// its storing check rejected. Matched to the utterance records by their voiceprints.
/// </summary>
public class StoreLogRecord
{
    /// <summary>When the voiceprints were stored, in UTC, ISO 8601.</summary>
    public string time;
    /// <summary>Tells a store record from an utterance record, which has no kind.</summary>
    public string kind = "store";
    /// <summary>The user the voiceprints were stored under (named as in the utterance records, which a deletion matches).</summary>
    public string speaker;
    /// <summary>The voiceprints added to the user's voiceprint.</summary>
    public float[][] stored;
    /// <summary>The voiceprints the storing check rejected.</summary>
    public float[][] rejected;
}

/// <summary>
/// Sends the voiceprint, matches, speaker and words of utterances to the voice analysis server's log (#236), to evaluate
/// speaker recognition later. Nothing of an unknown voice is sent before its speaker consents: such records are held back,
/// and <see cref="Settled"/> sends them under the speaker's name, or drops them. Guests are not logged, nor are utterances
/// without words or whose analysis failed. Switched by <see cref="XrClawConfig.LogUtterances"/>.
/// </summary>
public class UtteranceLog
{
    readonly IVoiceAnalysis server;
    readonly Func<DateTime> now;
    readonly Func<float, UserRecognition.Zone> zoneOf;
    readonly List<UtteranceLogRecord> heldBack = new List<UtteranceLogRecord>();

    /// <param name="server">Where the records go.</param>
    /// <param name="now">The time now, in UTC.</param>
    /// <param name="zoneOf">Where a score lies against the thresholds.</param>
    public UtteranceLog(IVoiceAnalysis server, Func<DateTime> now, Func<float, UserRecognition.Zone> zoneOf)
    {
        this.server = server;
        this.now = now;
        this.zoneOf = zoneOf;
    }

    /// <summary>
    /// An utterance was analysed, transcribed and its speaker decided (<paramref name="speaker"/>, as in the cue). An unknown
    /// voice is held back; any other speaker ends the stretch of unknown voices, whose records are dropped.
    /// </summary>
    public void Heard(VoiceAnalysisServer.Recognition recognition, float seconds, string text, string speaker)
    {
        if (!XrClawConfig.Current.LogUtterances || speaker == UserRecognition.Guest || string.IsNullOrEmpty(text))
            return;
        var best = recognition.matches != null && recognition.matches.Length > 0 ? recognition.matches[0] : null;
        var record = new UtteranceLogRecord
        {
            time = now().ToString("o"),
            seconds = seconds,
            voiceprint = recognition.voiceprint,
            matches = recognition.matches ?? new UserRecognition.Match[0],
            speaker = speaker,
            zone = (best != null ? zoneOf(best.score) : UserRecognition.Zone.Below).ToString(),
            text = text,
        };
        if (speaker == UserRecognition.UnknownVoice)
        {
            heldBack.Add(record);
            return;
        }
        heldBack.Clear();
        Send(record);
    }

    /// <summary>The unknown voices got a user: the held back records go to them, or are dropped if <paramref name="user"/> is null (no consent).</summary>
    public void Settled(string user)
    {
        var records = heldBack.ToArray();
        heldBack.Clear();
        if (user == null)
            return;
        foreach (var record in records)
        {
            record.speaker = user;
            Send(record);
        }
    }

    /// <summary>Voiceprints were stored for <paramref name="user"/>, and others rejected (<see cref="UserRecognition.Stored"/>): logs a store record.</summary>
    public async void Stored(string user, IReadOnlyList<float[]> stored, IReadOnlyList<float[]> rejected)
    {
        if (!XrClawConfig.Current.LogUtterances)
            return;
        var record = new StoreLogRecord { time = now().ToString("o"), speaker = user, stored = stored.ToArray(), rejected = rejected.ToArray() };
        try
        {
            await server.LogAsync(record);
        }
        catch (Exception e)
        {
            AppLog.Warn("Voice analysis server: " + e.Message);
        }
    }

    async void Send(UtteranceLogRecord record)
    {
        try
        {
            await server.LogAsync(record);
        }
        catch (Exception e)
        {
            AppLog.Warn("Voice analysis server: " + e.Message);
        }
    }
}
