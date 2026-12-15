using System.Linq;
using UnityEngine;

/// <summary>
/// The circumplex model of affect of Russell (1980): 28 emotion categories (his affect words) in a circle in the plane of pleasure and
/// arousal, each at the angle Russell found for it (0° = high pleasure, neutral arousal; 90° = high arousal).
/// The model has no dominance: it is ignored for the category, and neutral in the typical point of a category.
/// See docs/adr/0006.
/// </summary>
public class EmotionTranslationRussell : EmotionTranslationPrototype
{
    // Distance of the typical points from neutral. Russell gives angles only; one radius for all categories is ours.
    const float Radius = 0.7f;

    // Angle (degrees) and P of the 28 emotion categories in Russell's direct circular scaling (his Figure 2), in the order of
    // the circle.
    //
    // Where the numbers come from: 36 subjects sorted each emotion category into one of eight sectors, which lie
    // on the circle at pleasure 0°, excitement 45°, arousal 90°, distress 135°, misery 180°, depression 225°,
    // sleepiness 270° and contentment 315°. Russell's Table 2 gives how often each emotion category was put into
    // each sector. With Ross' procedure, as described in the paper, an emotion category is the mean of the unit
    // vectors of its sectors, weighted by these frequencies n:
    //     x = sum(n * cos(sector angle)) / 36,   y = sum(n * sin(sector angle)) / 36
    //     angle = atan2(y, x),   P = sqrt(x² + y²)
    //
    // Angle: the paper prints the angle of 15 emotion categories in its text ("published" below) and says that the others are
    // available from the author. The other 13 are recomputed from Table 2 with the formula above ("recomputed").
    // The recomputation gives the published angle to 0.1° for 13 of the 15 published ones. It differs for sad
    // (195.3° from the table) and tired (267.2°), where the printed table seems not to be the data the text is
    // based on; the published angle is used for them as well.
    //
    // P: the length of the mean vector, from 0 (the subjects sorted the emotion category at random) to 1 (all chose the
    // same sector). It measures how much the subjects agreed on the angle, not how intense the emotion is. The paper
    // prints only its range (.71 to .97), so all values are recomputed from Table 2. P is recorded here as data
    // about the emotion category; it is not used: every emotion category has the same radius and counts the same
    // for the nearest one.
    static readonly (string category, float angle, float p)[] Circle =
    {
        ("happy", 7.8f, 0.85f),           // published
        ("delighted", 24.9f, 0.85f),      // published
        ("excited", 48.6f, 0.94f),        // published
        ("astonished", 69.8f, 0.91f),     // published
        ("aroused", 73.8f, 0.91f),        // published
        ("tense", 92.8f, 0.82f),          // published
        ("alarmed", 96.5f, 0.87f),        // published
        ("angry", 99.4f, 0.75f),          // recomputed
        ("afraid", 118.6f, 0.86f),        // recomputed
        ("annoyed", 128.8f, 0.68f),       // recomputed; P is below the range of the paper, so this row of the table is in doubt
        ("distressed", 139.9f, 0.87f),    // recomputed
        ("frustrated", 142.4f, 0.71f),    // recomputed
        ("miserable", 188.7f, 0.90f),     // published
        ("sad", 207.5f, 0.74f),           // published; the table gives 195.3°
        ("gloomy", 208.4f, 0.88f),        // recomputed
        ("depressed", 209.6f, 0.83f),     // recomputed
        ("bored", 240.5f, 0.79f),         // recomputed
        ("droopy", 256.6f, 0.88f),        // published
        ("tired", 267.7f, 0.97f),         // published; the table gives 267.2°
        ("sleepy", 271.9f, 0.95f),        // published
        ("calm", 316.2f, 0.94f),          // published
        ("relaxed", 317.4f, 0.92f),       // recomputed
        ("at ease", 319.9f, 0.92f),       // recomputed
        ("satisfied", 320.2f, 0.95f),     // recomputed
        ("content", 324.0f, 0.93f),       // recomputed
        ("serene", 328.6f, 0.90f),        // published
        ("glad", 349.8f, 0.88f),          // recomputed
        ("pleased", 353.2f, 0.85f),       // published
    };

    public EmotionTranslationRussell() : base("Russell", new Vector3(1, 1, 0),
        Circle.Select(c => (c.category, At(c.angle))).ToArray())
    {
    }

    static Vector3 At(float degrees) => NeutralPad + Radius *
        new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad), 0);
}
