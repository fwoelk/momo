using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// In-memory configuration for text-to-speech (TTS), exposed and edited in the TTS tab of the <see cref="SettingsWindow"/> (#156).
/// Canonical defaults live in <c>Assets/Resources/TtsDefaults.json</c> (ADR 0018).
/// Persistence in <c>xrclaw.json</c> is owned by <see cref="XrClawConfig"/> (#233).
/// </summary>
public class TtsSettings
{
    public const string ResourceName = "TtsDefaults";
    public const float MinSpeed = 0.5f;
    public const float MaxSpeed = 2.0f;
    public const float MinTemperature = 0.0f;
    public const float MaxTemperature = 1.0f;
    public const int MaxSpeakingStyleModifierLength = 400;

    public static readonly string[] Models =
    {
        "Qwen3-TTS 1.7B CustomVoice",
        "Qwen3-TTS 0.6B CustomVoice"
    };

    public static readonly string[] CustomVoice17BSpeakers =
    {
        "aiden",
        "ryan",
        "serena",
        "vivian",
        "uncle_fu"
    };

    public static readonly string[] CustomVoice06BSpeakers =
    {
        "aiden",
        "ryan"
    };

    public static readonly string[] Languages =
    {
        "English",
        "French",
        "German",
        "Chinese",
        "Japanese"
    };

    /// <summary>The choice that is not a language: the voice speaks the STT language (#362).</summary>
    public const string Auto = "Auto";

    /// <summary>The choices of the language dropdown, Auto first.</summary>
    public static readonly string[] Choices = new[] { Auto }.Concat(Languages).ToArray();

    /// <summary>Canonical defaults loaded from <c>TtsDefaults.json</c>.</summary>
    public static TtsDefaultsData CanonicalDefaults { get; private set; } = LoadCanonicalDefaults();

    /// <summary>Raised whenever any TTS setting changes.</summary>
    public event Action Changed;

    string model;
    string speaker;
    string language;
    string speakingStyleModifier = "";
    float speed;
    float temperature;

    public string Model => model;
    public string Speaker => speaker;
    /// <summary>The choice: <see cref="Auto"/> or a fixed language.</summary>
    public string Language => language;

    /// <summary>The language the voice speaks: the fixed choice, else the STT language, English without STT settings (#362).</summary>
    public string VoiceLanguage => language != Auto ? language : stt?.SpokenLanguage ?? Languages[0];

    public string SpeakingStyleModifier => speakingStyleModifier;
    public float Speed => speed;
    public float Temperature => temperature;

    public bool HasDefinition => !model.Contains("0.6B");

    public string[] AvailableSpeakers => model.Contains("0.6B")
        ? CustomVoice06BSpeakers
        : CustomVoice17BSpeakers;

    public string ModelId => model switch
    {
        "Qwen3-TTS 0.6B CustomVoice" => "mlx-community/Qwen3-TTS-12Hz-0.6B-CustomVoice-8bit",
        _ => "mlx-community/Qwen3-TTS-12Hz-1.7B-CustomVoice-8bit"
    };

    readonly SttSettings stt;

    /// <param name="stt">The STT settings whose language the voice follows under Auto; may be null.</param>
    public TtsSettings(SttSettings stt = null)
    {
        this.stt = stt;
        ApplyDefaults(CanonicalDefaults);
    }

    void ApplyDefaults(TtsDefaultsData defaults)
    {
        model = !string.IsNullOrEmpty(defaults?.model) ? defaults.model : Models[0];
        speaker = !string.IsNullOrEmpty(defaults?.speaker) ? defaults.speaker : "aiden";
        language = !string.IsNullOrEmpty(defaults?.language) ? defaults.language : Auto;
        speed = defaults != null && defaults.speed > 0 ? Mathf.Clamp(defaults.speed, MinSpeed, MaxSpeed) : 1.0f;
        temperature = defaults != null && defaults.temperature >= 0 ? Mathf.Clamp(defaults.temperature, MinTemperature, MaxTemperature) : 0.3f;
        speakingStyleModifier = "";
    }

