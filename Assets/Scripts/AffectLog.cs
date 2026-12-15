using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// One entry of the affect log (#255): a discrete event of the <see cref="AffectEngine"/> with UTC wall time, engine
/// clock, active parameters and the post-event temperament, mood and current emotion PAD points, plus event-specific fields.
/// Serialized as one JSONL line per event and kept in memory for the Affect log window (#256).
/// </summary>
public class AffectLogEntry
{
    /// <summary>UTC wall time of the event in ISO-8601 format.</summary>
    public string time;
    /// <summary>Affect engine clock in seconds when the event occurred.</summary>
    public double clock;
    /// <summary>Event kind (<see cref="AffectLog.StartKind"/>, <see cref="AffectLog.ResonanceKind"/>, etc.).</summary>
    public string kind;
    /// <summary>Whether Emotional reaction was On when the event occurred.</summary>
    public bool reacting;
    /// <summary>Post-event temperament PAD point [pleasure, arousal, dominance].</summary>
    public float[] temperament;
    /// <summary>Post-event mood PAD point [pleasure, arousal, dominance].</summary>
    public float[] mood;
    /// <summary>Post-event current emotion PAD point [pleasure, arousal, dominance].</summary>
    public float[] current;
    /// <summary>Active current emotion half-life in seconds.</summary>
    public float currentHalfLife;
    /// <summary>Active mood half-life in seconds.</summary>
    public float moodHalfLife;
    /// <summary>Active simulation speed multiplier.</summary>
    public float speed;
    /// <summary>Whether the engine clock was paused.</summary>
    public bool paused;

    /// <summary>For impulses and resonance: whether the input moved the affect state.</summary>
    public bool? applied;
    /// <summary>Why an input was ignored (<see cref="AffectLog.ReactionOffReason"/>, etc.); null when applied.</summary>
    public string reason;
    /// <summary>Pipeline utterance identifier for voice resonance events.</summary>
    public int? utteranceId;
    /// <summary>Speaker name, <c>guest</c>, or <c>unknown</c> for resonance and automatic emotion impulse events.</summary>
    public string speaker;
    /// <summary>Utterance or typed message transcript for resonance and automatic emotion impulse events.</summary>
    public string transcript;
    /// <summary>Recognized voice emotion PAD point [pleasure, arousal, dominance] for resonance events.</summary>
    public float[] voiceEmotion;
    /// <summary>Euclidean norm (distance from neutral) of <see cref="voiceEmotion"/>.</summary>
    public float? norm;
    /// <summary>Emotion category reported by Momo or picked in the Affect tab.</summary>
    public string category;
    /// <summary>Reported intensity (0..1) of an automatic emotion impulse.</summary>
    public float? intensity;
    /// <summary>Clamped weight (0..1) of an artificial impulse.</summary>
    public float? weight;
    /// <summary>Target PAD point [pleasure, arousal, dominance] of an impulse.</summary>
    public float[] target;
    /// <summary>Human-readable source label of an artificial impulse.</summary>
    public string source;
}

/// <summary>
/// Records the <see cref="AffectEngine"/>'s discrete events (#255): appends one JSONL line per event to
/// <c>affect-&lt;UTC time&gt;.jsonl</c> in the app's data folder (keeping the newest <see cref="MaxKeptFiles"/> runs) when
/// <see cref="XrClawConfig.LogAffect"/> is on, and keeps the newest <see cref="MaxInMemory"/> entries in memory for the
/// Affect log window (#256).
/// </summary>
public class AffectLog
{
    /// <summary>Maximum number of entries kept in memory.</summary>
    public const int MaxInMemory = 500;
    /// <summary>Maximum number of per-run <c>affect-*.jsonl</c> files kept in the data folder.</summary>
    public const int MaxKeptFiles = 50;
    /// <summary>Filename prefix of per-run affect log files.</summary>
    public const string FilePrefix = "affect-";
    /// <summary>Speaker value logged for an unrecognized voice.</summary>
    public const string UnknownSpeaker = "unknown";
    /// <summary>Speaker value that replaces the name of a deleted user (<see cref="Forget"/>); their transcripts are removed.</summary>
    public const string DeletedSpeaker = "deleted";

