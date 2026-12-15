using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// The two thresholds of speaker recognition (#206), set in the Speaker tab and saved in the <c>speaker</c> section of
/// <c>xrclaw.json</c>. A best match at <see cref="SureFrom"/> or higher is sure; one below <see cref="UnknownBelow"/> is
/// below (an unknown voice); between them it is unsure. <see cref="UserRecognition"/> also stores a voiceprint only if it
/// is sure. The defaults replace 0.44 / 0.33 of #20, which let a new voice be taken for a stored user.
/// </summary>
public class SpeakerThresholds
{
    /// <summary>The default of <see cref="SureFrom"/>.</summary>
    public const float DefaultSureFrom = 0.60f;
    /// <summary>The default of <see cref="UnknownBelow"/>.</summary>
    public const float DefaultUnknownBelow = 0.45f;

    /// <summary>Raised whenever a threshold changes.</summary>
    public event Action Changed;

    /// <summary>A match at this score or higher is sure.</summary>
    public float SureFrom { get; private set; } = DefaultSureFrom;
    /// <summary>A match below this score is below: when all are, the voice is unknown. Never above <see cref="SureFrom"/>.</summary>
    public float UnknownBelow { get; private set; } = DefaultUnknownBelow;

    /// <summary>Where <paramref name="score"/> lies against the two thresholds.</summary>
    public UserRecognition.Zone ZoneOf(float score) => score >= SureFrom ? UserRecognition.Zone.Sure
        : score >= UnknownBelow ? UserRecognition.Zone.Unsure
        : UserRecognition.Zone.Below;

    /// <summary>Sets both, each kept between 0 and 1; <paramref name="unknownBelow"/> is lowered to <paramref name="sureFrom"/> if it is higher.</summary>
    public void Set(float sureFrom, float unknownBelow)
    {
        SureFrom = Mathf.Clamp01(sureFrom);
        UnknownBelow = Mathf.Min(Mathf.Clamp01(unknownBelow), SureFrom);
        Changed?.Invoke();
    }

    /// <summary>Sets both to their defaults (Reset defaults in the Speaker tab).</summary>
    public void Reset() => Set(DefaultSureFrom, DefaultUnknownBelow);

    /// <summary>Applies <c>sureFrom</c> and <c>unknownBelow</c> of a <c>speaker</c> JSON object of the settings file, where they are numbers.</summary>
    public void ApplyOverrides(JObject data)
    {
        var sure = data?["sureFrom"] is JValue { Type: JTokenType.Float or JTokenType.Integer } s ? (float)s : SureFrom;
        var unknown = data?["unknownBelow"] is JValue { Type: JTokenType.Float or JTokenType.Integer } u ? (float)u : UnknownBelow;
        Set(sure, unknown);
    }

    /// <summary>The <c>speaker</c> section of the settings file.</summary>
    public JObject ToJObject() => new JObject { ["sureFrom"] = SureFrom, ["unknownBelow"] = UnknownBelow };
}
