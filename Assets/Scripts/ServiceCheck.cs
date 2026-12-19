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

    /// <summary>How to start the XR Claw Server: the start of the hint of each of its services.</summary>
    public const string StartServices = "Start the XR Claw Server from the XR Claw Tray or with ./start-xr-claw-services.sh.";

    /// <summary>
    /// Name, URL and hint of the services of every <see cref="OpenClawClient"/>, <see cref="WhisperServerSTT"/>,
    /// <see cref="VoiceAnalysisServer"/> and <see cref="QwenTtsServerTTS"/> in the scene; the hint says how to start the service.
    /// </summary>
    public static List<(string name, string url, string hint)> FindServices()
    {
        var services = new List<(string, string, string)>();
        services.AddRange(FindObjectsByType<OpenClawClient>().Select(c => ("OpenClaw Server tunnel", c.BaseUrl, StartServices + " It also opens the tunnel to the OpenClaw Server.")));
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
    public static async Awaitable<List<string>> FindUnavailableAsync(IEnumerable<(string name, string url)> services, int timeout) =>
        (await ProbeUnavailableAsync(services, timeout)).Select(f => f.Format()).ToList();

    /// <summary>
    /// Returns structured failure records for every service that does not answer HTTP requests within
    /// <paramref name="timeout"/> seconds. Any HTTP response, also an error status, counts as available.
    /// </summary>
    public static async Awaitable<List<ServiceProbeFailure>> ProbeUnavailableAsync(IEnumerable<(string name, string url)> services, int timeout)
    {
        var wifiMode = XrClawConfig.Current.ServiceHost != null;
        var requests = services.Select(s =>
        {
            var request = UnityWebRequest.Get(s.url);
            var tlsHandler = XrClawTlsTrust.AttachCertificateHandler(request);
            if (wifiMode)
                OpenClawClient.AddToken(request);
            request.timeout = timeout;
            return (s.name, s.url, request, tlsHandler);
        }).ToList();
        var operations = requests.Select(r => r.request.SendWebRequest()).ToList();

        var unavailable = new List<ServiceProbeFailure>();
        for (var i = 0; i < requests.Count; i++)
        {
            await operations[i];
            var (name, url, request, tlsHandler) = requests[i];
            if (request.result == UnityWebRequest.Result.ConnectionError)
            {
                var isTls = XrClawTlsTrust.IsTlsError(tlsHandler, request.error);
                var detail = isTls
                    ? XrClawTlsTrust.FormatTlsFailure(tlsHandler.FailureReason)
                    : request.error;
                unavailable.Add(new ServiceProbeFailure(name, url, isTls, detail));
            }
            request.Dispose();
        }
        return unavailable;
    }

    static void Quit() => AppQuit.Quit(1);
}

/// <summary>Structured failure record for one unreachable service from <see cref="ServiceCheck.ProbeUnavailableAsync"/>.</summary>
public readonly struct ServiceProbeFailure
{
    /// <summary>Display name of the unreachable service.</summary>
    public string Name { get; }
    /// <summary>URL that was probed.</summary>
    public string Url { get; }
    /// <summary>True when the probe failed due to a TLS certificate trust error.</summary>
    public bool IsTlsError { get; }
    /// <summary>Failure detail (actionable TLS guidance when <see cref="IsTlsError"/> is true).</summary>
    public string Detail { get; }

    /// <summary>Creates a structured probe failure record.</summary>
    public ServiceProbeFailure(string name, string url, bool isTlsError, string detail)
    {
        Name = name;
        Url = url;
        IsTlsError = isTlsError;
        Detail = detail;
    }

    /// <summary>Formats this failure as <c>- name (url): detail</c>.</summary>
    public string Format() => $"- {Name} ({Url}): {Detail}";
}