    /// <summary>Event kind for the initial state recorded at startup.</summary>
    public const string StartKind = "start";
    /// <summary>Event kind for Loop 2 voice emotion resonance.</summary>
    public const string ResonanceKind = "resonance";
    /// <summary>Event kind for Loop 3 automatic emotion impulse (<c>report_emotion</c>).</summary>
    public const string AutomaticImpulseKind = "automatic_impulse";
    /// <summary>Event kind for an artificial impulse fired from the Affect tab.</summary>
    public const string ArtificialImpulseKind = "artificial_impulse";
    /// <summary>Event kind for resetting mood and current emotion to the temperament.</summary>
    public const string ResetKind = "reset";
    /// <summary>Event kind for toggling Emotional reaction On or Off.</summary>
    public const string EmotionalReactionKind = "emotional_reaction";
    /// <summary>Event kind for setting the current emotion directly while Emotional reaction is Off.</summary>
    public const string CurrentSetKind = "current_set";
    /// <summary>Event kind for changing the temperament in the Affect tab.</summary>
    public const string TemperamentKind = "temperament";
    /// <summary>Event kind for changing the current emotion or mood half-life in the Affect tab.</summary>
    public const string HalfLivesKind = "half_lives";
    /// <summary>Event kind for pausing/resuming the engine clock or changing its simulation speed.</summary>
    public const string ClockKind = "clock";

    /// <summary>Ignore reason when Emotional reaction is Off.</summary>
    public const string ReactionOffReason = "reaction_off";
    /// <summary>Ignore reason when a voice emotion is closer to neutral than <see cref="AffectEngine.ResonanceThreshold"/>.</summary>
    public const string BelowThresholdReason = "below_threshold";
    /// <summary>Ignore reason when a voice emotion contains NaN or infinity.</summary>
    public const string NonFiniteReason = "non_finite";
    /// <summary>Ignore reason when <c>report_emotion</c> names an unknown category.</summary>
    public const string UnknownCategoryReason = "unknown_category";

