using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// <see cref="IEmotionTranslation"/> for an emotion model given as one typical PAD point (prototype) per category.
/// Every model also has the category <see cref="Neutral"/>, with the neutral point as its prototype.
/// A PAD point gets the category of the nearest prototype; a category gets its prototype. Axes with weight 0 are ignored, for models that do not use all three dimensions.
/// </summary>
public abstract class EmotionTranslationPrototype : IEmotionTranslation
{
    public const string Neutral = "neutral";

    /// <summary>The neutral point of the PAD space.</summary>
    public static readonly Vector3 NeutralPad = Vector3.zero;

    readonly (string category, Vector3 pad)[] prototypes;
    readonly Vector3 axisWeights;

    public string Name { get; }
    public IReadOnlyList<string> Categories { get; }

    protected EmotionTranslationPrototype(string name, Vector3 axisWeights, params (string category, Vector3 pad)[] prototypes)
    {
        Name = name;
        this.axisWeights = axisWeights;
        this.prototypes = prototypes.Append((Neutral, NeutralPad)).ToArray();
        Categories = this.prototypes.Select(p => p.category).ToArray();
    }

    public string ToCategory(Vector3 pad)
    {
        var nearest = prototypes[0];
        foreach (var prototype in prototypes)
            if (Distance(pad, prototype.pad) < Distance(pad, nearest.pad))
                nearest = prototype;
        return nearest.category;
    }

    public bool TryToPad(string category, out Vector3 pad)
    {
        pad = NeutralPad;
        foreach (var prototype in prototypes)
            if (string.Equals(category, prototype.category, StringComparison.OrdinalIgnoreCase))
            {
                pad = prototype.pad;
                return true;
            }
        return false;
    }

    public bool TryGetDistance(Vector3 pad, string category, out float distance)
    {
        var known = TryToPad(category, out var typical);
        distance = known ? Distance(pad, typical) : 0;
        return known;
    }

    float Distance(Vector3 a, Vector3 b) => Vector3.Scale(a - b, axisWeights).magnitude;
}
