using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Momo's affect state: three PAD points on three timescales (docs/adr/0022). The Temperament T changes only when it is
/// set (the Affect tab, #264); the Mood M decays to T with a half-life of <see cref="MoodHalfLife"/>; the Current emotion C
/// decays to M with a half-life of <see cref="CurrentHalfLife"/>. An <see cref="Impulse"/> moves C from where it is towards its target and pulls M. Plain C#: time comes in only through
/// <see cref="Tick"/>, and the smiley, which shows C, is the only output. The engine owns its time (#265): a
/// <see cref="Clock"/> that runs at the simulation <see cref="Speed"/> unless <see cref="Paused"/>, a <see cref="History"/> of
/// its states, and the <see cref="Predict"/>ion of where M and C go without further impulses.
/// </summary>
public class AffectEngine
{
    public const float DefaultMoodHalfLife = 600;
    public const float DefaultCurrentHalfLife = 20;
    /// <summary>The ranges of the half-lives in seconds: the current emotion's 2 s to 2 min, the mood's 1 min to 1 h.</summary>
    public const float MinCurrentHalfLife = 2, MaxCurrentHalfLife = 120, MinMoodHalfLife = 60, MaxMoodHalfLife = 3600;
    /// <summary>How far an impulse of weight 1 pulls the mood towards its target.</summary>
    public const float MoodPull = 0.15f;
    /// <summary>How far a voice emotion pulls the current emotion on the pleasure and arousal axes.</summary>
    public const float ResonanceDampingPleasureArousal = 0.30f;
    /// <summary>How far a voice emotion pulls the current emotion on the dominance axis.</summary>
    public const float ResonanceDampingDominance = 0.15f;

    /// <summary>A voice emotion closer than this to neutral does not resonate.</summary>
    public const float ResonanceThreshold = 0.25f;

    /// <summary>The slowest and fastest simulation speed.</summary>
    public const float MinSpeed = 1, MaxSpeed = 60;
    /// <summary>How long the <see cref="History"/> keeps a sample, in engine seconds: the span of the past at <see cref="MaxSpeed"/>.</summary>
    public const double HistorySeconds = 3600;
    /// <summary>The span of the past that the PAD cube and the trajectory chart show, in engine seconds at speed 1: <see cref="PastSpan"/>.</summary>
    public const float PastSeconds = 60;

    /// <summary>One entry of the <see cref="History"/>: the state at an engine time.</summary>
    public readonly struct Sample
    {
        public readonly double Clock;
        public readonly Vector3 Temperament, Mood, Current;
        public readonly bool Reacting;

        public Sample(double clock, Vector3 temperament, Vector3 mood, Vector3 current, bool reacting)
        {
            Clock = clock;
            Temperament = temperament;
            Mood = mood;
            Current = current;
            Reacting = reacting;
        }
    }

    readonly IEmotionTranslation plutchik;
    readonly List<Sample> history = new List<Sample>();
    Vector3 current;
    bool reacting = true;
    float speed = MinSpeed;

    /// <param name="plutchik">The Plutchik translation: the temperament is its typical point of trust, and the mood's category is one of its categories.</param>
    public AffectEngine(IEmotionTranslation plutchik)
    {
        this.plutchik = plutchik;
        plutchik.TryToPad("trust", out var trust);
        temperament = trust;   // Reset records the start
        Reset();
    }

    /// <summary>The engine time in seconds: it advances by the real time times <see cref="Speed"/>, not while <see cref="Paused"/>.</summary>
    public double Clock { get; private set; }

    /// <summary>The simulation speed, from <see cref="MinSpeed"/> (at start) to <see cref="MaxSpeed"/>; not saved.</summary>
    public float Speed
    {
        get => speed;
        set => speed = Mathf.Clamp(value, MinSpeed, MaxSpeed);
    }

    /// <summary>
    /// While true, the <see cref="Clock"/> stands still and nothing fades. Switching <see cref="Reacting"/> off clears it, as
    /// the clock runs while Off (spec #259).
    /// </summary>
    public bool Paused { get; set; }

    /// <summary>The span of the past shown, in engine seconds: <see cref="PastSeconds"/> × <see cref="Speed"/>.</summary>
    public float PastSpan => PastSeconds * Speed;

