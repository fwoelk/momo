using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// The Affect log window (#256): lists the affect engine's events from <see cref="AffectLog"/>, newest first. Each event
/// has a line with its UTC time and what happened, and below it the temperament (T), mood (M) and current emotion (C)
/// after it. The window is a <see cref="WorkspaceItem"/> for its framing and handling only: it is not a shared workspace
/// document (ADR 0019), so it is not synced with the gateway, and it is open only while the user keeps it.
/// </summary>
public class AffectLogWindow
{
    public const string Title = "Affect log";
    public const string ItemType = "AFFECT_LOG";
    public const string NoEvents = "No events yet.";

    readonly AffectLog log;
    WorkspaceItem item;

    public AffectLogWindow(AffectLog log)
    {
        this.log = log;
    }

    // Unity's null: an item destroyed without Close() counts as closed.
    public bool IsOpen => item != null;

    /// <summary>Opens the window at the Left Flank, unless it is open already. It follows new events until it is closed.</summary>
    public void Open()
    {
        if (IsOpen)
            return;
        item = WorkspaceItem.SpawnLeftFlank(Title, Format(log.Entries), null, ItemType);
        item.OnClosed += OnClosed;
        log.Recorded -= OnRecorded;   // a window destroyed without Close() may still be subscribed
        log.Recorded += OnRecorded;
    }

    // Runs inside AffectLog.Record, before the event is written to file: it must not throw, or the file loses the event.
    void OnRecorded(AffectLogEntry _)
    {
        if (!IsOpen)
        {
            log.Recorded -= OnRecorded;
            return;
        }
        try
        {
            item.SetContent(Title, Format(log.Entries));
        }
        catch (Exception e)
        {
            AppLog.Warn($"Affect log window: could not update: {e.Message}");
        }
    }

    void OnClosed(WorkspaceItem _)
    {
        log.Recorded -= OnRecorded;
        item = null;
    }

    /// <summary>The text of the window: every entry, newest first, each with its time, what happened and the T, M and C after it.</summary>
    public static string Format(IReadOnlyList<AffectLogEntry> entries)
    {
        if (entries.Count == 0)
            return NoEvents;
        var text = new StringBuilder();
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var e = entries[i];
            text.Append(Time(e.time)).Append("  ").AppendLine(Describe(e));
            text.Append("      ").AppendLine(State(e));
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>The UTC time of an entry (ISO-8601, as in the log file) as HH:mm:ss.fZ; a time that does not parse is shown as it is.</summary>
    public static string Time(string time) =>
        DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.UtcDateTime.ToString("HH:mm:ss.f", CultureInfo.InvariantCulture) + "Z"
            : time ?? "-";

    static string Describe(AffectLogEntry e)
    {
        var parts = new List<string> { e.kind };
        if (e.speaker != null)
            parts.Add(e.speaker);
        if (e.category != null)
            parts.Add(e.intensity.HasValue ? $"{e.category} {Number(e.intensity.Value)}" : e.category);
        if (e.target != null)
            parts.Add("to " + Point(e.target));
        if (e.transcript != null)
            parts.Add("\"" + e.transcript.Replace("\r", " ").Replace("\n", " ") + "\"");
        if (e.reason != null)
            parts.Add("(" + e.reason + ")");
        return string.Join(" ", parts);
    }

    static string State(AffectLogEntry e) =>
        $"T {Point(e.temperament)}  M {Point(e.mood)}  C {Point(e.current)}";

    static string Point(float[] pad) =>
        pad == null || pad.Length < 3 ? "-" : $"({Number(pad[0])}, {Number(pad[1])}, {Number(pad[2])})";

    static string Number(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
