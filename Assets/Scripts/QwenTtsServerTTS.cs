using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Text-to-speech via the Qwen3-TTS server (tools/tts/tts_server.py, POST /tts), which streams 16-bit PCM while it
/// generates the speech. In Wi-Fi mode the server needs the gateway token, which the request sends as a Bearer header when there
/// is one (ADR 0017). It words the emotion category and intensity it is given as a style instruction
/// (<see cref="Instruction"/>, from <c>Resources/TtsDefaults.json</c>, ADR 0018); the server only speaks it.
/// See docs/operations/text-to-speech.md for how to start the server.
/// </summary>
public class QwenTtsServerTTS : MonoBehaviour, ITextToSpeech
{
    [SerializeField] string baseUrl = "http://127.0.0.1:8100";

    const int TextStartLength = 40;

    /// <summary>Fallback style instruction used when <c>TtsDefaults.json</c> has no category wordings.</summary>
    public const string FallbackNeutralInstruction = "Neutral, even tone.";

    TtsSettings settings;

    public string BaseUrl => XrClawConfig.Current.WithServiceHost(baseUrl);

    /// <summary>The TTS settings that configure model, speaker, speed and temp.</summary>
    public TtsSettings Settings
    {
        get => settings ??= XrClawConfig.Current.Tts;
        set => settings = value;
    }

    /// <summary>The style instruction of the last request, for the TTS tab (#156).</summary>
    public string LastInstruction { get; private set; }

    /// <summary>The raw emotion style instruction of the last request without modifiers, for live preview (#156).</summary>
    public string LastEmotionInstruction { get; private set; }

    /// <summary>The start of the text of the last request, for the TTS tab (#156).</summary>
    public string LastTextStart { get; private set; }

    /// <summary>
    /// Combines the optional speaking style modifier with the emotion style instruction according to model rules (#156, #184).
    /// </summary>
    public static string ComposeInstruction(string model, string styleModifier, string styleInstruction)
    {
        model ??= TtsSettings.Models[0];
        if (model.Contains("0.6B"))
            return styleInstruction;
        if (!string.IsNullOrWhiteSpace(styleModifier))
            return $"{styleModifier.Trim().TrimEnd('.')}. {styleInstruction}";
        return styleInstruction;
    }

    /// <summary>
    /// The style instruction for <paramref name="category"/> at <paramref name="intensity"/> (0..1): "Slightly" below
    /// 0.5, plain below 0.85, "Very" from 0.85, as the wordings and thresholds in <c>TtsDefaults.json</c> say.
    /// A category without wording (every category of another emotion model) gets the wording of neutral.
    /// </summary>
    public static string Instruction(string category, float intensity) =>
        Instruction(category, intensity, TtsSettings.CanonicalDefaults);

    /// <summary>
    /// Resolves the style instruction for <paramref name="category"/> at <paramref name="intensity"/> from the given
    /// <paramref name="defaults"/> table, falling back to <see cref="FallbackNeutralInstruction"/> if no categories are present.
    /// </summary>
    public static string Instruction(string category, float intensity, TtsSettings.TtsDefaultsData defaults)
    {
        if (defaults?.categories == null || defaults.categories.Length == 0)
            return FallbackNeutralInstruction;
        var neutral = defaults.categories.FirstOrDefault(c => c.name == EmotionTranslationPrototype.Neutral)
            ?? defaults.categories[0];
        var wording = defaults.categories.FirstOrDefault(c => string.Equals(c.name, category, StringComparison.OrdinalIgnoreCase))
            ?? neutral;
        return intensity >= defaults.veryFrom ? wording.very
            : intensity < defaults.slightlyBelow ? wording.slightly
            : wording.plain;
    }

    public void Synthesize(SpeechStream stream, string text, string category, float intensity)
    {
        var emotionInstruction = Instruction(category, intensity);
        LastEmotionInstruction = emotionInstruction;
        var instruction = ComposeInstruction(Settings.Model, Settings.SpeakingStyleModifier, emotionInstruction);
        LastInstruction = instruction;
        LastTextStart = text.Length > TextStartLength ? text.Substring(0, TextStartLength) : text;
        AppLog.Log($"TTS request to {BaseUrl.TrimEnd('/')}/tts: {text.Length} characters, {category} at {intensity:0.00}, \"{instruction}\"");
        var requestData = new TtsRequest
        {
            text = text,
            instruct = instruction,
            model = Settings.ModelId,
            speaker = Settings.Speaker,
            language = Settings.VoiceLanguage.ToLowerInvariant(),
            speed = Settings.Speed,
            temperature = Settings.Temperature
        };
        SendAsync(stream, JsonUtility.ToJson(requestData));
    }