    static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore,
    };

    readonly string folder;
    readonly Func<DateTime> now;
    readonly Func<bool> enabled;
    readonly List<AffectLogEntry> entries = new List<AffectLogEntry>();
    string filePath;
    bool pruned;

    /// <summary>Creates an affect log writing per-run JSONL files into <paramref name="folder"/> when <paramref name="enabled"/> is true.</summary>
    /// <param name="folder">Directory where <c>affect-*.jsonl</c> files are written; null keeps entries in memory only.</param>
    /// <param name="now">The time now, in UTC.</param>
    /// <param name="enabled">Whether file writing is enabled (defaults to true).</param>
    public AffectLog(string folder, Func<DateTime> now = null, Func<bool> enabled = null)
    {
        this.folder = folder;
        this.now = now ?? (() => DateTime.UtcNow);
        this.enabled = enabled ?? (() => true);
    }

    /// <summary>Entries kept in memory, oldest first, capped at <see cref="MaxInMemory"/>.</summary>
    public IReadOnlyList<AffectLogEntry> Entries => entries;

    /// <summary>Path of the JSONL file written in this run; null until the first file write.</summary>
    public string FilePath => filePath;

    /// <summary>Called whenever an entry is recorded.</summary>
    public event Action<AffectLogEntry> Recorded;

    /// <summary>Snapshots <paramref name="engine"/>'s current state and parameters into a new entry of <paramref name="kind"/>.</summary>
    public AffectLogEntry Snapshot(AffectEngine engine, string kind) => new AffectLogEntry
    {
        time = now().ToString("o"),
        clock = engine.Clock,
        kind = kind,
        reacting = engine.Reacting,
        temperament = Pad(engine.Temperament),
        mood = Pad(engine.Mood),
        current = Pad(engine.Current),
        currentHalfLife = engine.CurrentHalfLife,
        moodHalfLife = engine.MoodHalfLife,
        speed = engine.Speed,
        paused = engine.Paused,
    };

    /// <summary>Adds <paramref name="entry"/> to memory, notifies listeners, and appends it as JSONL if file logging is enabled.</summary>
    public void Record(AffectLogEntry entry)
    {
        if (entry == null)
            return;
        entries.Add(entry);
        if (entries.Count > MaxInMemory)
            entries.RemoveRange(0, entries.Count - MaxInMemory);
        Recorded?.Invoke(entry);
        if (string.IsNullOrEmpty(folder) || !enabled())
            return;
        WriteLine(entry);
    }

    /// <summary>
    /// Removes a deleted user from the log: in memory and in every <c>affect-*.jsonl</c> file of the folder (also with file
    /// logging off, for files of earlier runs) the speaker of their events becomes <see cref="DeletedSpeaker"/> and their
    /// transcript is dropped. The events and the engine states stay.
    /// </summary>
    public void Forget(string user)
    {
        if (string.IsNullOrEmpty(user))
            return;
        foreach (var entry in entries.Where(e => IsSpeaker(e.speaker, user)))
        {
            entry.speaker = DeletedSpeaker;
            entry.transcript = null;
        }
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return;
        foreach (var file in new DirectoryInfo(folder).GetFiles(FilePrefix + "*.jsonl"))
        {
            try
            {
                var lines = File.ReadAllLines(file.FullName);
                var changed = false;
                for (var i = 0; i < lines.Length; i++)
                {
                    if (!lines[i].Contains(user, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var json = JObject.Parse(lines[i]);
                    if (!IsSpeaker((string)json["speaker"], user))
                        continue;
                    json["speaker"] = DeletedSpeaker;
                    json.Remove("transcript");
                    lines[i] = json.ToString(Formatting.None);
                    changed = true;
                }
                if (!changed)
                    continue;
                var temp = file.FullName + ".tmp";
                File.WriteAllLines(temp, lines);
                File.Delete(file.FullName);
                File.Move(temp, file.FullName);
            }
            catch (Exception e)
            {
                AppLog.Warn($"Affect log: could not remove {user} from {file.Name}: {e.Message}");
            }
        }
    }

    static bool IsSpeaker(string speaker, string user) => string.Equals(speaker, user, StringComparison.OrdinalIgnoreCase);

    /// <summary>Converts a PAD point to a three-element array [pleasure, arousal, dominance].</summary>
    public static float[] Pad(Vector3 v) => new[] { v.x, v.y, v.z };

    void WriteLine(AffectLogEntry entry)
    {
        try
        {
            Directory.CreateDirectory(folder);
            if (filePath == null)
            {
                var start = now();
                var candidate = Path.Combine(folder, $"{FilePrefix}{start:yyyyMMdd-HHmmss}.jsonl");
                filePath = File.Exists(candidate)
                    ? Path.Combine(folder, $"{FilePrefix}{start:yyyyMMdd-HHmmss-fff}.jsonl")
                    : candidate;
            }
            File.AppendAllText(filePath, JsonConvert.SerializeObject(entry, JsonSettings) + "\n");
            if (!pruned)
            {
                pruned = true;
                Prune();
            }
        }
        catch (Exception e)
        {
            AppLog.Warn($"Affect log: could not write to {filePath ?? folder}: {e.Message}");
        }
    }

    void Prune()
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            var older = new DirectoryInfo(folder).GetFiles(FilePrefix + "*.jsonl")
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(MaxKeptFiles);
            foreach (var old in older)
                old.Delete();
        }
        catch (Exception e)
        {
            AppLog.Warn($"Affect log: could not remove old logs from {folder}: {e.Message}");
        }
    }
}
