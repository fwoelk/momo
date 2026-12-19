using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>How much <see cref="AppLog"/> writes: errors only, warnings too, or everything.</summary>
public enum LogLevel { Error, Warn, Log }

/// <summary>
/// The settings in <c>xrclaw.json</c>, read once at startup and updated via <see cref="Save"/> when the user changes TTS
/// settings or the affect engine's (<see cref="SaveAffect"/>): on the headset in the app's data folder (<see cref="Application.persistentDataPath"/>, where
/// <c>tools/deploy-headset.sh</c> pushes <c>UserSettings/xrclaw.json</c>), in the Editor in <c>UserSettings/xrclaw.json</c>
/// (not committed). Without the file, or with a broken one, the defaults apply.
/// <code>{ "logLevel": "LOG", "recordAudio": false, "logUtterances": true, "logAffect": true, "serviceHost": "192.168.1.20", "environment": "dev", "tts": { ... },
///   "speaker": { "sureFrom": 0.6, "unknownBelow": 0.45 }, "vad": { "pauseSeconds": 1 },
///   "affect": { "temperament": [0.56, -0.175, 0.4875], "currentHalfLife": 20, "moodHalfLife": 600, "emotionalReaction": true } }</code>
/// </summary>
public sealed class XrClawConfig
{
    public const string FileName = "xrclaw.json";

    /// <summary>Default HTTPS port of the XR Claw Server reverse proxy in Wi-Fi mode (#339, #402).</summary>
    public const int DefaultHttpsPort = 18443;

    /// <summary>What the application logs: ERROR, WARN or LOG (everything). WARN by default.</summary>
    public LogLevel LogLevel { get; private set; } = LogLevel.Warn;

    /// <summary>
    /// Whether the microphone signal is kept and saved as WAV files next to this file, to find out what the microphone
    /// delivers (#130). Off by default: the files hold the user's voice.
    /// </summary>
    public bool RecordAudio { get; private set; }

    /// <summary>Whether the voiceprint, matches, speaker and words of utterances are sent to the voice analysis server's log (#236). On by default.</summary>
    public bool LogUtterances { get; private set; } = true;

    /// <summary>Whether the affect engine's discrete events are written as JSONL to the app's data folder (#255). On by default.</summary>
    public bool LogAffect { get; private set; } = true;

    /// <summary>
    /// The laptop's IPv4 address, the host of the whisper, voice analysis server, TTS and gateway URLs (#116); null for cable mode,
    /// where the services stay at <c>127.0.0.1</c>. Digits and dots only: no port, no hostname.
    /// </summary>
    public string ServiceHost { get; private set; }

    /// <summary>HTTPS/WSS port of the XR Claw Server proxy in Wi-Fi mode (1..65535, default 18443, #402).</summary>
    public int HttpsPort { get; private set; } = DefaultHttpsPort;

    /// <summary>The environment set by <c>"environment": "dev" | "demo"</c> (#202); null without it, or when it is neither.</summary>
    public AppEnvironment? Environment { get; private set; }

    /// <summary>Active TTS configuration and user overrides (#156, #181, #233).</summary>
    public TtsSettings Tts { get; }

    /// <summary>The language of speech-to-text, Auto by default (#361).</summary>
    public SttSettings Stt { get; } = new SttSettings();

    /// <summary>The thresholds of speaker recognition, set in the Speaker tab (#206).</summary>
    public SpeakerThresholds Speaker { get; } = new SpeakerThresholds();

    /// <summary>The silence that ends an utterance, set in the VAD tab (#373).</summary>
    public PauseSettings Pause { get; } = new PauseSettings();

    public XrClawConfig() => Tts = new TtsSettings(Stt);

    /// <summary>
    /// The affect engine's temperament (pleasure, arousal, dominance) and half-lives in seconds, and Emotional reaction,
    /// that the researcher set on the Affect tab (#264, #255); null where the default applies.
    /// </summary>
    public Vector3? Temperament { get; private set; }
    public float? CurrentHalfLife { get; private set; }
    public float? MoodHalfLife { get; private set; }
    public bool? EmotionalReaction { get; private set; }

    /// <summary>File path where settings changes are saved; null disables saving (e.g. in tests).</summary>
    public string SavePath { get; set; }

    /// <summary>The settings of this run; tests replace them.</summary>
    public static XrClawConfig Current { get; set; } = new XrClawConfig();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize() => Current = Application.isEditor
        ? Load(Path.Combine("UserSettings", FileName), Path.Combine(Application.persistentDataPath, FileName))
        : Load(Path.Combine(Application.persistentDataPath, FileName));

