using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// The OpenClaw gateway in the scene: the agent session of XR Claw on it (<see cref="Session"/>), followed over the
/// gateway's WebSocket while this component is enabled (#49, ADR 0015), its LLM and thinking level
/// (<see cref="Settings"/>), and the shared workspace synchronizer (<see cref="Workspace"/>, #219, #220, #232, ADR 0021).
/// The key of the agent session is always the same, made of the agent of the <see cref="Environment"/> and <see cref="SessionUser"/>, so every start
/// reuses one agent session instead of creating a new one. That one agent session is shared by all users: the cue line
/// of each message (<see cref="Cue"/>, ADR 0014) tells the agent who speaks.
/// Token: env var OPENCLAW_GATEWAY_TOKEN, or the file UserSettings/OpenClawToken.txt (not committed), or on the
/// headset the file OpenClawToken.txt in the app's data folder (<see cref="Application.persistentDataPath"/>).
/// </summary>
public class OpenClawClient : MonoBehaviour
{
    [SerializeField] string baseUrl = "http://127.0.0.1:18789";
    [Tooltip("The environment, and so the agent, unless the build or xrclaw.json sets it (#202, ADR 0026).")]
    [SerializeField] AppEnvironment environment = AppEnvironment.Dev;
    [Tooltip("Part of the key of the agent session on the OpenClaw Server: the same value always gives the same session.")]
    [SerializeField] string sessionUser = "xrclaw";
    [SerializeField, TextArea] string testMessage = "Hello from Unity!";

    const string TokenEnvVar = "OPENCLAW_GATEWAY_TOKEN";
    const string TokenFileName = "OpenClawToken.txt";
    const string TokenFile = "UserSettings/" + TokenFileName;

    OpenClawAgentSession session;
    ModelSettings settings;
    WorkspaceSync workspace;

    public string BaseUrl => XrClawConfig.Current.WithServiceHost(baseUrl);

    /// <summary>Part of the key of the agent session; it never changes, whoever speaks, so the agent session stays the same.</summary>
    public string SessionUser => sessionUser;

    /// <summary>The agent session of XR Claw on the gateway.</summary>
    public OpenClawAgentSession Session => session ??= new OpenClawAgentSession(
        () => Regex.Replace(BaseUrl.TrimEnd('/'), "^http", "ws"),
        AppEnvironments.SessionKeyOf(Environment, sessionUser),
        LoadToken);

    /// <summary>The environment of this run, and so its agent (#202, #203): see <see cref="AppEnvironments.Resolve"/>.</summary>
    public AppEnvironment Environment => AppEnvironments.Resolve(AppVersion.BuiltEnvironment, XrClawConfig.Current.Environment, environment);

    /// <summary>The LLM and the thinking level of the agent session.</summary>
    public ModelSettings Settings => settings ??= new ModelSettings(Session);

    /// <summary>Synchronizes shared workspace items with the gateway manifest and provides workspace and attention cues (#219, #220, #232, ADR 0021).</summary>
    public WorkspaceSync Workspace => workspace ??= new WorkspaceSync(Session, new WorkspaceHttpClient(() => BaseUrl));

    void OnEnable()
    {
        _ = Settings;   // follows the connection from its start
        _ = Workspace;
        Session.Start();
    }

    void OnDisable() => Session.Stop();

    void OnDestroy() => workspace?.Dispose();

    [ContextMenu("Send Test Message")]
    void SendTestMessage()
    {
        var reply = Session.Send(testMessage);
        reply.Changed += () =>
        {
            if (reply.State == ReplyState.Done)
                AppLog.Log("OpenClaw: " + reply.Text);
            else if (reply.IsOver)
                AppLog.Error("OpenClaw: " + reply.Error);
        };
    }

    /// <summary>The gateway token; throws if there is none.</summary>
    public static string LoadToken() => LoadToken(System.Environment.GetEnvironmentVariable(TokenEnvVar), TokenFiles);

    /// <summary>
    /// The files that can hold the token, in order: <c>UserSettings/</c> in the Editor, then the app's data folder,
    /// where the deploy script puts it on the headset (#102).
    /// </summary>
    public static string[] TokenFiles { get; private set; } = { TokenFile };

    // Application.persistentDataPath is read once on the main thread; the session asks for the token from its connect loop.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void CacheTokenFiles() =>
        TokenFiles = new[] { TokenFile, Path.Combine(Application.persistentDataPath, TokenFileName) };

    /// <summary>The first source that has a token: <paramref name="envValue"/>, then the first of <paramref name="files"/> that exists.</summary>
    public static string LoadToken(string envValue, params string[] files)
    {
        var token = TryLoadToken(envValue, files);
        if (token == null)
            throw new Exception($"No OpenClaw token: set {TokenEnvVar} or create {string.Join(" or ", files)}.");
        return token;
    }

    /// <summary>The gateway token from the environment variable or the token files, or null if there is none.</summary>
    public static string TryLoadToken() => TryLoadToken(System.Environment.GetEnvironmentVariable(TokenEnvVar), TokenFiles);

    /// <summary>Like <see cref="LoadToken(string, string[])"/>, but null if there is no token.</summary>
    public static string TryLoadToken(string envValue, params string[] files)
    {
        var token = envValue;
        foreach (var file in files)
        {
            if (!string.IsNullOrEmpty(token))
                break;
            if (File.Exists(file))
                token = File.ReadAllText(file).Trim();
        }
        return string.IsNullOrEmpty(token) ? null : token;
    }

    /// <summary>
    /// Sends the gateway token as a Bearer header, if there is one: the voice analysis server and the TTS server require it in
    /// Wi-Fi mode (ADR 0017) and ignore it otherwise.
    /// </summary>
    public static void AddToken(UnityWebRequest request)
    {
        var token = TryLoadToken();
        if (token != null)
            request.SetRequestHeader("Authorization", "Bearer " + token);
    }
}