    /// <summary>The span of the prediction shown, in engine seconds: half the <see cref="PastSpan"/>.</summary>
    public float PredictionSpan => PastSpan / 2;

    /// <summary>
    /// Emotional reaction: while true, <see cref="Tick"/> lets M and C decay; while false, the clock runs and the history
    /// is recorded, but nothing decays, and switching Off ends a pause. A switch in either direction puts M and C at T.
    /// </summary>
    public bool Reacting
    {
        get => reacting;
        set
        {
            if (value == reacting)
                return;
            reacting = value;
            if (!value)
                Paused = false;
            Reset();
        }
    }

    /// <summary>
    /// The states of the last <see cref="HistorySeconds"/> engine seconds, oldest first: one on a <see cref="Tick"/> at most
    /// every 1/400 of the <see cref="PastSpan"/>, and one at once on every impulse, resonance, reset, switch and setting of T or C.
    /// </summary>
    public IReadOnlyList<Sample> History => history;

    /// <summary>Temperament T, each axis clamped to -1..1. A new one moves neither M nor C: they drift to it. Recorded in the <see cref="History"/>.</summary>
    public Vector3 Temperament
    {
        get => temperament;
        set
        {
            temperament = Clamp(value);
            Record();
        }
    }
    Vector3 temperament;

    /// <summary>Mood M.</summary>
    public Vector3 Mood { get; private set; }

    /// <summary>Current emotion C; set, each axis clamped to -1..1, it is there at once (Emotional reaction Off, #264). Recorded in the <see cref="History"/>.</summary>
    public Vector3 Current
    {
        get => current;
        set
        {
            current = Clamp(value);
            Record();
        }
    }

    /// <summary>
    /// The time in seconds in which M decays half the way to T, clamped to <see cref="MinMoodHalfLife"/>..<see cref="MaxMoodHalfLife"/>;
    /// <see cref="DefaultMoodHalfLife"/> at the start.
    /// </summary>
    public float MoodHalfLife
    {
        get => moodHalfLife;
        set => moodHalfLife = Mathf.Clamp(value, MinMoodHalfLife, MaxMoodHalfLife);
    }
    float moodHalfLife = DefaultMoodHalfLife;

    /// <summary>
    /// The time in seconds in which C decays half the way to M, clamped to <see cref="MinCurrentHalfLife"/>..<see cref="MaxCurrentHalfLife"/>;
    /// <see cref="DefaultCurrentHalfLife"/> at the start.
    /// </summary>
    public float CurrentHalfLife
    {
        get => currentHalfLife;
        set => currentHalfLife = Mathf.Clamp(value, MinCurrentHalfLife, MaxCurrentHalfLife);
    }
    float currentHalfLife = DefaultCurrentHalfLife;

    /// <summary>The Plutchik translation the engine was built with: its categories and their typical points.</summary>
    public IEmotionTranslation Plutchik => plutchik;

    /// <summary>The Plutchik category nearest to the mood.</summary>
    public string MoodCategory => plutchik.ToCategory(Mood);

    /// <summary>
    /// Advances the <see cref="Clock"/> by <paramref name="realSeconds"/> × <see cref="Speed"/>, or by 0 while
    /// <see cref="Paused"/>, and while <see cref="Reacting"/> lets M decay to T and C to M for that time (<see cref="Predict"/>),
    /// so <c>Tick(a)</c> then <c>Tick(b)</c> equals <c>Tick(a + b)</c>.
    /// </summary>
    public void Tick(float realSeconds)
    {
        if (Paused || realSeconds <= 0)
            return;
        var seconds = realSeconds * Speed;
        if (Reacting)
            (Mood, current) = Predict(seconds);
        Clock += seconds;
        if (Clock - history[history.Count - 1].Clock >= PastSpan / 400)
            Record();
    }