    /// <summary>Reads the first of the files that exists; the defaults if there is none or it is broken (that is logged).</summary>
    public static XrClawConfig Load(params string[] files)
    {
        var fallbackPath = files != null && files.Length > 0 && !string.IsNullOrEmpty(files[0])
            ? files[0]
            : null;

        if (files != null)
        {
            foreach (var file in files)
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                    continue;
                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (IOException e)
                {
                    AppLog.Warn($"{file}: cannot be read ({e.Message}); using the defaults");
                    return new XrClawConfig { SavePath = file };
                }
                var config = Parse(text, out var problem);
                config.SavePath = file;
                if (problem != null)
                    AppLog.Warn($"{file}: {problem}; using the defaults for what it cannot read");
                if (config.RecordAudio)
                    AppLog.Warn($"{file}: recordAudio is on, the microphone signal is saved as WAV files in the app's data folder");
                return config;
            }
        }
        return new XrClawConfig { SavePath = fallbackPath };
    }

    static readonly Regex LoopbackServiceUrl = new Regex(
        @"^(http|ws)://127\.0\.0\.1:(18789|8080|8090|8100)(/.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Rewrites loopback XR Claw Server URLs to HTTPS/WSS on <see cref="ServiceHost"/>:<see cref="HttpsPort"/> with their
    /// service path prefix in Wi-Fi mode (#402); unchanged in cable mode.
    /// </summary>
    public string WithServiceHost(string url)
    {
        if (ServiceHost == null || string.IsNullOrEmpty(url))
            return url;
        var match = LoopbackServiceUrl.Match(url);
        if (match.Success)
        {
            var scheme = match.Groups[1].Value.Equals("ws", StringComparison.OrdinalIgnoreCase) ? "wss" : "https";
            var prefix = match.Groups[2].Value switch
            {
                "18789" => "/openclaw",
                "8080" => "/whisper",
                "8090" => "/voice",
                "8100" => "/tts",
                _ => ""
            };
            return $"{scheme}://{ServiceHost}:{HttpsPort}{prefix}{match.Groups[3].Value}";
        }
        return Regex.Replace(url, "^([a-z]+://)[^:/]+", "${1}" + ServiceHost);
    }

    /// <summary>Settings from JSON text. What is missing or unreadable keeps its default; <paramref name="problem"/> says what was.</summary>
    public static XrClawConfig Parse(string json, out string problem)
    {
        var config = new XrClawConfig();
        problem = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            problem = "empty";
            return config;
        }
        JObject root;
        try
        {
            root = JObject.Parse(json);
        }
        catch (JsonException e)
        {
            problem = "not valid JSON (" + e.Message + ")";
            return config;
        }

        if (root["recordAudio"] is JValue { Type: JTokenType.Boolean } recordAudio)
            config.RecordAudio = (bool)recordAudio;
        if (root["logUtterances"] is JValue { Type: JTokenType.Boolean } logUtterances)
            config.LogUtterances = (bool)logUtterances;
        if (root["logAffect"] is JValue { Type: JTokenType.Boolean } logAffect)
            config.LogAffect = (bool)logAffect;
        else if (root["logAffect"] != null)
            problem ??= "logAffect is neither true nor false";

        var logLevelToken = root["logLevel"];
        if (logLevelToken != null && logLevelToken.Type != JTokenType.Null)
        {
            var rawLogLevel = logLevelToken.Type == JTokenType.String ? (string)logLevelToken : logLevelToken.ToString();
            if (!string.IsNullOrEmpty(rawLogLevel))
            {
                var name = Array.Find(Enum.GetNames(typeof(LogLevel)), n => string.Equals(n, rawLogLevel, StringComparison.OrdinalIgnoreCase));
                if (name != null)
                    config.LogLevel = (LogLevel)Enum.Parse(typeof(LogLevel), name);
                else
                    problem = $"logLevel \"{rawLogLevel}\" is none of ERROR, WARN, LOG";
            }
        }

        if (root["serviceHost"] is JValue { Type: JTokenType.String } serviceHostToken)
        {
            var host = ((string)serviceHostToken).Trim();
            if (Regex.IsMatch(host, @"^\d{1,3}(\.\d{1,3}){3}$") && IPAddress.TryParse(host, out _))
                config.ServiceHost = host;
            else
                problem ??= $"serviceHost \"{host}\" is not an IPv4 address (digits and dots, no port)";
        }

        var httpsPortToken = root["httpsPort"];
        if (httpsPortToken != null && httpsPortToken.Type != JTokenType.Null)
        {
            if (httpsPortToken.Type == JTokenType.Integer && (long)httpsPortToken >= 1 && (long)httpsPortToken <= 65535)
                config.HttpsPort = (int)httpsPortToken;
            else
                problem ??= $"httpsPort \"{httpsPortToken}\" is not a port between 1 and 65535";
        }

        var environmentToken = root["environment"];
        var environment = environmentToken is JValue { Type: JTokenType.String } ? AppEnvironments.Parse((string)environmentToken) : null;
        if (environment != null)
            config.Environment = environment;
        else if (environmentToken != null)
            problem ??= $"environment \"{environmentToken}\" is neither \"dev\" nor \"demo\"";

        if (root["tts"] is JObject ttsObj)
            config.Tts.ApplyOverrides(ttsObj);

        if (root["stt"] is JObject sttObj)
            config.Stt.ApplyOverrides(sttObj);

        if (root["speaker"] is JObject speakerObj)
            config.Speaker.ApplyOverrides(speakerObj);

        if (root["vad"] is JObject vadObj)
            config.Pause.ApplyOverrides(vadObj);

        if (root["affect"] is JObject affect)
        {
            if (affect["temperament"] is JArray { Count: 3 } t && t.All(IsNumber))
                config.Temperament = new Vector3((float)t[0], (float)t[1], (float)t[2]);
            else if (affect["temperament"] != null)
                problem ??= "affect.temperament is not three numbers (pleasure, arousal, dominance)";
            config.CurrentHalfLife = HalfLife(affect, "currentHalfLife", ref problem);
            config.MoodHalfLife = HalfLife(affect, "moodHalfLife", ref problem);
            if (affect["emotionalReaction"] is JValue { Type: JTokenType.Boolean } reaction)
                config.EmotionalReaction = (bool)reaction;
            else if (affect["emotionalReaction"] != null)
                problem ??= "affect.emotionalReaction is neither true nor false";
        }

        return config;
    }

    static bool IsNumber(JToken token) => token.Type is JTokenType.Integer or JTokenType.Float;

    // A half-life in seconds, more than 0; null if it is missing or not one (that is a problem).
    static float? HalfLife(JObject affect, string key, ref string problem)
    {
        var token = affect[key];
        if (token == null)
            return null;
        if (IsNumber(token) && (float)token > 0)
            return (float)token;
        problem ??= $"affect.{key} is not a number of seconds above 0";
        return null;
    }

    /// <summary>
    /// Gives <paramref name="pipeline"/> the saved Emotional reaction, and its affect engine the saved temperament and
    /// half-lives; Momo starts at her temperament.
    /// </summary>
    public void ApplyAffect(Pipeline pipeline)
    {
        var engine = pipeline.Affect;
        if (EmotionalReaction is { } on)
            engine.Reacting = on;
        if (Temperament is { } temperament)
            engine.Temperament = temperament;
        if (CurrentHalfLife is { } current)
            engine.CurrentHalfLife = current;
        if (MoodHalfLife is { } mood)
            engine.MoodHalfLife = mood;
        engine.Reset();
    }

    /// <summary>
    /// Takes Emotional reaction of <paramref name="pipeline"/> and the temperament and half-lives of its affect engine, and
    /// saves them with <see cref="Save"/>.
    /// </summary>
    public void SaveAffect(Pipeline pipeline)
    {
        EmotionalReaction = pipeline.EmotionalReaction;
        var engine = pipeline.Affect;
        Temperament = engine.Temperament;
        CurrentHalfLife = engine.CurrentHalfLife;
        MoodHalfLife = engine.MoodHalfLife;
        Save();
    }

    /// <summary>
    /// Saves the <c>tts</c> section, and the <c>affect</c> settings that are set, to <paramref name="file"/> via JObject
    /// merge, preserving all other keys.
    /// </summary>
    public void Save(string file = null)
    {
        file ??= SavePath;
        if (string.IsNullOrEmpty(file))
            return;
        try
        {
            var root = new JObject();
            if (File.Exists(file))
            {
                var existingText = File.ReadAllText(file);
                if (!string.IsNullOrWhiteSpace(existingText))
                {
                    try
                    {
                        root = JObject.Parse(existingText);
                    }
                    catch (JsonException e)
                    {
                        AppLog.Warn($"{file}: malformed JSON ({e.Message}); writing fresh settings file");
                        root = new JObject();
                    }
                }
            }

            root["tts"] = Tts.ToJObject();
            root["stt"] = Stt.ToJObject();
            root["speaker"] = Speaker.ToJObject();
            root["vad"] = Pause.ToJObject();
            var affect = root["affect"] as JObject ?? new JObject();
            if (Temperament is { } t)
                affect["temperament"] = new JArray(t.x, t.y, t.z);
            if (CurrentHalfLife is { } current)
                affect["currentHalfLife"] = current;
            if (MoodHalfLife is { } mood)
                affect["moodHalfLife"] = mood;
            if (EmotionalReaction is { } on)
                affect["emotionalReaction"] = on;
            if (affect.Count > 0)
                root["affect"] = affect;

            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(file, root.ToString(Formatting.Indented));
        }
        catch (Exception e)
        {
            AppLog.Warn($"Failed to save settings to {file}: {e.Message}");
        }
    }
}
