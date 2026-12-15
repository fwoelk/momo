using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Checks at startup that the services XR Claw needs are reachable: the OpenClaw gateway, whisper-server,
/// the voice analysis server and the TTS server, at the URLs of every <see cref="OpenClawClient"/>,
/// <see cref="WhisperServerSTT"/>, <see cref="VoiceAnalysisServer"/> and <see cref="QwenTtsServerTTS"/> in the scene. If one is not, logs an error and quits (leaves Play mode
/// in the Editor). Start the services with ./start-xr-claw-services.sh (see docs/operations/README.md). This is the desktop scene's
/// response; the headset scene uses <see cref="ServiceRecovery"/>, which keeps the app running.
/// </summary>
public class ServiceCheck : MonoBehaviour
{
    [Tooltip("Seconds to wait for each service.")]
    [SerializeField] int timeout = 3;

    /// <summary>
    /// Name, URL and hint of the services of every <see cref="OpenClawClient"/>, <see cref="WhisperServerSTT"/>,
    /// <see cref="VoiceAnalysisServer"/> and <see cref="QwenTtsServerTTS"/> in the scene; the hint says how to start the service.
    /// </summary>
    public static List<(string name, string url, string hint)> FindServices()
    {
        const string StartServices = "start the XR Claw Server with ./start-xr-claw-services.sh";
        var services = new List<(string, string, string)>();
        services.AddRange(FindObjectsByType<OpenClawClient>().Select(c => ("OpenClaw Server tunnel", c.BaseUrl, StartServices + ", which opens the tunnel to the OpenClaw Server")));
        services.AddRange(FindObjectsByType<WhisperServerSTT>().Select(c => ("Whisper", c.BaseUrl, StartServices)));
        services.AddRange(FindObjectsByType<VoiceAnalysisServer>().Select(c => ("Voice analysis server", c.BaseUrl, StartServices)));
        services.AddRange(FindObjectsByType<QwenTtsServerTTS>().Select(c => ("TTS server", c.BaseUrl, StartServices)));
        return services;
    }

    async void Start()
    {
        var unavailable = await FindUnavailableAsync(FindServices().Select(s => (s.name, s.url)), timeout);
        if (unavailable.Count == 0)
            return;
        AppLog.Error("XR Claw cannot start, these parts of the XR Claw Server are not available " +
                       "(start it with ./start-xr-claw-services.sh, see docs/operations/README.md):\n" + string.Join("\n", unavailable));
        Quit();
    }

    /// <summary>
    /// Returns "- name (url): error" for every service that does not answer HTTP requests within
    /// <paramref name="timeout"/> seconds. Any HTTP response, also an error status, counts as available.
    /// </summary>
    public static async Awaitable<List<string>> FindUnavailableAsync(IEnumerable<(string name, string url)> services, int timeout)
    {
        var requests = services.Select(s => (s.name, s.url, request: UnityWebRequest.Get(s.url))).ToList();
        var operations = requests.Select(r =>
        {
            r.request.timeout = timeout;
            return r.request.SendWebRequest();
        }).ToList();

        var unavailable = new List<string>();
        for (var i = 0; i < requests.Count; i++)
        {
            await operations[i];
            var (name, url, request) = requests[i];
            if (request.result == UnityWebRequest.Result.ConnectionError)
                unavailable.Add($"- {name} ({url}): {request.error}");
            request.Dispose();
        }
        return unavailable;
    }

    static void Quit() => AppQuit.Quit(1);
}
