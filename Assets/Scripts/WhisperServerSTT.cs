using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Speech-to-text via a whisper.cpp server (whisper-server, POST /inference).
/// See docs/operations/speech-to-text.md for how to install and start the server.
/// </summary>
public class WhisperServerSTT : MonoBehaviour, ISpeechToText
{
    [SerializeField] string baseUrl = "http://127.0.0.1:8080";

    public string BaseUrl => XrClawConfig.Current.WithServiceHost(baseUrl);

    SttSettings settings;

    /// <summary>The settings whose language is sent as the language spoken: its code, or Whisper's automatic language (#302, #361).</summary>
    public SttSettings Settings
    {
        get => settings ??= XrClawConfig.Current.Stt;
        set => settings = value;
    }

    public async Awaitable<Transcription> TranscribeAsync(float[] samples, int sampleRate)
    {
        var wav = Wav.Encode(samples, sampleRate);   // every request is logged, with what came back (#167)
        var form = new List<IMultipartFormSection>
        {
            new MultipartFormFileSection("file", wav, "audio.wav", "audio/wav"),
            new MultipartFormDataSection("response_format", "verbose_json"),
            new MultipartFormDataSection("language", Settings.WhisperLanguageCode),  // overrides the server's -l
        };

        using var request = UnityWebRequest.Post(BaseUrl.TrimEnd('/') + "/inference", form);
        XrClawTlsTrust.AttachCertificateHandler(request);
        if (XrClawConfig.Current.ServiceHost != null)
            OpenClawClient.AddToken(request);
        var clock = Stopwatch.StartNew();
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            AppLog.Log($"Whisper: request of {wav.Length} bytes ({samples.Length} samples) failed after {clock.ElapsedMilliseconds} ms ({request.responseCode}): {request.error}");
            throw new Exception($"Whisper request failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
        }

        var response = JsonUtility.FromJson<InferenceResponse>(request.downloadHandler.text);
        var text = response.text;
        AppLog.Log($"Whisper: {wav.Length} bytes ({samples.Length} samples at {sampleRate} Hz) sent, HTTP {request.responseCode}, {clock.ElapsedMilliseconds} ms, "
            + $"{text?.Length ?? 0} characters{(ISpeechToText.IsEmpty(text) ? ", answer " + request.downloadHandler.text : "")}");
        if (text == null)
            throw new Exception("Unexpected Whisper response: " + request.downloadHandler.text);
        // With --vad the server can break a sentence into lines where it cut out a pause.
        return new Transcription(Regex.Replace(text.Trim(), @"\s*\n\s*", " "), LanguageName(response.language));
    }

    // Whisper names the language in lower case English ("german"); the app's languages start with a capital.
    static string LanguageName(string whisperName) =>
        string.IsNullOrEmpty(whisperName) ? null : char.ToUpperInvariant(whisperName[0]) + whisperName.Substring(1);

    [Serializable] class InferenceResponse { public string text; public string language; }
}
