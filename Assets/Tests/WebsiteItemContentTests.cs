using Newtonsoft.Json.Linq;
using NUnit.Framework;

// How a website Workspace item's source becomes the URL the Remote Browser opens (#214).
public class WebsiteItemContentTests
{
    const string Gateway = "http://127.0.0.1:18789";

    [Test]
    public void HttpsUrl_PassesThrough()
    {
        var url = WebsiteItemContent.ResolveUrl(Gateway, "https://example.com/fahrplan?x=1", null);

        Assert.That(url, Is.EqualTo("https://example.com/fahrplan?x=1"));
    }

    [Test]
    public void WorkspaceHtmlFile_BecomesTheWebRouteUrlUnderItsKey()
    {
        var url = WebsiteItemContent.ResolveUrl(Gateway, "pages/plan 1.html", "0123abcd");

        Assert.That(url, Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/web/0123abcd/plan%201.html"));
    }

    [Test]
    public void WebVersion_BecomesAQuery_SoAChangedFileOpensADifferentUrl()
    {
        var before = WebsiteItemContent.ResolveUrl(Gateway, "plan.html", "k", "1700000000000");
        var after = WebsiteItemContent.ResolveUrl(Gateway, "plan.html", "k", "1700000005000");

        Assert.That(before, Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/web/k/plan.html?v=1700000000000"));
        Assert.That(after, Is.Not.EqualTo(before));
    }

    [Test]
    public void GatewayBaseUrl_WithTrailingSlashOrWsScheme_IsNormalized()
    {
        Assert.That(WebsiteItemContent.ResolveUrl("ws://127.0.0.1:18789/", "plan.html", "k"),
            Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/web/k/plan.html"));
    }

    [Test]
    public void ResolveUrl_WorkspaceFileThatIsNotHtml_IsNull()
    {
        Assert.That(WebsiteItemContent.ResolveUrl(Gateway, "notes.md", "k"), Is.Null);
    }

    [Test]
    public void WorkspaceHtmlFile_WithoutAKey_HasNoUrl()
    {
        Assert.That(WebsiteItemContent.ResolveUrl(Gateway, "plan.html", null), Is.Null);
    }

    [Test]
    public void ManifestEntry_ReadsTheOptionalWebKey()
    {
        var with = JObject.Parse("{\"id\":\"p\",\"title\":\"P\",\"kind\":\"web\",\"source\":\"plan.html\",\"revision\":1,\"webKey\":\"0123abcd\",\"webVersion\":\"42\"}");
        var without = JObject.Parse("{\"id\":\"n\",\"title\":\"N\",\"kind\":\"markdown\",\"source\":\"n.md\",\"revision\":1}");

        Assert.That(WorkspaceManifestEntry.TryParse(with, out var a), Is.True);
        Assert.That(a.WebKey, Is.EqualTo("0123abcd"));
        Assert.That(a.WebVersion, Is.EqualTo("42"));
        Assert.That(WorkspaceManifestEntry.TryParse(without, out var b), Is.True);
        Assert.That(b.WebKey, Is.Null);
        Assert.That(b.WebVersion, Is.Null);
    }

    [Test]
    public void HttpsGateway_WithLoopbackBridge_RoutesWorkspaceHtmlThroughBridge()
    {
        var url = WebsiteItemContent.ResolveUrl(
            "https://192.168.1.20:18443/openclaw",
            "pages/plan 1.html",
            "0123abcd",
            "1700000000000",
            "http://127.0.0.1:54321");

        Assert.That(url, Is.EqualTo("http://127.0.0.1:54321/xrclaw/workspace/web/0123abcd/plan%201.html?v=1700000000000"));
    }

    [Test]
    public void HttpsGateway_WithLoopbackBridge_ExternalHttpsUrlBypassesBridge()
    {
        var url = WebsiteItemContent.ResolveUrl(
            "https://192.168.1.20:18443/openclaw",
            "https://example.com/fahrplan?x=1",
            null,
            null,
            "http://127.0.0.1:54321");

        Assert.That(url, Is.EqualTo("https://example.com/fahrplan?x=1"));
    }

    [Test]
    public void CableHttpGateway_WithLoopbackBridge_BypassesBridge()
    {
        var url = WebsiteItemContent.ResolveUrl(
            Gateway,
            "plan.html",
            "k",
            "42",
            "http://127.0.0.1:54321");

        Assert.That(url, Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/web/k/plan.html?v=42"));
    }
}
