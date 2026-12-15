using NUnit.Framework;

public class MicrophoneReportTests
{
    const int Rate = 16000;

    MicrophoneReport report;
    int degraded;

    [SetUp]
    public void SetUp()
    {
        degraded = 0;
        report = new MicrophoneReport(Rate);
        report.Degraded += () => degraded++;
    }

    [Test]
    public void Floor_IsTheQuietestSecondBeforeTheSleep()
    {
        Feed(0.0006f, 3);
        Feed(0.1f, 2);   // speech
        Feed(0.0008f, 2);

        report.Slept();

        Assert.That(report.Floor, Is.EqualTo(0.0006f).Within(1e-6f));
    }

    [Test]
    public void LastSecond_HasPeakAndRms()
    {
        Feed(0.5f, 1);

        Assert.That(report.LastPeak, Is.EqualTo(0.5f).Within(1e-6f));
        Assert.That(report.LastRms, Is.EqualTo(0.5f).Within(1e-6f));
    }

    [Test]
    public void FarQuieterThanBeforeTheSleep_IsReportedOnceAfterThreeSeconds()
    {
        Feed(0.0006f, 10);
        report.Slept();

        Feed(0.0001f, 2);
        Assert.That(degraded, Is.Zero);
        Feed(0.0001f, 5);

        Assert.That(degraded, Is.EqualTo(1));
    }

    [Test]
    public void SameLevelAsBeforeTheSleep_IsNotReported()
    {
        Feed(0.0006f, 10);
        report.Slept();

        Feed(0.0005f, 10);

        Assert.That(degraded, Is.Zero);
    }

    [Test]
    public void ARecoveringSecond_StartsTheCountAgain()
    {
        Feed(0.0006f, 10);
        report.Slept();

        Feed(0.0001f, 2);
        Feed(0.0006f, 1);
        Feed(0.0001f, 2);

        Assert.That(degraded, Is.Zero);
    }

    [Test]
    public void WithoutHistory_OnlyADeadStreamIsReported()
    {
        Feed(0.0006f, 2);
        report.Slept();

        Feed(0.0003f, 5);
        Assert.That(degraded, Is.Zero, "no floor to compare with");
        Feed(0f, 3);

        Assert.That(degraded, Is.EqualTo(1));
    }

    [Test]
    public void SecondSleepWithoutNewHistory_KeepsTheFloor()
    {
        Feed(0.0006f, 10);
        report.Slept();
        Feed(0.0006f, 2);

        report.Slept();

        Assert.That(report.Floor, Is.EqualTo(0.0006f).Within(1e-6f));
    }

    [Test]
    public void NextSleep_ReportsAgain()
    {
        Feed(0.0006f, 10);
        report.Slept();
        Feed(0f, 4);
        report.Slept();
        Feed(0f, 4);

        Assert.That(degraded, Is.EqualTo(2));
    }

    void Feed(float level, int seconds) => report.Feed(Constant(level, seconds));

    static float[] Constant(float level, int seconds)
    {
        var samples = new float[Rate * seconds];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = level;
        return samples;
    }
}
