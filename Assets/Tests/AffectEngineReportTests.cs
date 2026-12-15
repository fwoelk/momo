using NUnit.Framework;
using UnityEngine;

// AffectEngine.Report: the high road of Loop 3 (#247, docs/adr/0022).
public class AffectEngineReportTests
{
    static readonly IEmotionTranslation Plutchik = EmotionTranslations.Create(EmotionModel.Plutchik);

    static Vector3 Pad(string category)
    {
        Assert.That(Plutchik.TryToPad(category, out var pad), Is.True, category);
        return pad;
    }

    [Test]
    public void Report_IsAnImpulseAtTheTypicalPointOfTheCategory_WithTheIntensityAsWeight()
    {
        var engine = new AffectEngine(Plutchik);
        var expected = new AffectEngine(Plutchik);
        expected.Impulse(Pad("anger"), 0.6f);

        Assert.That(engine.Report("anger", 0.6f), Is.True);

        Assert.That(Vector3.Distance(engine.Current, expected.Current), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(engine.Mood, expected.Mood), Is.LessThan(1e-5f));
    }

    [Test]
    public void Report_Neutral_IsTheOriginAsTheTarget()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.Report("neutral", 1), Is.True);

        Assert.That(Vector3.Distance(engine.Current, Vector3.zero), Is.LessThan(1e-5f));
    }

    [Test]
    public void Report_SupersedesAnEarlierValue()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("sadness"), 0.3f);

        engine.Report("joy", 1);

        Assert.That(Vector3.Distance(engine.Current, Pad("joy")), Is.LessThan(1e-5f));
    }

    [TestCase("love")]
    [TestCase("")]
    [TestCase(null)]
    public void Report_OfAnUnknownCategory_ChangesNothing(string category)
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.Report(category, 1), Is.False);

        Assert.That(engine.Current, Is.EqualTo(engine.Temperament));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament));
    }

    [Test]
    public void Report_IgnoresTheCaseOfTheCategory()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.Report("Joy", 1), Is.True);
        Assert.That(Vector3.Distance(engine.Current, Pad("joy")), Is.LessThan(1e-5f));
    }
}
