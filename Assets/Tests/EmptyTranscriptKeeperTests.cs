using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

public class EmptyTranscriptKeeperTests
{
    string folder;
    DateTime time;
    EmptyTranscriptKeeper keeper;

    [SetUp]
    public void SetUp()
    {
        folder = Path.Combine(Path.GetTempPath(), "xrclaw-empty-" + Guid.NewGuid().ToString("N"));
        time = new DateTime(2026, 11, 9, 17, 12, 18, 446, DateTimeKind.Utc);
        keeper = new EmptyTranscriptKeeper(folder, () => time);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    static Utterance Say(int id, params float[] samples) => new Utterance(id, samples, 16000);

    string[] Files(string pattern) => Directory.GetFiles(folder, pattern).Select(Path.GetFileName).OrderBy(n => n).ToArray();

    // The files of an utterance

    [Test]
    public void Keep_WritesTheAudioAsWav_AndANoteBesideIt_CreatingTheFolder()
    {
        keeper.Keep(Say(3, 0f, 0.5f, -1f, 0.25f), "");

        Assert.That(Files("*"), Is.EqualTo(new[] { "empty-20261109-171218-446-u000003.txt", "empty-20261109-171218-446-u000003.wav" }));
        var wav = File.ReadAllBytes(Path.Combine(folder, "empty-20261109-171218-446-u000003.wav"));
        Assert.That(wav, Is.EqualTo(Wav.Encode(new[] { 0f, 0.5f, -1f, 0.25f }, 16000)));
    }

    [Test]
    public void Keep_TheNote_TellsTimeIdLengthPeakRmsZerosCrossingsAndTranscript()
    {
        keeper.Keep(Say(7, new float[8000].Select((_, i) => i % 2 == 0 ? 0.5f : -0.5f).ToArray()), "[BLANK_AUDIO]");

        var note = File.ReadAllText(Path.Combine(folder, "empty-20261109-171218-446-u000007.txt"));
        StringAssert.Contains("utterance 7", note);
        StringAssert.Contains("length 0.50 s at 16000 Hz", note);
        StringAssert.Contains("peak 0.5000 at 0.00 s", note);
        StringAssert.Contains("rms 0.5000", note);
        StringAssert.Contains("zeros 0/8000 (0%)", note);
        StringAssert.Contains("zero crossings 15998 /s", note);
        StringAssert.Contains("transcript \"[BLANK_AUDIO]\"", note);
        StringAssert.Contains("2026-11-09T17:12:18.446", note);
    }

    [Test]
    public void Keep_TheNote_CountsExactZeros_AndWhenThePeakHappened()
    {
        var samples = new float[16000];
        for (var i = 0; i < 3200; i++)
            samples[i] = i % 2 == 0 ? 0.1f : -0.1f;
        samples[8000] = -0.94f;   // a transient 0.50 s in, followed by digital zeros (80% in all)

        keeper.Keep(Say(9, samples), "");

        var note = File.ReadAllText(Path.Combine(folder, "empty-20261109-171218-446-u000009.txt"));
        StringAssert.Contains("peak 0.9400 at 0.50 s", note);
        StringAssert.Contains("zeros 12799/16000 (80%)", note);
    }

    // The bound on the folder

    [Test]
    public void Keep_KeepsTheNewest_AndDeletesTheOlderWithTheirNotes()
    {
        for (var i = 1; i <= EmptyTranscriptKeeper.MaxKept + 3; i++)
        {
            time = time.AddSeconds(1);
            keeper.Keep(Say(i, 0.1f), "");
        }

        var wavs = Files("*.wav");
        Assert.That(wavs, Has.Length.EqualTo(EmptyTranscriptKeeper.MaxKept));
        Assert.That(Files("*.txt"), Has.Length.EqualTo(EmptyTranscriptKeeper.MaxKept));
        Assert.That(wavs.First(), Does.EndWith("-u000004.wav"), "the oldest three are gone");
        Assert.That(wavs.Last(), Does.EndWith("-u000023.wav"));
    }

    [Test]
    public void Keep_AWavWithoutItsNote_CountsAsOneUtterance_NotAsTwoFiles()
    {
        for (var i = 1; i <= EmptyTranscriptKeeper.MaxKept; i++)
        {
            time = time.AddSeconds(1);
            keeper.Keep(Say(i, 0.1f), "");
        }
        File.Delete(Files("*.txt").Select(n => Path.Combine(folder, n)).First());   // the note of the oldest failed to write

        time = time.AddSeconds(1);
        keeper.Keep(Say(99, 0.1f), "");

        var wavs = Files("*.wav");
        Assert.That(wavs, Has.Length.EqualTo(EmptyTranscriptKeeper.MaxKept), "the oldest utterance is gone, the lone wav with it");
        Assert.That(wavs.First(), Does.EndWith("-u000002.wav"));
    }

    // A folder that cannot be written

    [Test]
    public void Keep_WhenTheFolderCannotBeWritten_WarnsAndDoesNotThrow()
    {
        File.WriteAllText(folder, "a file where the folder should be");
        var before = XrClawConfig.Current;
        XrClawConfig.Current = XrClawConfig.Parse("{ \"logLevel\": \"WARN\" }", out _);
        try
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("could not save the utterance 1"));
            Assert.DoesNotThrow(() => keeper.Keep(Say(1, 0.1f), ""));
        }
        finally
        {
            XrClawConfig.Current = before;
            File.Delete(folder);
        }
    }
}
