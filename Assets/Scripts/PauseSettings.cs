using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// The silence that ends an utterance (ADR 0009, #373), set in the VAD tab and saved in the <c>vad</c> section of
/// <c>xrclaw.json</c>: <see cref="Min"/> to <see cref="Max"/> seconds in steps of <see cref="Step"/>.
/// </summary>
public class PauseSettings
{
    public const float Default = 1, Min = 0.25f, Max = 3, Step = 0.25f;

    public float Seconds { get; private set; } = Default;

    /// <summary>Sets <see cref="Seconds"/>, moved to the nearest step inside the range.</summary>
    public void Set(float seconds) => Seconds = Mathf.Clamp((float)Math.Round(seconds / Step) * Step, Min, Max);

    public void Reset() => Seconds = Default;

    /// <summary>Applies <c>pauseSeconds</c> of a <c>vad</c> JSON object of the settings file, if it is a number.</summary>
    public void ApplyOverrides(JObject data)
    {
        if (data?["pauseSeconds"] is JValue { Type: JTokenType.Float or JTokenType.Integer } seconds)
            Set((float)seconds);
    }

    /// <summary>The <c>vad</c> section of the settings file.</summary>
    public JObject ToJObject() => new JObject { ["pauseSeconds"] = Seconds };
}
