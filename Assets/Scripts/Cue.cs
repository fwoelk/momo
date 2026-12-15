using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// Compact summary of one open workspace item for the <c>workspace</c> field of a <see cref="Cue"/> line (#220, ADR 0021).
/// Carries only logical identity (<see cref="Id"/> and <see cref="Title"/>), never 3D coordinates or spatial poses.
/// </summary>
public readonly struct WorkspaceCueItem
{
    /// <summary>Stable manifest identifier of the open workspace item.</summary>
    public string Id { get; }
    /// <summary>Human-readable title of the open workspace item.</summary>
    public string Title { get; }

    /// <summary>Creates a workspace cue summary with the item's manifest id and title.</summary>
    public WorkspaceCueItem(string id, string title)
    {
        Id = id;
        Title = title;
    }
}

/// <summary>Momo's current Mood for the <c>agent_mood</c> field of a <see cref="Cue"/> (#248): its nearest Plutchik category and its PAD point.</summary>
public readonly struct AgentMood
{
    /// <summary>The Plutchik category nearest to the Mood, whatever emotion model is displayed.</summary>
    public string Category { get; }
    /// <summary>The Pleasure axis of the Mood's PAD point.</summary>
    public float Pleasure { get; }
    /// <summary>The Arousal axis of the Mood's PAD point.</summary>
    public float Arousal { get; }
    /// <summary>The Dominance axis of the Mood's PAD point.</summary>
    public float Dominance { get; }

    /// <summary>Creates a mood with its category and PAD coordinates.</summary>
    public AgentMood(string category, float pleasure, float arousal, float dominance)
    {
        Category = category;
        Pleasure = pleasure;
        Arousal = arousal;
        Dominance = dominance;
    }
}

/// <summary>The running lesson for the <c>lesson</c> field of a <see cref="Cue"/> (#351, ADR 0028): its language and the user's CEFR level, as the agent reported them.</summary>
public sealed class LessonCue
{
    /// <summary>The lesson's language, e.g. "French".</summary>
    public string Language { get; }
    /// <summary>The user's CEFR level, e.g. "B2".</summary>
    public string Level { get; }

    /// <summary>Creates a lesson with its language and level.</summary>
    public LessonCue(string language, string level)
    {
        Language = language;
        Level = level;
    }
}

/// <summary>
/// The cue line that tells the agent what XR Claw knows besides what the user said (ADR 0014, ADR 0021, agent/AGENTS.md):
/// who is speaking, whether a conversation starts, which workspace items are open, which item the user points at or
/// looks at, how earlier replies were spoken, and the voice emotion recognized in the utterance. It is the first line of
/// every user message, <c>cue:</c> followed by one JSON object, e.g.
/// <c>cue: {"speaker":"Anna","conversation_start":"after 3 h"}</c>; the transcript follows on the next line. Only XR Claw
/// writes it, and it is never shown or spoken.
/// </summary>
public static class Cue
{
    const string Start = "cue: ";

