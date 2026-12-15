using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public class AffectLogWindowTests
{
    static AffectLogEntry Entry(string kind, double clock, float[] current) => new AffectLogEntry
    {
        kind = kind,
        clock = clock,
        time = new System.DateTime(2026, 11, 25, 14, 5, 6, System.DateTimeKind.Utc).AddSeconds(clock).ToString("o"),
        temperament = new[] { 0.5f, 0f, 0f },
        mood = new[] { 0.25f, 0f, 0f },
        current = current,
    };

    [Test]
    public void Format_EmptyLog_SaysNoEventsYet()
    {
        Assert.AreEqual(AffectLogWindow.NoEvents, AffectLogWindow.Format(new List<AffectLogEntry>()));
    }

    [Test]
    public void Format_ListsEventsNewestFirst()
    {
        var entries = new List<AffectLogEntry>
        {
            Entry(AffectLog.StartKind, 0, new[] { 0f, 0f, 0f }),
            Entry(AffectLog.ResetKind, 5, new[] { 0.5f, 0f, 0f }),
        };

        var lines = AffectLogWindow.Format(entries).Split('\n');

        StringAssert.Contains(AffectLog.ResetKind, lines[0]);
        StringAssert.Contains(AffectLog.StartKind, lines[2]);
    }

    [Test]
    public void Format_ShowsUtcTimeAndTMCAfterEachEvent()
    {
        var entries = new List<AffectLogEntry> { Entry(AffectLog.ResetKind, 65.5, new[] { 0.5f, 0f, 0f }) };

        var text = AffectLogWindow.Format(entries);

        StringAssert.StartsWith("14:06:11.5Z  reset", text);
        StringAssert.Contains("      T (0.50, 0.00, 0.00)  M (0.25, 0.00, 0.00)  C (0.50, 0.00, 0.00)", text);
    }

    [Test]
    public void Format_ResonanceShowsSpeakerTranscriptAndReason()
    {
        var entry = Entry(AffectLog.ResonanceKind, 2, new[] { 0f, 0f, 0f });
        entry.speaker = "guest";
        entry.transcript = "hello";
        entry.reason = AffectLog.BelowThresholdReason;

        var first = AffectLogWindow.Format(new List<AffectLogEntry> { entry }).Split('\n')[0];

        StringAssert.Contains("resonance guest \"hello\" (below_threshold)", first);
    }

    [Test]
    public void Time_FormatsTheUtcTimeOfAnEntry()
    {
        Assert.AreEqual("14:05:06.0Z", AffectLogWindow.Time("2026-11-25T14:05:06.0000000Z"));
        Assert.AreEqual("13:05:06.5Z", AffectLogWindow.Time("2026-11-25T14:05:06.5000000+01:00"), "converted to UTC");
        Assert.AreEqual("-", AffectLogWindow.Time(null));
    }

    [Test]
    public void Format_TranscriptWithLineBreak_StaysOnOneLine()
    {
        var entry = Entry(AffectLog.ResonanceKind, 2, new[] { 0f, 0f, 0f });
        entry.transcript = "hello\nworld";

        var lines = AffectLogWindow.Format(new List<AffectLogEntry> { entry }).Split('\n');

        Assert.AreEqual(2, lines.Length);
        StringAssert.Contains("\"hello world\"", lines[0]);
    }

    // The window on the headset and in the desktop scene (#282): a text workspace item in UI Toolkit, its texts queried by name.

    static WorkspaceItem OpenItem() => Object.FindObjectsByType<WorkspaceItem>(FindObjectsSortMode.None).Single(i => i.ItemType == AffectLogWindow.ItemType);

    // A closed item is destroyed at the end of the frame: wait for it, so that no item is left for the next test or the next Open.
    static async Task Closed(WorkspaceItem item)
    {
        if (item != null)
            item.Close();
        await Awaitable.NextFrameAsync();
    }

    static async Task<WorkspaceItemView> Shown(WorkspaceItem item)
    {
        await TestUtil.WaitUntil(() => item.View.Ready);
        return item.View;
    }

    static string Text(WorkspaceItemView view, string name) => ((Label)view.Find(name)).text;

    [Test]
    public async Task Open_ShowsTheLogNewestFirst_InATextItemWithTheTitleAndType()
    {
        var log = new AffectLog(null);
        log.Record(Entry(AffectLog.StartKind, 0, new[] { 0f, 0f, 0f }));
        log.Record(Entry(AffectLog.ResetKind, 5, new[] { 0.5f, 0f, 0f }));
        var window = new AffectLogWindow(log);

        window.Open();
        var item = OpenItem();
        try
        {
            var view = await Shown(item);
            Assert.That(window.IsOpen, Is.True);
            Assert.That(Text(view, WorkspaceItemView.TitleName), Is.EqualTo(AffectLogWindow.Title));
            Assert.That(Text(view, WorkspaceItemView.TypeName), Is.EqualTo(AffectLogWindow.ItemType));
            Assert.That(Text(view, WorkspaceItemView.BodyName), Is.EqualTo(AffectLogWindow.Format(log.Entries)));
            StringAssert.Contains(AffectLog.ResetKind, Text(view, WorkspaceItemView.BodyName).Split('\n')[0], "newest first");
            Assert.That(view.Find(WorkspaceItemView.ContentName), Is.InstanceOf<ScrollView>(), "the text item's template: the log scrolls");
            Assert.That(item.TitleBar.Title, Is.EqualTo(AffectLogWindow.Title));
        }
        finally
        {
            await Closed(item);
        }
    }

    [Test]
    public async Task OpenWindow_FollowsNewEvents_AndAClosedOneDoesNot()
    {
        var log = new AffectLog(null);
        var window = new AffectLogWindow(log);
        window.Open();
        var item = OpenItem();
        var view = await Shown(item);
        Assert.That(Text(view, WorkspaceItemView.BodyName), Is.EqualTo(AffectLogWindow.NoEvents));

        log.Record(Entry(AffectLog.ResetKind, 5, new[] { 0.5f, 0f, 0f }));
        Assert.That(Text(view, WorkspaceItemView.BodyName), Is.EqualTo(AffectLogWindow.Format(log.Entries)), "follows while open");

        await Closed(item);
        Assert.That(window.IsOpen, Is.False);
        Assert.DoesNotThrow(() => log.Record(Entry(AffectLog.StartKind, 6, new[] { 0f, 0f, 0f })), "a closed window is not updated");

        window.Open();
        var again = OpenItem();
        try
        {
            Assert.That(again, Is.Not.SameAs(item));
            Assert.That(Text(await Shown(again), WorkspaceItemView.BodyName), Is.EqualTo(AffectLogWindow.Format(log.Entries)));
        }
        finally
        {
            await Closed(again);
        }
    }

    // The window is a workspace item for its framing and handling: the user closes it with its title bar's close button.
    [Test]
    public async Task TheTitleBarsCloseButton_ClosesTheWindow()
    {
        var window = new AffectLogWindow(new AffectLog(null));
        window.Open();
        var item = OpenItem();
        try
        {
            await TestUtil.WaitUntil(() => item.TitleBar.Ready);

            item.TitleBar.Hover.Enter();
            item.TitleBar.Hover.Advance(HoverProgress.Widen);
            TestUtil.Send<ClickEvent>(item.TitleBar.Find(TitleBarView.CloseName));

            Assert.That(window.IsOpen, Is.False);
        }
        finally
        {
            await Closed(item);
        }
    }
}