    /// <summary>
    /// M and C after <paramref name="seconds"/> engine seconds without impulse, in the closed form of the two coupled
    /// decays; the state does not change. Per axis, with x0 = M - T, y0 = C - T, kc = ln 2 / <see cref="CurrentHalfLife"/>,
    /// km = ln 2 / <see cref="MoodHalfLife"/>: M(t) = T + x0 e^(-km t), C(t) = T + y0 e^(-kc t) + x0 kc / (kc - km)
    /// (e^(-km t) - e^(-kc t)), and for kc = km the last term is x0 kc t e^(-kc t).
    /// </summary>
    public (Vector3 Mood, Vector3 Current) Predict(float seconds)
    {
        var kc = Mathf.Log(2) / CurrentHalfLife;
        var km = Mathf.Log(2) / MoodHalfLife;
        var ec = Mathf.Exp(-kc * seconds);
        var em = Mathf.Exp(-km * seconds);
        var x0 = Mood - Temperament;
        var y0 = current - Temperament;
        var cross = Mathf.Abs(kc - km) < 1e-9f ? kc * seconds * ec : kc / (kc - km) * (em - ec);
        return (Temperament + x0 * em, Temperament + y0 * ec + x0 * cross);
    }

    /// <summary>
    /// C goes <paramref name="weight"/> (0..1) of the way from where it is to <paramref name="target"/>, so repeated impulses
    /// accumulate without passing the target; M is pulled by <see cref="MoodPull"/> of that towards the target.
    /// </summary>
    public void Impulse(Vector3 target, float weight)
    {
        weight = Mathf.Clamp01(weight);
        current = Clamp(current + weight * (target - current));
        Mood = Clamp(Mood + MoodPull * weight * (target - Mood));
        Record();
    }

    /// <summary>
    /// The high road (spec #244, docs/adr/0022): an <see cref="Impulse"/> at the Plutchik typical point of <paramref name="category"/> (<c>neutral</c> is the
    /// origin) with weight <paramref name="intensity"/>, so it moves C from where it is, after any low-road value. False, and nothing changes, if
    /// the category is none of them.
    /// </summary>
    public bool Report(string category, float intensity) => Report(category, intensity, out _);

    /// <summary>A <see cref="Report(string, float)"/> that also gives its <paramref name="target"/> (<see cref="TryGetReportTarget"/>).</summary>
    public bool Report(string category, float intensity, out Vector3 target)
    {
        if (!TryGetReportTarget(category, out target))
            return false;
        Impulse(target, intensity);
        return true;
    }

    /// <summary>
    /// The target of a <see cref="Report"/> of <paramref name="category"/>: its Plutchik typical point, the origin for <c>neutral</c>.
    /// False if the category is none of them.
    /// </summary>
    public bool TryGetReportTarget(string category, out Vector3 target)
    {
        target = Vector3.zero;
        if (string.Equals(category, "neutral", System.StringComparison.OrdinalIgnoreCase))
            return true;
        return !string.IsNullOrEmpty(category) && plutchik.TryToPad(category, out target);
    }

    /// <summary>
    /// The low road (spec #244, docs/adr/0022): an impulse towards the user's voice emotion <paramref name="voiceEmotion"/> with
    /// the per-axis damping d = (<see cref="ResonanceDampingPleasureArousal"/>, <see cref="ResonanceDampingPleasureArousal"/>,
    /// <see cref="ResonanceDampingDominance"/>) as its weight: C moves d of the way from where it is to the voice emotion, and M
    /// <see cref="MoodPull"/> · d of the way. Ignored when its distance from neutral is below <see cref="ResonanceThreshold"/>.
    /// </summary>
    /// <returns>Whether it was applied.</returns>
    public bool Resonate(Vector3 voiceEmotion)
    {
        if (voiceEmotion.magnitude < ResonanceThreshold)
            return false;
        var d = new Vector3(ResonanceDampingPleasureArousal, ResonanceDampingPleasureArousal, ResonanceDampingDominance);
        current = Clamp(current + Vector3.Scale(d, voiceEmotion - current));
        Mood = Clamp(Mood + MoodPull * Vector3.Scale(d, voiceEmotion - Mood));
        Record();
        return true;
    }

    /// <summary>C and M return to T.</summary>
    public void Reset()
    {
        Mood = current = Temperament;
        Record();
    }

    // Adds the state now to the history and drops what is older than HistorySeconds.
    void Record()
    {
        history.Add(new Sample(Clock, Temperament, Mood, current, reacting));
        var old = 0;
        while (history[old].Clock < Clock - HistorySeconds)
            old++;
        if (old > 0)
            history.RemoveRange(0, old);
    }

    static Vector3 Clamp(Vector3 v) => new Vector3(Mathf.Clamp(v.x, -1, 1), Mathf.Clamp(v.y, -1, 1), Mathf.Clamp(v.z, -1, 1));
}