    async void SendAsync(SpeechStream stream, string body)
    {
        var clock = Stopwatch.StartNew();
        using var request = new UnityWebRequest(BaseUrl.TrimEnd('/') + "/tts", "POST")
        {
            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" },
        };
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        var handler = new PcmHandler(request, stream, clock);
        request.downloadHandler = handler;
        stream.Cancelled += request.Abort;
        try
        {
            await request.SendWebRequest();
        }
        catch (OperationCanceledException)
        {
            AppLog.Log($"TTS request cancelled after {clock.ElapsedMilliseconds} ms");
            return;   // aborted by SpeechStream.Cancel, which completed the stream
        }
        finally
        {
            stream.Cancelled -= request.Abort;
        }

        if (request.result == UnityWebRequest.Result.Success && stream.SampleRate > 0)
        {
            AppLog.Log($"TTS request done ({request.responseCode}) after {clock.ElapsedMilliseconds} ms");
            stream.Complete();
        }
        else if (!stream.IsComplete)
        {
            AppLog.Warn($"TTS request failed ({request.responseCode}) after {clock.ElapsedMilliseconds} ms: {request.error}");
            stream.Complete($"TTS request failed ({request.responseCode}): {request.error}\n{handler.ErrorText}",
                FailureReason(request.result, request.responseCode, request.error));
        }
    }

    /// <summary>What tells the agent why a request failed (#140): "unreachable", "timeout" or "server error 500". The server's own error text stays in the log.</summary>
    public static string FailureReason(UnityWebRequest.Result result, long responseCode, string error)
    {
        if (error != null && error.IndexOf("timeout", System.StringComparison.OrdinalIgnoreCase) >= 0
            || error != null && error.IndexOf("timed out", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return "timeout";
        if (result == UnityWebRequest.Result.ConnectionError)
            return "unreachable";
        return responseCode > 0 ? $"server error {responseCode}" : "server error";
    }

    /// <summary>Writes the response's 16-bit little-endian PCM samples into the stream as they arrive.</summary>
    class PcmHandler : DownloadHandlerScript
    {
        readonly UnityWebRequest request;
        readonly SpeechStream stream;
        readonly Stopwatch clock;
        readonly StringBuilder errorText = new StringBuilder();
        bool firstAudio = true;
        float[] samples = new float[0];
        int leftover = -1;   // first byte of a sample split between two calls

        public PcmHandler(UnityWebRequest request, SpeechStream stream, Stopwatch clock) : base(new byte[16384])
        {
            this.request = request;
            this.stream = stream;
            this.clock = clock;
        }

        public string ErrorText => errorText.ToString();

        protected override bool ReceiveData(byte[] data, int length)
        {
            if (request.responseCode != 200)
            {
                errorText.Append(Encoding.UTF8.GetString(data, 0, length));
                return true;
            }
            if (stream.SampleRate == 0)
            {
                // e.g. "audio/L16;rate=24000;channels=1"
                var match = Regex.Match(request.GetResponseHeader("Content-Type") ?? "", @"^audio/L16;\s*rate=(\d+)");
                if (!match.Success)
                {
                    errorText.Append("Unexpected Content-Type: " + request.GetResponseHeader("Content-Type"));
                    return false;
                }
                stream.SetSampleRate(int.Parse(match.Groups[1].Value));
            }

            var count = 0;
            if (samples.Length < length / 2 + 1)
                samples = new float[length / 2 + 1];
            var i = 0;
            if (leftover >= 0 && length > 0)
            {
                samples[count++] = (short)(leftover | (data[0] << 8)) / 32768f;
                leftover = -1;
                i = 1;
            }
            for (; i + 1 < length; i += 2)
                samples[count++] = (short)(data[i] | (data[i + 1] << 8)) / 32768f;
            if (i < length)
                leftover = data[i];
            stream.Write(samples, count);
            if (firstAudio && count > 0)
            {
                firstAudio = false;
                AppLog.Log($"TTS first audio chunk after {clock.ElapsedMilliseconds} ms");
            }
            return true;
        }
    }

    [Serializable]
    class TtsRequest
    {
        public string text;
        public string instruct;
        public string model;
        public string speaker;
        public string language;
        public float speed;
        public float temperature;
    }
}
