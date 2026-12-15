using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class AffectLogTests
{
    string folder;
    AffectEngine engine;

    [SetUp]
    public void SetUp()
    {
        folder = Path.Combine(Path.GetTempPath(), "xrclaw-affect-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        engine = new AffectEngine(EmotionTranslations.Create(EmotionModel.Plutchik));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    [Test]
    public void Record_WritesOneJsonlLinePerEvent_WithStateParametersAndOptionalFields()
    {
        var clock = new DateTime(2026, 11, 25, 14, 5, 6, DateTimeKind.Utc);
        var log = new AffectLog(folder, () => clock);

        var start = log.Snapshot(engine, AffectLog.StartKind);
        log.Record(start);

        clock = clock.AddSeconds(3);
        engine.Tick(3);
        engine.Report("joy", 0.7f, out var target);
        var report = log.Snapshot(engine, AffectLog.AutomaticImpulseKind);
        report.category = "joy";
        report.intensity = 0.7f;
        report.target = AffectLog.Pad(target);
        report.applied = true;
        report.speaker = "Anna";
        report.transcript = "Great news!";
        log.Record(report);

        Assert.That(log.FilePath, Is.EqualTo(Path.Combine(folder, "affect-20261125-140506.jsonl")));
        var lines = File.ReadAllLines(log.FilePath);
        Assert.That(lines.Length, Is.EqualTo(2));

        using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(lines[0])) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
        var first = JObject.Load(reader);
        Assert.That((string)first["kind"], Is.EqualTo(AffectLog.StartKind));
        Assert.That((string)first["time"], Is.EqualTo("2026-11-25T14:05:06.0000000Z"));
        Assert.That((double)first["clock"], Is.EqualTo(0).Within(1e-5));
        Assert.That((bool)first["reacting"], Is.True);
        Assert.That(((JArray)first["temperament"]).Count, Is.EqualTo(3));
        Assert.That(((JArray)first["mood"]).Count, Is.EqualTo(3));
        Assert.That(((JArray)first["current"]).Count, Is.EqualTo(3));
        Assert.That((float)first["currentHalfLife"], Is.EqualTo(AffectEngine.DefaultCurrentHalfLife));
        Assert.That((float)first["moodHalfLife"], Is.EqualTo(AffectEngine.DefaultMoodHalfLife));
        Assert.That((float)first["speed"], Is.EqualTo(AffectEngine.MinSpeed));
        Assert.That((bool)first["paused"], Is.False);
        Assert.That(first["speaker"], Is.Null, "unset optional fields are omitted");

        var second = JObject.Parse(lines[1]);
        Assert.That((string)second["kind"], Is.EqualTo(AffectLog.AutomaticImpulseKind));
        Assert.That((double)second["clock"], Is.EqualTo(3).Within(1e-5));
        Assert.That((string)second["category"], Is.EqualTo("joy"));
        Assert.That((float)second["intensity"], Is.EqualTo(0.7f).Within(1e-5f));
        Assert.That((bool)second["applied"], Is.True);
        Assert.That((string)second["speaker"], Is.EqualTo("Anna"));
        Assert.That((string)second["transcript"], Is.EqualTo("Great news!"));
    }

    [Test]
    public void Record_WhenDisabled_WritesNoFile_ButKeepsEntriesInMemoryAndNotifies()
    {
        var seen = new List<AffectLogEntry>();
        var log = new AffectLog(folder, () => DateTime.UtcNow, enabled: () => false);
        log.Recorded += seen.Add;

        log.Record(log.Snapshot(engine, AffectLog.ResetKind));

        Assert.That(log.Entries.Count, Is.EqualTo(1));
        Assert.That(seen.Count, Is.EqualTo(1));
        Assert.That(log.FilePath, Is.Null);
        Assert.That(Directory.GetFiles(folder), Is.Empty);
    }

    [Test]
    public void Record_CapsInMemoryEntriesAtMaxInMemory_KeepingTheNewest()
    {
        var log = new AffectLog(null);

        for (var i = 0; i < AffectLog.MaxInMemory + 15; i++)
        {
            var entry = log.Snapshot(engine, AffectLog.ResetKind);
            entry.utteranceId = i;
            log.Record(entry);
        }

        Assert.That(log.Entries.Count, Is.EqualTo(AffectLog.MaxInMemory));
        Assert.That(log.Entries[0].utteranceId, Is.EqualTo(15));
        Assert.That(log.Entries[log.Entries.Count - 1].utteranceId, Is.EqualTo(AffectLog.MaxInMemory + 14));
    }

    [Test]
    public void Record_PrunesOldAffectLogsBeyondMaxKeptFiles_AndLeavesOtherFilesAlone()
    {
        for (var i = 0; i < AffectLog.MaxKeptFiles + 4; i++)
            File.WriteAllText(Path.Combine(folder, $"affect-20260101-{i:D6}.jsonl"), "{}\n");
        var unrelated = Path.Combine(folder, "xrclaw.json");
        File.WriteAllText(unrelated, "{}");

        var log = new AffectLog(folder, () => new DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc));
        log.Record(log.Snapshot(engine, AffectLog.StartKind));

        var kept = Directory.GetFiles(folder, "affect-*.jsonl");
        Assert.That(kept.Length, Is.EqualTo(AffectLog.MaxKeptFiles));
        Assert.That(File.Exists(log.FilePath), Is.True);
        Assert.That(File.Exists(Path.Combine(folder, "affect-20260101-000000.jsonl")), Is.False);
        Assert.That(File.Exists(unrelated), Is.True);
    }

    [Test]
    public void Record_WhenFolderIsUnwritable_WarnsAndStillKeepsEntryInMemory()
    {
        var blocker = Path.Combine(folder, "not-a-directory");
        File.WriteAllText(blocker, "file");
        var log = new AffectLog(blocker);
        LogAssert.Expect(LogType.Warning, new Regex("Affect log: could not write"));

        log.Record(log.Snapshot(engine, AffectLog.StartKind));

        Assert.That(log.Entries.Count, Is.EqualTo(1));
    }

    [Test]
    public void Forget_ReplacesTheDeletedUsersNameAndRemovesTheirWords_InMemoryAndInEveryFile_KeepingTheEvents()
    {
        var log = new AffectLog(folder);
        var older = Path.Combine(folder, "affect-20260101-000000.jsonl");
        File.WriteAllText(older,
            "{\"kind\":\"resonance\",\"speaker\":\"Jane\",\"transcript\":\"secret\"}\n" +
            "{\"kind\":\"resonance\",\"speaker\":\"Anna\",\"transcript\":\"hello\"}\n");
        foreach (var (speaker, words) in new[] { ("jane", "one"), ("Anna", "two") })
        {
            var entry = log.Snapshot(engine, AffectLog.ResonanceKind);
            entry.speaker = speaker;
            entry.transcript = words;
            log.Record(entry);
        }

        log.Forget("Jane");

        var rewritten = File.ReadAllLines(older);
        Assert.That(JObject.Parse(rewritten[0])["speaker"].ToString(), Is.EqualTo(AffectLog.DeletedSpeaker));
        Assert.That(JObject.Parse(rewritten[0])["transcript"], Is.Null);
        Assert.That(JObject.Parse(rewritten[0])["kind"].ToString(), Is.EqualTo("resonance"));
        Assert.That(JObject.Parse(rewritten[1])["transcript"].ToString(), Is.EqualTo("hello"));
        var current = File.ReadAllLines(log.FilePath);
        Assert.That(JObject.Parse(current[0])["speaker"].ToString(), Is.EqualTo(AffectLog.DeletedSpeaker));
        Assert.That(current[0], Does.Not.Contain("one"));
        Assert.That(JObject.Parse(current[1])["transcript"].ToString(), Is.EqualTo("two"));
        Assert.That(log.Entries[0].speaker, Is.EqualTo(AffectLog.DeletedSpeaker));
        Assert.That(log.Entries[0].transcript, Is.Null);
        Assert.That(log.Entries[1].speaker, Is.EqualTo("Anna"));
        Assert.That(Directory.GetFiles(folder, "*.tmp"), Is.Empty);
    }

    [Test]
    public void Forget_RewritesFilesOfEarlierRuns_EvenWithFileLoggingOff()
    {
        var older = Path.Combine(folder, "affect-20260101-000000.jsonl");
        File.WriteAllText(older, "{\"kind\":\"automatic_impulse\",\"speaker\":\"Jane\",\"transcript\":\"secret\"}\n");
        var log = new AffectLog(folder, enabled: () => false);

        log.Forget("Jane");

        Assert.That(File.ReadAllText(older), Does.Not.Contain("secret").And.Not.Contain("Jane"));
    }
}
