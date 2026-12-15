using System;

/// <summary>Turns a website item's source into the URL the Panel opens (#214).</summary>
public static class WebsiteItemContent
{
    /// <summary>
    /// An <c>https://</c> source is used as is. A workspace <c>.html</c> file is served by the gateway plugin's web route under its
    /// <paramref name="webKey"/>, because no browser can send the gateway token on a navigation; the page's own relative links then
    /// reach the files beside it. The <paramref name="webVersion"/> of the folder (its newest file time) is a query on that URL, so the Panel
    /// opens it again when a file changed and not when only the title did. Returns null for a workspace file without a key
    /// (a plugin from before the web route) and for a source that is neither https nor a <c>.html</c> file.
    /// </summary>
    public static string ResolveUrl(string gatewayBaseUrl, string source, string webKey, string webVersion = null)
    {
        if (source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return source;
        if (string.IsNullOrEmpty(webKey))
            return null;
        if (!source.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            return null;
        var fileName = source.Substring(source.LastIndexOf('/') + 1);
        var url = $"{WorkspaceHttpClient.NormalizeBaseUrl(gatewayBaseUrl)}/xrclaw/workspace/web/{webKey}/{Uri.EscapeDataString(fileName)}";
        return string.IsNullOrEmpty(webVersion) ? url : $"{url}?v={Uri.EscapeDataString(webVersion)}";
    }
}