    public static TtsDefaultsData LoadCanonicalDefaults(string json = null)
    {
        if (json == null)
        {
            var asset = Resources.Load<TextAsset>(ResourceName);
            if (asset != null)
                json = asset.text;
        }

        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                var parsed = JsonUtility.FromJson<TtsDefaultsData>(json);
                if (parsed != null)
                    return parsed;
            }
            catch (Exception e)
            {
                AppLog.Warn($"Failed to parse {ResourceName}.json: {e.Message}; using hardcoded fallbacks");
            }
        }

        return new TtsDefaultsData
        {
            model = "Qwen3-TTS 1.7B CustomVoice",
            speaker = "aiden",
            language = Auto,
            speed = 1.0f,
            temperature = 0.3f,
            slightlyBelow = 0.5f,
            veryFrom = 0.85f
        };
    }

    public void SelectModel(string newModel)
    {
        if (string.IsNullOrEmpty(newModel) || newModel == model)
            return;
        model = newModel;
        var available = AvailableSpeakers;
        if (available.Length > 0 && !available.Contains(speaker))
            speaker = available[0];
        Changed?.Invoke();
    }

    public void SelectSpeaker(string newSpeaker)
    {
        if (string.IsNullOrEmpty(newSpeaker) || newSpeaker == speaker)
            return;
        speaker = newSpeaker;
        Changed?.Invoke();
    }

    public void SelectLanguage(string newLanguage)
    {
        if (string.IsNullOrEmpty(newLanguage) || newLanguage == language)
            return;
        language = newLanguage;
        Changed?.Invoke();
    }

    public void SetSpeakingStyleModifier(string newModifier)
    {
        newModifier ??= "";
        if (newModifier.Length > MaxSpeakingStyleModifierLength)
            newModifier = newModifier.Substring(0, MaxSpeakingStyleModifierLength);
        if (newModifier == speakingStyleModifier)
            return;
        speakingStyleModifier = newModifier;
        Changed?.Invoke();
    }

    public void SetSpeed(float newSpeed)
    {
        var clamped = Mathf.Clamp(newSpeed, MinSpeed, MaxSpeed);
        if (Mathf.Approximately(clamped, speed))
            return;
        speed = clamped;
        Changed?.Invoke();
    }

    public void SetTemperature(float newTemp)
    {
        var clamped = Mathf.Clamp(newTemp, MinTemperature, MaxTemperature);
        if (Mathf.Approximately(clamped, temperature))
            return;
        temperature = clamped;
        Changed?.Invoke();
    }

    /// <summary>Restores all settings to canonical defaults and invokes <see cref="Changed"/>.</summary>
    public void ResetDefaults()
    {
        ApplyDefaults(CanonicalDefaults);
        Changed?.Invoke();
    }

    /// <summary>Creates a TtsSettings instance by parsing defaults and user overrides from raw JSON strings.</summary>
    public static TtsSettings LoadFromText(string defaultsJson, string userOverridesJson)
    {
        var defaults = LoadCanonicalDefaults(defaultsJson);
        var settings = new TtsSettings();
        settings.ApplyDefaults(defaults);
        if (!string.IsNullOrEmpty(userOverridesJson))
            settings.OverlayUserOverrides(userOverridesJson);
        return settings;
    }

    public void OverlayUserOverrides(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return;
        try
        {
            var root = JObject.Parse(json);
            if (root["tts"] is JObject ttsObj)
                ApplyOverrides(ttsObj);
        }
        catch (JsonException e)
        {
            AppLog.Warn($"Failed to parse TTS user overrides: {e.Message}");
        }
    }

    /// <summary>Applies fields present in a <c>tts</c> JSON object, clamping ranges and validating speaker compatibility.</summary>
    public void ApplyOverrides(JObject data)
    {
        if (data == null)
            return;

        if (data["model"] is JValue { Type: JTokenType.String } m && !string.IsNullOrEmpty((string)m))
            model = (string)m;
        if (data["speaker"] is JValue { Type: JTokenType.String } s && !string.IsNullOrEmpty((string)s))
            speaker = (string)s;
        if (data["language"] is JValue { Type: JTokenType.String } l && !string.IsNullOrEmpty((string)l))
            language = (string)l;
        if (data["speakingStyleModifier"] is JValue { Type: JTokenType.String } mod)
        {
            var text = (string)mod ?? "";
            speakingStyleModifier = text.Length > MaxSpeakingStyleModifierLength
                ? text.Substring(0, MaxSpeakingStyleModifierLength)
                : text;
        }
        if (data["speed"] is JValue { Type: JTokenType.Float or JTokenType.Integer } spd)
            speed = Mathf.Clamp((float)spd, MinSpeed, MaxSpeed);
        if (data["temperature"] is JValue { Type: JTokenType.Float or JTokenType.Integer } tmp)
            temperature = Mathf.Clamp((float)tmp, MinTemperature, MaxTemperature);

        // Ensure speaker is valid for the loaded model
        var available = AvailableSpeakers;
        if (available.Length > 0 && !available.Contains(speaker))
            speaker = available[0];
    }

    /// <summary>The choice to save instead of <see cref="Language"/> while a lesson runs, so a crash keeps the choice from before it (#364); null otherwise.</summary>
    public string SavedLanguage { get; set; }

    /// <summary>Serializes the current TTS settings as a <see cref="JObject"/> for <see cref="XrClawConfig.Save"/>.</summary>
    public JObject ToJObject() => new JObject
    {
        ["model"] = model,
        ["speaker"] = speaker,
        ["language"] = SavedLanguage ?? language,
        ["speakingStyleModifier"] = speakingStyleModifier,
        ["speed"] = speed,
        ["temperature"] = temperature
    };

    [Serializable]
    public class TtsDefaultsData
    {
        public string model;
        public string speaker;
        public string language;
        public float speed;
        public float temperature;
        public float slightlyBelow;
        public float veryFrom;
        public CategoryWording[] categories;
    }

    [Serializable]
    public class CategoryWording
    {
        public string name;
        public string slightly;
        public string plain;
        public string very;
    }
}
