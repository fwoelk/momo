using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Client of the voice analysis server (tools/voice_analysis/voice_analysis_server.py). For an utterance it returns the emotion, the voiceprint and
/// its similarity to the stored voiceprint of every user (POST /analysis). It adds voiceprints to a user
/// (POST /users/&lt;name&gt;), lists the stored users (GET /users) and deletes one with their user memory on the gateway
/// (DELETE /users/&lt;name&gt;, #34). Called by <see cref="Pipeline"/> for every utterance; <see cref="ConversationCoordinator"/> shows the result in
/// the Affect tab (voice emotion) and the Speaker tab (voice recognition) of the settings window. In Wi-Fi mode the server needs the gateway token, which every request sends as a
/// Bearer header when there is one (ADR 0017). See docs/operations/voice-analysis.md for how to start the server.
/// </summary>
public class VoiceAnalysisServer : MonoBehaviour, IVoiceAnalysis
{
    [SerializeField] string baseUrl = "http://127.0.0.1:8090";

    public string BaseUrl => XrClawConfig.Current.WithServiceHost(baseUrl);

    [Serializable]
    public class Emotion
    {
        public float arousal = float.NaN;
        public float dominance = float.NaN;
        public float pleasure = float.NaN;
    }

    /// <summary>What the voice analysis server recognized in an utterance: its emotion, voiceprint and matches, highest first.</summary>
    [Serializable]
    public class Recognition : Emotion
    {
        public float[] voiceprint;
        public UserRecognition.Match[] matches;
    }

    [Serializable]
    class StoredUsers
    {
        public UserRecognition.StoredUser[] users;
    }

    /// <summary>Where a score lies against the thresholds of the Speaker tab (<see cref="XrClawConfig.Speaker"/>, #206).</summary>
    public UserRecognition.Zone ZoneOf(float score) => XrClawConfig.Current.Speaker.ZoneOf(score);

    /// <summary>Recognizes the emotion and the voiceprint of <paramref name="samples"/>.</summary>
    public async Awaitable<Recognition> RecognizeAsync(float[] samples, int sampleRate)
    {
        using var request = new UnityWebRequest(BaseUrl.TrimEnd('/') + "/analysis", "POST")
        {
            uploadHandler = new UploadHandlerRaw(Wav.Encode(samples, sampleRate)) { contentType = "audio/wav" },
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = 10,   // the chat waits for the result
        };
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Voice request failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");

        var recognition = JsonUtility.FromJson<Recognition>(request.downloadHandler.text);
        if (float.IsNaN(recognition.arousal) || float.IsNaN(recognition.dominance) || float.IsNaN(recognition.pleasure) ||
            recognition.voiceprint == null || recognition.voiceprint.Length == 0)
            throw new Exception("Unexpected voice response: " + request.downloadHandler.text);
        recognition.matches ??= new UserRecognition.Match[0];
        return recognition;
    }

    /// <summary>Adds <paramref name="voiceprints"/> to the user, created if needed; returns how many the user has now.</summary>
    public async Awaitable<int> StoreAsync(string user, IEnumerable<float[]> voiceprints)
    {
        var body = new JObject { ["voiceprints"] = JArray.FromObject(voiceprints) }.ToString(Newtonsoft.Json.Formatting.None);
        using var request = UnityWebRequest.Post(BaseUrl.TrimEnd('/') + "/users/" + Uri.EscapeDataString(user), body, "application/json");
        request.timeout = 10;
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Storing the voiceprints failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
        return (int)JObject.Parse(request.downloadHandler.text)["count"];
    }

    /// <summary>The users with a stored voiceprint, by name.</summary>
    public async Awaitable<UserRecognition.StoredUser[]> ListUsersAsync()
    {
        using var request = UnityWebRequest.Get(BaseUrl.TrimEnd('/') + "/users");
        request.timeout = 10;
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Listing the stored users failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
        return JsonUtility.FromJson<StoredUsers>(request.downloadHandler.text).users ?? new UserRecognition.StoredUser[0];
    }

    /// <summary>
    /// Deletes the user's user memory on the gateway and then their voiceprint; nothing if the first fails. The name is
    /// matched ignoring case; returns it as it was stored.
    /// </summary>
    public async Awaitable<string> DeleteAsync(string user)
    {
        using var request = UnityWebRequest.Delete(BaseUrl.TrimEnd('/') + "/users/" + Uri.EscapeDataString(user));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = 20;   // the voice analysis server deletes the user memory over SSH first
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Deleting {user} failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
        return (string)JObject.Parse(request.downloadHandler.text)["user"];
    }

    /// <summary>Appends the record of an utterance to the utterance log (POST /log, #236).</summary>
    public async Awaitable LogAsync(UtteranceLogRecord record)
    {
        using var request = UnityWebRequest.Post(BaseUrl.TrimEnd('/') + "/log", JsonUtility.ToJson(record), "application/json");
        request.timeout = 10;
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Logging the utterance failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
    }

    /// <summary>Appends a store record to the utterance log (POST /log, #206). JsonUtility cannot write its lists of voiceprints.</summary>
    public async Awaitable LogAsync(StoreLogRecord record)
    {
        var body = JObject.FromObject(record).ToString(Newtonsoft.Json.Formatting.None);
        using var request = UnityWebRequest.Post(BaseUrl.TrimEnd('/') + "/log", body, "application/json");
        request.timeout = 10;
        OpenClawClient.AddToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"Logging the storing failed ({request.responseCode}): {request.error}\n{request.downloadHandler.text}");
    }
}
