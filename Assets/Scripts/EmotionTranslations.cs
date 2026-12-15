using System;
using UnityEngine;

/// <summary>Emotion models with an <see cref="IEmotionTranslation"/>.</summary>
public enum EmotionModel
{
    Plutchik,
    Russell,
}

public static class EmotionTranslations
{
    /// <summary>The translation between PAD points and the categories of <paramref name="model"/>.</summary>
    public static IEmotionTranslation Create(EmotionModel model) => model switch
    {
        EmotionModel.Plutchik => new EmotionTranslationPlutchik(),
        EmotionModel.Russell => new EmotionTranslationRussell(),
        _ => throw new ArgumentOutOfRangeException(nameof(model)),
    };

    /// <summary>
    /// The category of <paramref name="pad"/> followed by its distance from the typical point of that category,
    /// e.g. "anger (0.32)".
    /// </summary>
    public static string CategoryWithDistance(IEmotionTranslation translation, Vector3 pad)
    {
        var category = translation.ToCategory(pad);
        translation.TryGetDistance(pad, category, out var distance);
        return $"{category} ({distance:0.00})";
    }
}
