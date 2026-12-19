using System;

/// <summary>Turns a website item's source into the URL the Panel opens (#214).</summary>
public static class WebsiteItemContent
{
    /// <summary>
    /// An <c>https://</c> source is used as is. A workspace <c>.html</c> file is served by the gateway plugin's web route under its
    /// <paramref name="webKey"/>, because no browser can send the gateway token on a navigation; the page's own relative links then
    /// reach the files beside it. In Wi-Fi HTTPS mode (#339, #404), when <paramref name="loopbackBridgeBaseUrl"/> is supplied,
    /// workspace <c>.html</c> files route through the in-app <c>127.0.0.1</c> bridge while external <c>https://</c> URLs and cable
    /// mode (<c>http://</c>) bypass it. The <paramref name="webVersion"/> of the folder (its newest file time) is a query on that
    /// URL, so the Panel opens it again when a file changed and not when only the title did. Returns null for a workspace file
    /// without a key (a plugin from before the web route) and for a source that is neither https nor a <c>.html</c> file.
    /// </summary>
    public static string ResolveUrl(string gatewayBaseUrl, string source, string webKey, string webVersion = null, string loopbackBridgeBaseUrl = null) =>
        ResolveUrl(gatewayBaseUrl, source, webKey, webVersion,
            string.IsNullOrEmpty(loopbackBridgeBaseUrl) ? (Func<string>)null : () => loopbackBridgeBaseUrl);

    /// <summary>
    /// Overload accepting a lazy <paramref name="loopbackBridgeBaseUrl"/> provider so callers only start the loopback bridge
    /// when a workspace <c>.html</c> item is actually resolved over an <c>https://</c> gateway URL.
    /// </summary>
    public static string ResolveUrl(string gatewayBaseUrl, string source, string webKey, string webVersion, Func<string> loopbackBridgeBaseUrl)
    {
        if (string.IsNullOrEmpty(source))
            return null;
        if (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return source;
        if (string.IsNullOrEmpty(webKey))
            return null;
        if (!source.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            return null;
        var fileName = source.Substring(source.LastIndexOf('/') + 1);
        var normalizedGateway = WorkspaceHttpClient.NormalizeBaseUrl(gatewayBaseUrl);
        var bridgeBase = normalizedGateway.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? loopbackBridgeBaseUrl?.Invoke()
            : null;
        var effectiveBase = !string.IsNullOrEmpty(bridgeBase) ? bridgeBase.TrimEnd('/') : normalizedGateway;
        var url = $"{effectiveBase}/xrclaw/workspace/web/{webKey}/{Uri.EscapeDataString(fileName)}";
        return string.IsNullOrEmpty(webVersion) ? url : $"{url}?v={Uri.EscapeDataString(webVersion)}";
    }
}
