using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// The eight emotion categories of Plutchik's wheel (his primary emotions). Plutchik did not define them in PAD
/// space, so every emotion category has a typical PAD point: the rating of its word by Warriner et al. (2013); anticipation is rated close to
/// neutral (see docs/adr/0006). The points are in <c>Resources/EmotionModels.json</c>, which the tools read as well
/// (docs/adr/0018). Intensities (serenity, joy, ecstasy) and mixed emotions are not distinguished.
/// </summary>
public class EmotionTranslationPlutchik : EmotionTranslationPrototype
{
    const string ResourceName = "EmotionModels";

    public EmotionTranslationPlutchik() : this(Load())
    {
    }

    EmotionTranslationPlutchik(Model model) : base("Plutchik", ToVector(model.axisWeights),
        model.categories.Select(c => (c.name, ToVector(c.pad))).ToArray())
    {
    }

    static Model Load() => JsonUtility.FromJson<Table>(Resources.Load<TextAsset>(ResourceName).text).plutchik;

    static Vector3 ToVector(float[] xyz) => new Vector3(xyz[0], xyz[1], xyz[2]);

    [Serializable] class Table { public Model plutchik; }
    [Serializable] class Model { public float[] axisWeights; public Category[] categories; }
    [Serializable] class Category { public string name; public float[] pad; }
}
