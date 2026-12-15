using NUnit.Framework;

public class SpeechReportsTests
{
    SpeechReports reports;

    [SetUp]
    public void SetUp() => reports = new SpeechReports();

    static FakeSpokenReply Spoken(SpeechOutcome outcome, string spoken = "", string reason = null) =>
        new FakeSpokenReply(false) { Outcome = outcome, SpokenSoFar = spoken, FailureReason = reason };

    [Test]
    public void Take_GivesTheReportsOldestFirst_AndEmptiesThem()
    {
        reports.Add("First reply", Spoken(SpeechOutcome.Done));
        reports.Add("Second reply", Spoken(SpeechOutcome.Done));

        var taken = reports.Take();

        Assert.That(taken.Count, Is.EqualTo(2));
        Assert.That(taken[0].Reply, Is.EqualTo("First reply"));
        Assert.That(taken[1].Reply, Is.EqualTo("Second reply"));
        Assert.That(reports.Take(), Is.Empty);
    }

    [Test]
    public void Add_ADoneReply_HasNeitherSpokenTextNorReason()
    {
        reports.Add("Hello there", Spoken(SpeechOutcome.Done, "Hello there"));

        var report = reports.Take()[0];

        Assert.That(report.Outcome, Is.EqualTo("done"));
        Assert.That(report.Spoken, Is.Null);
        Assert.That(report.Reason, Is.Null);
    }

    [Test]
    public void Add_AFailedReply_HasWhatWasSpokenAndTheReason()
    {
        reports.Add("Hello there my friend", Spoken(SpeechOutcome.Failed, "Hello there", "timeout"));

        var report = reports.Take()[0];

        Assert.That(report.Outcome, Is.EqualTo("failed"));
        Assert.That(report.Spoken, Is.EqualTo("Hello there"));
        Assert.That(report.Reason, Is.EqualTo("timeout"));
    }

    [Test]
    public void Add_AStoppedReply_IsInterrupted_WithWhatWasSpokenAndNoReason()
    {
        reports.Add("Hello there my friend", Spoken(SpeechOutcome.Stopped, "Hello"));

        var report = reports.Take()[0];

        Assert.That(report.Outcome, Is.EqualTo("interrupted"));
        Assert.That(report.Spoken, Is.EqualTo("Hello"));
        Assert.That(report.Reason, Is.Null);
    }

    [Test]
    public void Add_NamesTheReplyByItsFirstSixWords()
    {
        reports.Add("One two  three\nfour five six seven eight", Spoken(SpeechOutcome.Done));

        Assert.That(reports.Take()[0].Reply, Is.EqualTo("One two three four five six"));
    }

    [Test]
    public void Add_AReplyWithoutWords_IsNotReported()
    {
        reports.Add("", Spoken(SpeechOutcome.Done));
        reports.Add("  \n ", Spoken(SpeechOutcome.Stopped));
        reports.Add(null, Spoken(SpeechOutcome.Done));

        Assert.That(reports.Take(), Is.Empty);
    }

    [Test]
    public void Return_PutsTheReportsBackInFrontOfTheNewerOnes()
    {
        reports.Add("First reply", Spoken(SpeechOutcome.Done));
        var taken = reports.Take();
        reports.Add("Second reply", Spoken(SpeechOutcome.Done));

        reports.Return(taken);

        var again = reports.Take();
        Assert.That(again.Count, Is.EqualTo(2));
        Assert.That(again[0].Reply, Is.EqualTo("First reply"));
        Assert.That(again[1].Reply, Is.EqualTo("Second reply"));
    }
}
