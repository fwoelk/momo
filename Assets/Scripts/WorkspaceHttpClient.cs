using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;

/// <summary>
/// One entry of the workspace manifest kept by the gateway plugin (#219, #232, ADR 0021).
/// </summary>
public sealed class WorkspaceManifestEntry
{
    /// <summary>Stable manifest identifier of the workspace item.</summary>
    public string Id { get; }
    /// <summary>Display title of the workspace item.</summary>
    public string Title { get; }
    /// <summary>Content kind (for example <c>markdown</c>, <c>code</c>, or <c>text</c>).</summary>
    public string Kind { get; }
    /// <summary>Workspace-relative file path or <c>https://</c> URL supplying the item's content.</summary>
    public string Source { get; }
    /// <summary>Monotonically increasing revision number incremented on each update.</summary>
    public int Revision { get; }
    /// <summary>For a website item backed by a workspace file: the path segment under which the gateway plugin serves its folder to the Panel's browser (#214); otherwise null.</summary>
    public string WebKey { get; }
    /// <summary>For the same website item: the newest modification time of the files in its folder; it changes when the page or a file beside it changes (#214), otherwise null.</summary>
    public string WebVersion { get; }

    /// <summary>Creates a manifest entry describing one open shared workspace item.</summary>
    public WorkspaceManifestEntry(string id, string title, string kind, string source, int revision, string webKey = null, string webVersion = null)
    {
        Id = id;
        Title = title;
        Kind = kind;
        Source = source;
        Revision = revision;
        WebKey = webKey;
        WebVersion = webVersion;
    }

    /// <summary>
    /// Parses a manifest entry JSON object (<c>{ id, title, kind, source, revision }</c>, and <c>webKey</c> and <c>webVersion</c> on a website item backed by a workspace file).
    /// Returns false if any required field is missing or invalid.
    /// </summary>
    public static bool TryParse(JObject obj, out WorkspaceManifestEntry entry)
    {
        entry = null;
        if (obj == null)
            return false;

        var id = ((string)obj["id"])?.Trim();
        var title = ((string)obj["title"])?.Trim();
        var kind = ((string)obj["kind"])?.Trim();
        var source = ((string)obj["source"])?.Trim();
        var revToken = obj["revision"];

        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title) ||
            string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(source) ||
            revToken == null || revToken.Type != JTokenType.Integer)
            return false;

        var revision = (int)revToken;
        if (revision < 1)
            return false;

        var webKey = ((string)obj["webKey"])?.Trim();
        var webVersion = ((string)obj["webVersion"])?.Trim();
        entry = new WorkspaceManifestEntry(id, title, kind, source, revision, string.IsNullOrEmpty(webKey) ? null : webKey,
            string.IsNullOrEmpty(webVersion) ? null : webVersion);
        return true;
    }
}

/// <summary>How the gateway answered a click on a task item (#342): ticked in the file, refused because the note changed meanwhile, or failed.</summary>
public enum TaskToggleOutcome { Ok, Outdated, Failed }

/// <summary>The gateway's answer to <see cref="IWorkspaceHttpClient.ToggleTaskAsync"/>: the new revision of the note on <see cref="TaskToggleOutcome.Ok"/>, the reason on <see cref="TaskToggleOutcome.Failed"/>.</summary>
public sealed class TaskToggleResult
{
    public TaskToggleOutcome Outcome { get; }
    public int Revision { get; }
    public string Error { get; }

    TaskToggleResult(TaskToggleOutcome outcome, int revision, string error)
    {
        Outcome = outcome;
        Revision = revision;
        Error = error;
    }

    /// <summary>The revision of an <see cref="Ok"/> answer that could not be read: the note was ticked, but its revision is not known (0 makes the next reconcile reload the note).</summary>
    public const int UnknownRevision = 0;

    public static TaskToggleResult Ok(int revision) => new TaskToggleResult(TaskToggleOutcome.Ok, revision, null);
    public static TaskToggleResult Outdated() => new TaskToggleResult(TaskToggleOutcome.Outdated, 0, null);
    public static TaskToggleResult Failed(string error) => new TaskToggleResult(TaskToggleOutcome.Failed, 0, error);
}

/// <summary>
/// HTTP access to the gateway plugin's shared workspace routes and external <c>https://</c> item sources
/// (#219, ADR 0021).
/// </summary>
public interface IWorkspaceHttpClient
{
    /// <summary>Fetches the current workspace manifest from <c>GET /xrclaw/workspace</c>.</summary>
    Task<IReadOnlyList<WorkspaceManifestEntry>> GetManifestAsync();

    /// <summary>
    /// Downloads the text content of a workspace item: workspace-relative paths via
    /// <c>GET /xrclaw/workspace/files/&lt;path&gt;</c> with the gateway bearer token, or <c>https://</c> URLs directly.
    /// </summary>
    Task<string> GetContentAsync(string source);

    /// <summary>Silently removes an item from the manifest via <c>DELETE /xrclaw/workspace/items/:id</c>.</summary>
    Task DeleteItemAsync(string id);

