using NUnit.Framework;
using UnityEngine;

public class AffectEngineTests
{
    static readonly IEmotionTranslation Plutchik = EmotionTranslations.Create(EmotionModel.Plutchik);

    static Vector3 Pad(string category)
    {
        Assert.That(Plutchik.TryToPad(category, out var pad), Is.True, category);
        return pad;
    }

    [Test]
    public void AtStart_CAndMAreAtTheTemperament_TheTypicalPointOfTrust()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.Temperament, Is.EqualTo(Pad("trust")));
        Assert.That(engine.Current, Is.EqualTo(Pad("trust")));
        Assert.That(engine.Mood, Is.EqualTo(Pad("trust")));
    }

    [Test]
    public void TheNearestCategoryOfTheMoodAtRest_IsTrust()
    {
        Assert.That(new AffectEngine(Plutchik).MoodCategory, Is.EqualTo("trust"));
    }

    [Test]
    public void AnImpulseWithWeightOne_PutsCAtTheTarget_AndPullsTheMoodByAlpha()
    {
        var engine = new AffectEngine(Plutchik);
        var temperament = Pad("trust");
        var anger = Pad("anger");

        engine.Impulse(anger, 1);

        Assert.That(engine.Current.x, Is.EqualTo(anger.x).Within(1e-5f));
        Assert.That(engine.Current.y, Is.EqualTo(anger.y).Within(1e-5f));
        Assert.That(engine.Current.z, Is.EqualTo(anger.z).Within(1e-5f));
        var expected = temperament + 0.15f * (anger - temperament);
        Assert.That(Vector3.Distance(engine.Mood, expected), Is.LessThan(1e-5f));
    }

    [Test]
    public void After20Seconds_CHasCoveredHalfItsDistanceToM()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("anger"), 1);
        var start = engine.Current;
        var mood = engine.Mood;

        engine.Tick(20);

        // M also decays a little towards T meanwhile; compare with the mood after the same time.
        var expected = engine.Mood + (start - engine.Mood) * 0.5f;
        Assert.That(Vector3.Distance(engine.Current, expected), Is.LessThan(0.01f));
        Assert.That(Vector3.Distance(engine.Current, mood + (start - mood) * 0.5f), Is.LessThan(0.01f));
    }

    [Test]
    public void After600Seconds_MHasCoveredHalfItsDistanceToT()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("anger"), 1);
        var moved = engine.Mood;

        engine.Tick(600);

        var expected = engine.Temperament + (moved - engine.Temperament) * 0.5f;
        Assert.That(Vector3.Distance(engine.Mood, expected), Is.LessThan(1e-4f));
    }

    [Test]
    public void ManySmallTicks_GiveTheSameAsOneLongTick()
    {
        var a = new AffectEngine(Plutchik);
        var b = new AffectEngine(Plutchik);
        a.Impulse(Pad("fear"), 1);
        b.Impulse(Pad("fear"), 1);

        for (var i = 0; i < 1200; i++)
            a.Tick(1 / 60f);
        b.Tick(20);

        Assert.That(Vector3.Distance(a.Current, b.Current), Is.LessThan(0.01f));
        Assert.That(Vector3.Distance(a.Mood, b.Mood), Is.LessThan(0.01f));
    }

    [Test]
    public void Tick_FollowsTheClosedFormOfTheTwoCoupledDecays()
    {
        var engine = new AffectEngine(Plutchik);
        Assert.That(Vector3.Distance(engine.Temperament, new Vector3(0.56f, -0.175f, 0.4875f)), Is.LessThan(1e-5f), "trust");
        engine.Impulse(new Vector3(-0.5f, 0.5f, -0.5f), 1);   // C = (-0.5, 0.5, -0.5), M = (0.401, -0.07375, 0.339375)

        engine.Tick(30);

        // M(t) = T + x0 e^(-km t), C(t) = T + y0 e^(-kc t) + x0 kc/(kc - km) (e^(-km t) - e^(-kc t)), worked out for t = 30 s.
        Assert.That(Vector3.Distance(engine.Mood, new Vector3(0.406416f, -0.077199f, 0.344421f)), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(engine.Current, new Vector3(0.084507f, 0.12779f, 0.044529f)), Is.LessThan(1e-5f));
    }

    [Test]
    public void TickA_ThenTickB_EqualsTickAPlusB()
    {
        var a = new AffectEngine(Plutchik);
        var b = new AffectEngine(Plutchik);
        a.Impulse(Pad("fear"), 1);
        b.Impulse(Pad("fear"), 1);

        a.Tick(15);
        a.Tick(45);
        b.Tick(60);

        Assert.That(Vector3.Distance(a.Current, b.Current), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(a.Mood, b.Mood), Is.LessThan(1e-5f));
    }

    [Test]
    public void EveryAxisStaysClamped()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Impulse(new Vector3(5, -5, 7), 1);

        Assert.That(new[] { engine.Current.x, engine.Current.y, engine.Current.z, engine.Mood.x, engine.Mood.y, engine.Mood.z }, Is.All.InRange(-1f, 1f));
        Assert.That(engine.Current, Is.EqualTo(new Vector3(1, -1, 1)));
    }

    [Test]
    public void AWeightBelowOne_PutsCPartWayToTheTarget()
    {
        var engine = new AffectEngine(Plutchik);
        var mood = engine.Mood;
        var anger = Pad("anger");

        engine.Impulse(anger, 0.5f);

        Assert.That(Vector3.Distance(engine.Current, mood + 0.5f * (anger - mood)), Is.LessThan(1e-5f));
    }

    [Test]
    public void TwoImpulsesOfHalfWeight_TakeCHalfThenThreeQuartersOfTheWayFromC_AndNeverPastTheTarget()
    {
        var engine = new AffectEngine(Plutchik);
        var start = engine.Current;
        var sadness = Pad("sadness");

        engine.Impulse(sadness, 0.5f);
        Assert.That(Vector3.Distance(engine.Current, start + 0.5f * (sadness - start)), Is.LessThan(1e-5f));
        engine.Impulse(sadness, 0.5f);
        Assert.That(Vector3.Distance(engine.Current, start + 0.75f * (sadness - start)), Is.LessThan(1e-5f));
        for (var i = 0; i < 20; i++)
            engine.Impulse(sadness, 1);
        Assert.That(Vector3.Distance(engine.Current, sadness), Is.LessThan(1e-5f), "never past the target");
    }

    [Test]
    public void AnImpulse_StartsFromC_NotFromM()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("anger"), 1);
        var c = engine.Current;
        var m = engine.Mood;
        var joy = Pad("joy");

        engine.Impulse(joy, 0.4f);

        Assert.That(Vector3.Distance(engine.Current, c + 0.4f * (joy - c)), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(engine.Mood, m + 0.15f * 0.4f * (joy - m)), Is.LessThan(1e-5f), "M is pulled by MoodPull of the weight");
    }

    [Test]
    public void Reset_ReturnsCAndMToTheTemperament()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("sadness"), 1);

        engine.Reset();

        Assert.That(engine.Current, Is.EqualTo(engine.Temperament));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament));
    }

    [Test]
    public void Resonate_BelowTheThreshold_ChangesNothing_AndReportsIgnored()
    {
        var engine = new AffectEngine(Plutchik);

        var applied = engine.Resonate(new Vector3(0.1f, 0.1f, 0.1f));

        Assert.That(applied, Is.False);
        Assert.That(engine.Current, Is.EqualTo(Pad("trust")));
        Assert.That(engine.Mood, Is.EqualTo(Pad("trust")));
    }

    [Test]
    public void Resonate_AboveTheThreshold_MovesCFromCTowardsTheVoiceEmotion_DampedPerAxis_AndPullsTheMoodByMoodPullOfThat()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(new Vector3(-0.5f, 0.5f, -0.5f), 1);   // C away from M, so a resonance from M would differ
        var c = engine.Current;
        var m = engine.Mood;
        var v = new Vector3(0.5f, -0.4f, 0.2f);

        var applied = engine.Resonate(v);

        Assert.That(applied, Is.True);
        // C = (-0.5, 0.5, -0.5) moves 30 %, 30 % and 15 % of the way to v.
        Assert.That(Vector3.Distance(engine.Current, new Vector3(-0.2f, 0.23f, -0.395f)), Is.LessThan(1e-5f));
        // M moves 4.5 %, 4.5 % and 2.25 % of the way to v.
        var expectedMood = new Vector3(m.x + 0.045f * (v.x - m.x), m.y + 0.045f * (v.y - m.y), m.z + 0.0225f * (v.z - m.z));
        Assert.That(Vector3.Distance(engine.Mood, expectedMood), Is.LessThan(1e-5f));
        Assert.That(c, Is.Not.EqualTo(m));
    }

    [Test]
    public void Resonate_ClampsEveryAxis()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(new Vector3(1, 1, 1), 1);
        for (var i = 0; i < 40; i++)
            engine.Impulse(new Vector3(1, 1, 1), 1);

        engine.Resonate(new Vector3(1, 1, 1));

        Assert.That(engine.Current.x, Is.LessThanOrEqualTo(1));
        Assert.That(engine.Current.y, Is.LessThanOrEqualTo(1));
        Assert.That(engine.Current.z, Is.LessThanOrEqualTo(1));
    }

    [Test]
    public void Resonate_AtExactlyTheThreshold_Applies()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.Resonate(new Vector3(AffectEngine.ResonanceThreshold, 0, 0)), Is.True);
    }

    // Settable temperament and half-lives (#264)

    [Test]
    public void ANewTemperament_LeavesMAndC_ThatDriftToIt()
    {
        var engine = new AffectEngine(Plutchik);
        var trust = Pad("trust");
        var joy = Pad("joy");

        engine.Temperament = joy;

        Assert.That(engine.Temperament, Is.EqualTo(joy));
        Assert.That(engine.Mood, Is.EqualTo(trust), "nothing jumps");
        Assert.That(engine.Current, Is.EqualTo(trust));
        engine.Tick(600);
        Assert.That(Vector3.Distance(engine.Mood, trust + (joy - trust) * 0.5f), Is.LessThan(1e-4f), "M half way to the new T after its half-life");
    }

    [Test]
    public void TheTemperament_IsClampedToThePadCube()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Temperament = new Vector3(2, -3, 0.5f);

        Assert.That(engine.Temperament, Is.EqualTo(new Vector3(1, -1, 0.5f)));
    }

    [Test]
    public void TheHalfLives_Default20And600Seconds()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.CurrentHalfLife, Is.EqualTo(20));
        Assert.That(engine.MoodHalfLife, Is.EqualTo(600));
    }

    [Test]
    public void AShorterMoodHalfLife_LetsMCoverHalfItsDistanceInThatTime()
    {
        var engine = new AffectEngine(Plutchik);
        engine.MoodHalfLife = 60;
        engine.Impulse(Pad("anger"), 1);
        var moved = engine.Mood;

        engine.Tick(60);

        Assert.That(Vector3.Distance(engine.Mood, engine.Temperament + (moved - engine.Temperament) * 0.5f), Is.LessThan(1e-4f));
    }

    [Test]
    public void AShorterCurrentHalfLife_LetsCCoverHalfItsDistanceToMInThatTime()
    {
        var engine = new AffectEngine(Plutchik);
        engine.CurrentHalfLife = 2;
        engine.Impulse(Pad("anger"), 1);
        var start = engine.Current;
        var mood = engine.Mood;

        engine.Tick(2);

        Assert.That(Vector3.Distance(engine.Current, mood + (start - mood) * 0.5f), Is.LessThan(0.01f));
    }

    [Test]
    public void TheHalfLives_ClampToTheirRanges()
    {
        var engine = new AffectEngine(Plutchik);

        engine.CurrentHalfLife = 1;
        engine.MoodHalfLife = 7200;
        Assert.That(engine.CurrentHalfLife, Is.EqualTo(2), "at least 2 s");
        Assert.That(engine.MoodHalfLife, Is.EqualTo(3600), "at most 60 min");
        engine.CurrentHalfLife = 500;
        engine.MoodHalfLife = 10;
        Assert.That(engine.CurrentHalfLife, Is.EqualTo(120), "at most 120 s");
        Assert.That(engine.MoodHalfLife, Is.EqualTo(60), "at least 1 min");
    }

    [Test]
    public void TheCurrentEmotion_CanBeSetAtOnce_ClampedToThePadCube()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Current = new Vector3(-0.5f, 2, 0.25f);

        Assert.That(engine.Current, Is.EqualTo(new Vector3(-0.5f, 1, 0.25f)));
        Assert.That(engine.Mood, Is.EqualTo(Pad("trust")), "the mood stays");
    }
}
