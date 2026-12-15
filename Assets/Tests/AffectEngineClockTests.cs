using System.Linq;
using NUnit.Framework;
using UnityEngine;

// The affect engine's clock, simulation speed, Pause, Reacting, prediction and history (#265, spec #259).
public class AffectEngineClockTests
{
    static readonly IEmotionTranslation Plutchik = EmotionTranslations.Create(EmotionModel.Plutchik);

    static Vector3 Pad(string category)
    {
        Assert.That(Plutchik.TryToPad(category, out var pad), Is.True, category);
        return pad;
    }

    [Test]
    public void TheClock_AdvancesByRealTimeTimesTheSpeed()
    {
        var engine = new AffectEngine(Plutchik);
        Assert.That(engine.Speed, Is.EqualTo(1), "1× at start");

        engine.Tick(2);
        engine.Speed = 10;
        engine.Tick(2);

        Assert.That(engine.Clock, Is.EqualTo(22).Within(1e-6));
    }

    [Test]
    public void TheSpeed_StaysWithin1And60()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Speed = 100;
        Assert.That(engine.Speed, Is.EqualTo(60));
        engine.Speed = 0.5f;
        Assert.That(engine.Speed, Is.EqualTo(1));
    }

    [Test]
    public void ASpeedOf60_DecaysAs60TimesTheRealTime()
    {
        var fast = new AffectEngine(Plutchik) { Speed = 60 };
        var slow = new AffectEngine(Plutchik);
        fast.Impulse(Pad("fear"), 1);
        slow.Impulse(Pad("fear"), 1);

        fast.Tick(0.5f);
        slow.Tick(30);

        Assert.That(Vector3.Distance(fast.Current, slow.Current), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(fast.Mood, slow.Mood), Is.LessThan(1e-5f));
    }

    [Test]
    public void WhilePaused_NeitherTheClockNorTheStateMoves_AndResumingKeepsTheSpeed()
    {
        var engine = new AffectEngine(Plutchik) { Speed = 5 };
        engine.Impulse(Pad("fear"), 1);
        var current = engine.Current;
        var mood = engine.Mood;
        var samples = engine.History.Count;

        engine.Paused = true;
        engine.Tick(10);

        Assert.That(engine.Clock, Is.EqualTo(0));
        Assert.That(engine.Current, Is.EqualTo(current));
        Assert.That(engine.Mood, Is.EqualTo(mood));
        Assert.That(engine.History.Count, Is.EqualTo(samples), "no time, no sample");
        engine.Paused = false;
        engine.Tick(1);
        Assert.That(engine.Clock, Is.EqualTo(5).Within(1e-6));
    }

    [Test]
    public void WhileNotReacting_TheClockRunsAndTheHistoryGrows_ButNothingDecays()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Reacting = false;
        engine.Current = Pad("anger");
        var samples = engine.History.Count;

        for (var i = 0; i < 10; i++)
            engine.Tick(1);

        Assert.That(engine.Clock, Is.EqualTo(10).Within(1e-6));
        Assert.That(engine.Current, Is.EqualTo(Pad("anger")));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament));
        Assert.That(engine.History.Count, Is.EqualTo(samples + 10));
        Assert.That(engine.History.Last().Reacting, Is.False);
    }

    [Test]
    public void SwitchingReactingOff_WhilePaused_LetsTheClockRunAtTheSpeed()
    {
        var engine = new AffectEngine(Plutchik) { Speed = 5, Paused = true };

        engine.Reacting = false;
        engine.Tick(1);

        Assert.That(engine.Paused, Is.False);
        Assert.That(engine.Clock, Is.EqualTo(5).Within(1e-6));
    }

    [Test]
    public void SwitchingReacting_InEitherDirection_PutsMAndCAtT_AndIsRecorded()
    {
        var engine = new AffectEngine(Plutchik);
        Assert.That(engine.Reacting, Is.True, "on at start");
        engine.Impulse(Pad("fear"), 1);

        engine.Reacting = false;
        Assert.That(engine.Current, Is.EqualTo(engine.Temperament));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament));
        Assert.That(engine.History.Last().Reacting, Is.False);

        engine.Current = Pad("fear");
        engine.Reacting = true;
        Assert.That(engine.Current, Is.EqualTo(engine.Temperament));
        Assert.That(engine.History.Last().Reacting, Is.True);
    }

    [Test]
    public void SettingC_PutsItThereClamped_AndLeavesM()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Current = new Vector3(2, -0.3f, -3);

        Assert.That(engine.Current, Is.EqualTo(new Vector3(1, -0.3f, -1)));
        Assert.That(engine.Mood, Is.EqualTo(engine.Temperament));
    }

    [Test]
    public void Predict_GivesTheClosedForm_AndLeavesTheStateUnchanged()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(new Vector3(-0.5f, 0.5f, -0.5f), 1);   // as in AffectEngineTests.Tick_FollowsTheClosedFormOfTheTwoCoupledDecays
        var current = engine.Current;
        var mood = engine.Mood;
        var samples = engine.History.Count;

        var (predictedMood, predictedCurrent) = engine.Predict(30);

        Assert.That(Vector3.Distance(predictedMood, new Vector3(0.406416f, -0.077199f, 0.344421f)), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(predictedCurrent, new Vector3(0.084507f, 0.12779f, 0.044529f)), Is.LessThan(1e-5f));
        Assert.That(engine.Current, Is.EqualTo(current));
        Assert.That(engine.Mood, Is.EqualTo(mood));
        Assert.That(engine.Clock, Is.EqualTo(0));
        Assert.That(engine.History.Count, Is.EqualTo(samples));
    }

    [Test]
    public void Predict_EqualsTheStateAfterTick_AtAnySpeed()
    {
        var engine = new AffectEngine(Plutchik) { Speed = 20 };
        engine.Impulse(Pad("sadness"), 1);

        var (mood, current) = engine.Predict(100);
        engine.Tick(5);

        Assert.That(Vector3.Distance(engine.Mood, mood), Is.LessThan(1e-5f));
        Assert.That(Vector3.Distance(engine.Current, current), Is.LessThan(1e-5f));
    }

    [Test]
    public void TheHistory_StartsWithTheStartState()
    {
        var engine = new AffectEngine(Plutchik);

        Assert.That(engine.History.Count, Is.EqualTo(1));
        var sample = engine.History[0];
        Assert.That(sample.Clock, Is.EqualTo(0));
        Assert.That(sample.Temperament, Is.EqualTo(Pad("trust")));
        Assert.That(sample.Mood, Is.EqualTo(Pad("trust")));
        Assert.That(sample.Current, Is.EqualTo(Pad("trust")));
        Assert.That(sample.Reacting, Is.True);
    }

    [Test]
    public void Ticks_AreSampledAtMostEvery400thOf60SecondsTimesTheSpeed()
    {
        var engine = new AffectEngine(Plutchik);

        // At 1× a sample at most every 0.15 s: ticks of 0.1 s give one every other tick.
        for (var i = 0; i < 10; i++)
            engine.Tick(0.1f);
        Assert.That(engine.History.Count, Is.EqualTo(1 + 5));

        // At 60× at most every 9 engine seconds: ticks of 6 engine seconds give one every other tick too.
        engine.Speed = 60;
        for (var i = 0; i < 10; i++)
            engine.Tick(0.1f);
        Assert.That(engine.History.Count, Is.EqualTo(1 + 5 + 5));
        Assert.That(engine.History.Last().Clock, Is.EqualTo(61).Within(1e-4));
    }

    [Test]
    public void TheHistory_KeepsEachSamplesOwnTemperament()
    {
        var engine = new AffectEngine(Plutchik);

        engine.Tick(1);
        engine.Temperament = Pad("joy");
        engine.Tick(1);

        Assert.That(engine.History[1].Temperament, Is.EqualTo(Pad("trust")));
        Assert.That(engine.History.Last().Temperament, Is.EqualTo(Pad("joy")));
    }

    [Test]
    public void TheHistory_KeepsEachSamplesState()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Impulse(Pad("fear"), 1);

        engine.Tick(1);

        var sample = engine.History.Last();
        Assert.That(sample.Clock, Is.EqualTo(1).Within(1e-6));
        Assert.That(sample.Temperament, Is.EqualTo(engine.Temperament));
        Assert.That(sample.Mood, Is.EqualTo(engine.Mood));
        Assert.That(sample.Current, Is.EqualTo(engine.Current));
    }

    [Test]
    public void EveryEvent_IsRecordedAtOnce()
    {
        var engine = new AffectEngine(Plutchik);
        engine.Tick(0.01f);   // shorter than the sampling interval
        var samples = engine.History.Count;

        engine.Impulse(Pad("fear"), 1);
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "impulse");
        Assert.That(engine.History.Last().Current, Is.EqualTo(engine.Current));
        Assert.That(engine.History.Last().Clock, Is.EqualTo(0.01).Within(1e-6));
        engine.Report("joy", 1);
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "report");
        engine.Resonate(Pad("sadness"));
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "resonance");
        engine.Reset();
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "reset");
        engine.Current = Pad("anger");
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "C set");
        engine.Temperament = Pad("joy");
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "T set");
        Assert.That(engine.History.Last().Temperament, Is.EqualTo(Pad("joy")));
        engine.Reacting = false;
        Assert.That(engine.History.Count, Is.EqualTo(++samples), "switch");
        Assert.That(engine.History.Last().Current, Is.EqualTo(engine.Temperament));
    }

    [Test]
    public void TheHistory_DropsSamplesOlderThan3600EngineSeconds()
    {
        var engine = new AffectEngine(Plutchik) { Speed = 60 };

        for (var i = 0; i < 70; i++)
            engine.Tick(1);   // 4200 engine seconds, a sample every 60

        Assert.That(engine.Clock, Is.EqualTo(4200).Within(1e-3));
        Assert.That(engine.History[0].Clock, Is.GreaterThanOrEqualTo(4200 - 3600 - 1e-3));
        Assert.That(engine.History[0].Clock, Is.LessThanOrEqualTo(4200 - 3600 + 60 + 1e-3), "and keeps the rest");
        Assert.That(engine.History.Last().Clock, Is.EqualTo(4200).Within(1e-3));
    }
}