    /// <summary>
    /// Ticks or unticks the <paramref name="index"/>th task item of a markdown note through
    /// <c>POST /xrclaw/workspace/items/:id/tasks/:index</c>; <paramref name="revision"/> is the one the note was shown at (#342, ADR 0021).
    /// </summary>
    Task<TaskToggleResult> ToggleTaskAsync(string id, int index, bool isChecked, int revision);
    /// <summary>Opens <paramref name="url"/> as a website item via <c>POST /xrclaw/workspace/items</c> (#341); the manifest then has it.</summary>
    Task OpenWebItemAsync(string title, string url);

    /// <summary>The URL the Panel opens for a website item (#214, see <see cref="WebsiteItemContent"/>), or null if it has none.</summary>
    string GetWebUrl(WorkspaceManifestEntry entry);

    /// <summary>Posts a workspace item's scroll state to <c>POST /xrclaw/workspace/scroll/&lt;toolCallId&gt;</c> (#310, ADR 0021).</summary>
    Task PostScrollStateAsync(string toolCallId, WorkspaceScrollState state);
}

/// <summary>
/// Unity <see cref="UnityWebRequest"/> implementation of <see cref="IWorkspaceHttpClient"/> (#219, ADR 0021).
/// </summary>
public sealed class WorkspaceHttpClient : IWorkspaceHttpClient, IDisposable
{
    const int TimeoutSeconds = 15;

    readonly Func<string> baseUrl;
    readonly Func<string> tokenProvider;
    readonly object webBridgeLock = new object();
    WorkspaceWebLoopbackBridge webBridge;
    bool disposed;

    /// <summary>Creates an HTTP client targeting the gateway workspace routes.</summary>
    /// <param name="baseUrl">Gateway HTTP base URL (e.g. <c>http://127.0.0.1:18789</c>), read on each request.</param>
    /// <param name="tokenProvider">Optional bearer token provider; when null, falls back to <see cref="OpenClawClient.AddToken"/>.</param>
    public WorkspaceHttpClient(Func<string> baseUrl, Func<string> tokenProvider = null)
    {
        this.baseUrl = baseUrl ?? throw new ArgumentNullException(nameof(baseUrl));
        this.tokenProvider = tokenProvider;
    }

    /// <summary>
    /// Resolves a workspace item's <paramref name="source"/> to its HTTP request URL and whether the gateway bearer
    /// token should be attached. External <c>https://</c> URLs are fetched directly without sending the gateway token.
    /// </summary>
    public static (string url, bool sendGatewayToken) ResolveContentRequest(string gatewayBaseUrl, string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("Workspace item source cannot be empty.", nameof(source));

        if (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return (source, false);

        var segments = source.TrimStart('/').Split('/');
        var encoded = string.Join("/", segments.Select(Uri.EscapeDataString));
        return ($"{NormalizeBaseUrl(gatewayBaseUrl)}/xrclaw/workspace/files/{encoded}", true);
    }

    internal static string NormalizeBaseUrl(string url) =>
        Regex.Replace((url ?? "").TrimEnd('/'), "^ws", "http", RegexOptions.IgnoreCase);

    public async Task<IReadOnlyList<WorkspaceManifestEntry>> GetManifestAsync()
    {
        var url = NormalizeBaseUrl(baseUrl()) + "/xrclaw/workspace";
        using var request = UnityWebRequest.Get(url);
        request.timeout = TimeoutSeconds;
        AttachToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await SendAsync(request);

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"GET /xrclaw/workspace failed ({request.responseCode}): {request.error}");

        var root = JObject.Parse(request.downloadHandler.text);
        var entries = new List<WorkspaceManifestEntry>();
        if (root["items"] is JArray items)
        {
            foreach (var item in items.OfType<JObject>())
            {
                if (WorkspaceManifestEntry.TryParse(item, out var entry))
                    entries.Add(entry);
                else
                    AppLog.Warn("OpenClaw: skipped malformed workspace manifest entry: " + item.ToString(Newtonsoft.Json.Formatting.None));
            }
        }
        return entries;
    }

    public async Task<string> GetContentAsync(string source)
    {
        var (url, sendGatewayToken) = ResolveContentRequest(baseUrl(), source);
        using var request = UnityWebRequest.Get(url);
        request.timeout = TimeoutSeconds;
        if (sendGatewayToken)
        {
            AttachToken(request);
            XrClawTlsTrust.AttachCertificateHandler(request);
        }
        await SendAsync(request);

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"GET workspace content '{source}' failed ({request.responseCode}): {request.error}");

