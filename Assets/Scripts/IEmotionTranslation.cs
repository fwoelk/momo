using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Translation between points in the PAD emotion space and the emotion categories of one emotion model, in both
/// directions. A PAD point is a <see cref="Vector3"/> with x = pleasure, y = arousal, z = dominance,
/// each -1..1 with 0 as neutral, as everywhere in this project. Create one with
/// <see cref="EmotionTranslations.Create"/>. See docs/adr/0006.
/// </summary>
public interface IEmotionTranslation
{
    /// <summary>Name of the emotion model, e.g. "Plutchik".</summary>
    string Name { get; }

    /// <summary>All categories <see cref="ToCategory"/> can return, in lower case.</summary>
    IReadOnlyList<string> Categories { get; }

    /// <summary>The category of the model that describes <paramref name="pad"/> best.</summary>
    string ToCategory(Vector3 pad);

    /// <summary>
    /// The typical PAD point of <paramref name="category"/> (upper and lower case are not distinguished);
    /// false if the model does not have this category.
    /// </summary>
    bool TryToPad(string category, out Vector3 pad);

    /// <summary>
    /// The distance of <paramref name="pad"/> from the typical PAD point of <paramref name="category"/>, measured the
    /// way the model compares points: <see cref="ToCategory"/> returns the category with the smallest distance.
    /// False if the model does not have this category.
    /// </summary>
    bool TryGetDistance(Vector3 pad, string category, out float distance);
}