    /// <summary>
    /// The message for <paramref name="transcript"/>: the cue line with the fields that are present, and the transcript
    /// below it. <paramref name="speaker"/> is e.g. "Anna", "Anna?", "unknown voice" or "guest"
    /// (<see cref="UserRecognition.SpeakerCue"/>); <paramref name="conversationStart"/> e.g. "after 3 h"
    /// (<see cref="ConversationStart"/>); <paramref name="workspace"/> the currently open shared workspace items
    /// (omitted when null or empty); <paramref name="pointingAt"/> and <paramref name="lookingAt"/> the manifest IDs of
    /// the workspace items targeted by ray/poke or gaze during the utterance (omitted when null or empty);
    /// <paramref name="speechReports"/> how the replies spoken since the last message came out (omitted when null or empty, #140);
    /// <paramref name="voiceEmotion"/> the voice emotion recognized in the utterance as a PAD point, rounded to 2 decimal places
    /// (omitted when null or any axis is non-finite, #45); <paramref name="agentMood"/> Momo's own Mood with the same rounding
    /// (omitted when not given or any axis is non-finite, #248); <paramref name="camera"/> whether the agent may take a look,
    /// serialized as <c>"on"</c> or <c>"off"</c> (#294, ADR 0025);
    /// <paramref name="lesson"/> the running lesson (omitted when null, #351, ADR 0028);
    /// <paramref name="spokenLanguage"/> the language Whisper detected in the utterance, only under STT Auto (omitted when null or empty, #363).
    /// </summary>
    public static string Message(
        string transcript,
        string speaker = null,
        string conversationStart = null,
        IReadOnlyList<WorkspaceCueItem> workspace = null,
        string pointingAt = null,
        string lookingAt = null,
        IReadOnlyList<SpeechReport> speechReports = null,
        VoiceAnalysisServer.Emotion voiceEmotion = null,
        AgentMood? agentMood = null,
        bool camera = false,
        string spokenLanguage = null,
        LessonCue lesson = null)
    {
        var cue = new JObject();
        if (speaker != null)
            cue["speaker"] = speaker;
        if (conversationStart != null)
            cue["conversation_start"] = conversationStart;
        if (!string.IsNullOrEmpty(spokenLanguage))
            cue["spoken_language"] = spokenLanguage;
        if (workspace != null && workspace.Count > 0)
        {
            var items = new JArray();
            for (var i = 0; i < workspace.Count; i++)
            {
                var item = workspace[i];
                if (string.IsNullOrEmpty(item.Id))
                    continue;
                items.Add(new JObject
                {
                    ["id"] = item.Id,
                    ["title"] = item.Title ?? "",
                });
            }
            if (items.Count > 0)
                cue["workspace"] = items;
        }
        if (!string.IsNullOrEmpty(pointingAt))
            cue["pointing_at"] = pointingAt;
        if (!string.IsNullOrEmpty(lookingAt))
            cue["looking_at"] = lookingAt;
        if (speechReports != null && speechReports.Count > 0)
        {
            var entries = new JArray();
            foreach (var report in speechReports)
            {
                var entry = new JObject { ["reply"] = report.Reply, ["outcome"] = report.Outcome };
                if (report.Spoken != null)
                    entry["spoken"] = report.Spoken;
                if (report.Reason != null)
                    entry["reason"] = report.Reason;
                entries.Add(entry);
            }
            cue["speech_reports"] = entries;
        }
        if (voiceEmotion != null
            && float.IsFinite(voiceEmotion.pleasure)
            && float.IsFinite(voiceEmotion.arousal)
            && float.IsFinite(voiceEmotion.dominance))
        {
            cue["voice_emotion"] = new JObject
            {
                ["pleasure"] = RoundAxis(voiceEmotion.pleasure),
                ["arousal"] = RoundAxis(voiceEmotion.arousal),
                ["dominance"] = RoundAxis(voiceEmotion.dominance),
            };
        }
        if (agentMood is AgentMood mood
            && !string.IsNullOrEmpty(mood.Category)
            && float.IsFinite(mood.Pleasure)
            && float.IsFinite(mood.Arousal)
            && float.IsFinite(mood.Dominance))
        {
            cue["agent_mood"] = new JObject
            {
                ["category"] = mood.Category,
                ["pleasure"] = RoundAxis(mood.Pleasure),
                ["arousal"] = RoundAxis(mood.Arousal),
                ["dominance"] = RoundAxis(mood.Dominance),
            };
        }
        if (lesson != null)
            cue["lesson"] = new JObject { ["language"] = lesson.Language, ["level"] = lesson.Level };
        cue["camera"] = camera ? "on" : "off";
        return Start + cue.ToString(Formatting.None) + "\n" + transcript;
    }

    // Avoids serializing IEEE-754 negative zero (-0.0) from small negative values such as -0.001f.
    static double RoundAxis(float value)
    {
        var rounded = Math.Round(value, 2);
        return rounded == 0 ? 0.0 : rounded;
    }

    /// <summary>
    /// Splits a user message into its cue and its transcript. Without a cue line, as in messages from before cues
    /// existed, the cue is null and the transcript is the whole message.
    /// </summary>
    public static (JObject cue, string transcript) Split(string message)
    {
        if (!message.StartsWith(Start))
            return (null, message);
        var end = message.IndexOf('\n');
        var line = end < 0 ? message : message.Substring(0, end);
        try
        {
            return (JObject.Parse(line.Substring(Start.Length)), end < 0 ? "" : message.Substring(end + 1));
        }
        catch (JsonException)
        {
            return (null, message);
        }
    }

    /// <summary>The name of whoever speaks in <paramref name="cue"/>, without a question mark; null if it names nobody.</summary>
    public static string SpeakerOf(JObject cue) => ((string)cue?["speaker"])?.TrimEnd('?').Trim();
}

/// <summary>
/// The value of the cue field <c>conversation_start</c>, which tells the agent a conversation starts, so it opens the
/// conversation instead of only answering (<see cref="Cue"/>, agent/AGENTS.md).
/// </summary>
public static class ConversationStart
{
    /// <summary>The value for the message sent by itself, without a transcript, when the application starts and nobody has spoken yet.</summary>
    public const string AppStarted = "app started";

    /// <summary>
    /// The value for a message after <paramref name="silence"/> since the last utterance or reply, from
    /// <paramref name="newUser"/> if another user has taken over, e.g. "Anna, after 3 h"; null if neither starts a
    /// conversation. The silence is rounded to minutes, hours or days.
    /// </summary>
    public static string Of(TimeSpan silence, TimeSpan threshold, string newUser = null)
    {
        var parts = new List<string>();
        if (newUser != null)
            parts.Add(newUser);
        if (silence >= threshold)
            parts.Add("after " + Duration(silence));
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    static string Duration(TimeSpan silence)
    {
        var minutes = Math.Max(1, (int)Math.Round(silence.TotalMinutes));
        if (minutes < 60)
            return $"{minutes} min";
        var hours = (int)Math.Round(silence.TotalHours);
        if (hours < 24)
            return $"{hours} h";
        var days = (int)Math.Round(silence.TotalDays);
        return days == 1 ? "1 day" : $"{days} days";
    }
}