        return request.downloadHandler.text;
    }

    public async Task DeleteItemAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return;

        var url = NormalizeBaseUrl(baseUrl()) + "/xrclaw/workspace/items/" + Uri.EscapeDataString(id);
        using var request = UnityWebRequest.Delete(url);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = TimeoutSeconds;
        AttachToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await SendAsync(request);

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"DELETE /xrclaw/workspace/items/{id} failed ({request.responseCode}): {request.error}");
    }

    public async Task OpenWebItemAsync(string title, string url)
    {
        var body = new JObject { ["title"] = title, ["source"] = url }.ToString(Newtonsoft.Json.Formatting.None);
        using var request = new UnityWebRequest(NormalizeBaseUrl(baseUrl()) + "/xrclaw/workspace/items", UnityWebRequest.kHttpVerbPOST)
        {
            uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body)) { contentType = "application/json" },
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = TimeoutSeconds,
        };
        AttachToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await SendAsync(request);

        if (request.result != UnityWebRequest.Result.Success)
            throw new Exception($"POST /xrclaw/workspace/items failed ({request.responseCode}): {request.error}");
    }

    /// <inheritdoc/>
    public async Task<TaskToggleResult> ToggleTaskAsync(string id, int index, bool isChecked, int revision)
    {
        var url = NormalizeBaseUrl(baseUrl()) + "/xrclaw/workspace/items/" + Uri.EscapeDataString(id) + "/tasks/" + index;
        var json = new Newtonsoft.Json.Linq.JObject { ["checked"] = isChecked, ["revision"] = revision }.ToString(Newtonsoft.Json.Formatting.None);
        try
        {
            using var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = TimeoutSeconds;
            AttachToken(request);
            XrClawTlsTrust.AttachCertificateHandler(request);
            await SendAsync(request);

            if (request.responseCode == 409)
                return TaskToggleResult.Outdated();
            if (request.result != UnityWebRequest.Result.Success)
                return TaskToggleResult.Failed(PluginError(request.downloadHandler.text)
                    ?? $"POST /xrclaw/workspace/items/{id}/tasks/{index} failed ({request.responseCode}): {request.error}");
            return TaskToggleResult.Ok(RevisionOf(request.downloadHandler.text));
        }
        catch (Exception e)
        {
            return TaskToggleResult.Failed(e.Message);
        }
    }

    // The plugin answers a refusal with { "error": "..." }.
    static string PluginError(string body)
    {
        try
        {
            return (string)Newtonsoft.Json.Linq.JObject.Parse(body)["error"];
        }
        catch (Exception)
        {
            return null;
        }
    }

    // The note is ticked in the file by now, so an answer that cannot be read is not a failure.
    static int RevisionOf(string body)
    {
        try
        {
            return (int)Newtonsoft.Json.Linq.JObject.Parse(body)["item"]["revision"];
        }
        catch (Exception)
        {
            return TaskToggleResult.UnknownRevision;
        }
    }

    /// <inheritdoc/>
    public string GetWebUrl(WorkspaceManifestEntry entry) =>
        entry == null
            ? null
            : WebsiteItemContent.ResolveUrl(baseUrl(), entry.Source, entry.WebKey, entry.WebVersion, () => GetOrStartWebBridge()?.LoopbackBaseUrl);

    WorkspaceWebLoopbackBridge GetOrStartWebBridge()
    {
        lock (webBridgeLock)
        {
            if (disposed)
                return null;
            return webBridge ??= new WorkspaceWebLoopbackBridge(baseUrl);
        }
    }

    /// <summary>Stops the in-app loopback bridge if one was started for Wi-Fi workspace HTML items.</summary>
    public void Dispose()
    {
        WorkspaceWebLoopbackBridge toDispose;
        lock (webBridgeLock)
        {
            disposed = true;
            toDispose = webBridge;
            webBridge = null;
        }
        toDispose?.Dispose();
    }

    /// <inheritdoc/>
    public async Task PostScrollStateAsync(string toolCallId, WorkspaceScrollState state)
    {
        if (string.IsNullOrWhiteSpace(toolCallId))
            return;

        var url = NormalizeBaseUrl(baseUrl()) + "/xrclaw/workspace/scroll/" + Uri.EscapeDataString(toolCallId);
        var json = state.ToJson().ToString(Newtonsoft.Json.Formatting.None);
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        using var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
        request.uploadHandler = new UploadHandlerRaw(bytes);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = TimeoutSeconds;
        AttachToken(request);
        XrClawTlsTrust.AttachCertificateHandler(request);
        await SendAsync(request);

        if (request.result != UnityWebRequest.Result.Success && request.responseCode != 404)
            throw new Exception($"POST /xrclaw/workspace/scroll/{toolCallId} failed ({request.responseCode}): {request.error}");
    }

    void AttachToken(UnityWebRequest request)
    {
        if (tokenProvider != null)
        {
            var token = tokenProvider();
            if (!string.IsNullOrEmpty(token))
                request.SetRequestHeader("Authorization", "Bearer " + token);
            return;
        }
        OpenClawClient.AddToken(request);
    }

    static Task SendAsync(UnityWebRequest request)
    {
        var tcs = new TaskCompletionSource<bool>();
        var op = request.SendWebRequest();
        if (op.isDone)
        {
            tcs.TrySetResult(true);
            return tcs.Task;
        }
        op.completed += _ => tcs.TrySetResult(true);
        return tcs.Task;
    }
}
