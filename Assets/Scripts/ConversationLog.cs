using System;
using System.Collections.Generic;

/// <summary>
/// The chat log as the chat window shows it (#136): who said what, oldest first. The reply that streams in is one entry
/// that grows. A read model: <see cref="Pipeline"/> writes to it.
/// </summary>
public class ConversationLog
{
    /// <summary>A line of the log: who said it, and what.</summary>
    public class Entry
    {
        public string Who { get; }
        public string Text { get; internal set; }
        /// <summary>
        /// For a look (#293, ADR 0025): the JPEG the headset took, which the chat window shows as a thumbnail (#296);
        /// null for a message.
        /// </summary>
        public byte[] Look { get; internal set; }

        /// <summary>
        /// For a look (#296): when it was taken, in UTC, for the chat window's caption "Look · time"; default for a message.
        /// </summary>
        public DateTime At { get; internal set; }

        public Entry(string who, string text) { Who = who; Text = text; }

        /// <summary>Whether this entry is a look rather than a message.</summary>
        public bool IsLook => Look != null;
    }

    readonly List<Entry> entries = new List<Entry>();

    /// <summary>The log, oldest first.</summary>
    public IReadOnlyList<Entry> Entries => entries;

    /// <summary>Changes whenever the log does, also when an entry grows.</summary>
    public int Version { get; private set; }

    /// <summary>Called with every entry that is added.</summary>
    public event Action<Entry> Added;

    internal Entry Add(string who, string text)
    {
        var entry = new Entry(who, text);
        entries.Add(entry);
        Version++;
        Added?.Invoke(entry);
        return entry;
    }

    // The look appears in the log as soon as the headset has taken it, before the reply (#293, #296).
    internal Entry AddLook(byte[] jpeg, DateTime at)
    {
        var entry = new Entry("Look", "") { Look = jpeg, At = at };
        entries.Add(entry);
        Version++;
        Added?.Invoke(entry);
        return entry;
    }

    internal void Grow(Entry entry, string text)
    {
        entry.Text = text;
        Version++;
    }

    // Above what was said in the meantime.
    internal void InsertAbove(IEnumerable<Entry> earlier)
    {
        entries.InsertRange(0, earlier);
        Version++;
    }

    internal void Clear()
    {
        entries.Clear();
        Version++;
    }
}
