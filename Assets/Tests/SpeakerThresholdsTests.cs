using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class SpeakerThresholdsTests
{
    [Test]
    public void Defaults_AreSureFrom060_AndUnknownBelow045()
    {
        var thresholds = new SpeakerThresholds();

        Assert.That(thresholds.SureFrom, Is.EqualTo(0.60f));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.45f));
    }

    [TestCase(0.60f, UserRecognition.Zone.Sure)]
    [TestCase(0.95f, UserRecognition.Zone.Sure)]
    [TestCase(0.5999f, UserRecognition.Zone.Unsure)]
    [TestCase(0.45f, UserRecognition.Zone.Unsure)]
    [TestCase(0.4499f, UserRecognition.Zone.Below)]
    [TestCase(-0.2f, UserRecognition.Zone.Below)]
    public void ZoneOf_ComparesWithTheThresholds(float score, UserRecognition.Zone zone)
    {
        Assert.That(new SpeakerThresholds().ZoneOf(score), Is.EqualTo(zone));
    }

    [Test]
    public void Set_ChangesBoth_AndRaisesChanged()
    {
        var thresholds = new SpeakerThresholds();
        var changes = 0;
        thresholds.Changed += () => changes++;

        thresholds.Set(0.7f, 0.4f);

        Assert.That(thresholds.SureFrom, Is.EqualTo(0.7f));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.4f));
        Assert.That(changes, Is.EqualTo(1));
    }

    [Test]
    public void Set_UnknownBelowAboveSureFrom_IsLoweredToIt()
    {
        var thresholds = new SpeakerThresholds();

        thresholds.Set(0.5f, 0.8f);

        Assert.That(thresholds.SureFrom, Is.EqualTo(0.5f));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.5f));
    }

    [Test]
    public void Set_OutsideZeroToOne_IsClamped()
    {
        var thresholds = new SpeakerThresholds();

        thresholds.Set(1.5f, -0.5f);

        Assert.That(thresholds.SureFrom, Is.EqualTo(1f));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0f));
    }

    [Test]
    public void Reset_GoesBackToTheDefaults()
    {
        var thresholds = new SpeakerThresholds();
        thresholds.Set(0.7f, 0.4f);

        thresholds.Reset();

        Assert.That(thresholds.SureFrom, Is.EqualTo(SpeakerThresholds.DefaultSureFrom));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(SpeakerThresholds.DefaultUnknownBelow));
    }

    [Test]
    public void Json_RoundTrip()
    {
        var thresholds = new SpeakerThresholds();
        thresholds.Set(0.65f, 0.5f);

        var loaded = new SpeakerThresholds();
        loaded.ApplyOverrides(thresholds.ToJObject());

        Assert.That(loaded.SureFrom, Is.EqualTo(0.65f));
        Assert.That(loaded.UnknownBelow, Is.EqualTo(0.5f));
    }

    [Test]
    public void ApplyOverrides_IgnoresWhatIsNotANumber()
    {
        var thresholds = new SpeakerThresholds();

        thresholds.ApplyOverrides(new JObject { ["sureFrom"] = "high", ["unknownBelow"] = 0.4 });

        Assert.That(thresholds.SureFrom, Is.EqualTo(SpeakerThresholds.DefaultSureFrom));
        Assert.That(thresholds.UnknownBelow, Is.EqualTo(0.4f));
    }
}
