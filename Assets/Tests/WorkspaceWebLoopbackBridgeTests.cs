using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;

public class WorkspaceWebLoopbackBridgeTests
{
    [TearDown]
    public void TearDown()
    {
        XrClawTlsTrust.Current = null;
        XrClawConfig.Current = new XrClawConfig();
    }

    [Test]
    public async Task GetWorkspaceHtml_ForwardsOverPinnedHttps_PreservingStatusContentTypeAndBody()
    {
        using var ca = TestCertAuthority.Create("XRClaw Web Bridge CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        const string html = "<!doctype html><html><body><h1>Hello XR</h1></body></html>";
        using var server = new BridgeTestTlsServer(leaf)
        {
            Handler = (method, path) => (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html)),
        };
        var trust = XrClawTlsTrust.FromPem(ca.CaPem);

        using var bridge = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => trust);

        Assert.That(bridge.LoopbackBaseUrl, Does.StartWith("http://127.0.0.1:"));

        using var req = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/abc123/index.html?v=42");
        await req.SendWebRequest();

        Assert.That(req.result, Is.EqualTo(UnityWebRequest.Result.Success), req.error);
        Assert.That(req.responseCode, Is.EqualTo(200));
        Assert.That(req.GetResponseHeader("Content-Type"), Is.EqualTo("text/html; charset=utf-8"));
        Assert.That(req.downloadHandler.text, Is.EqualTo(html));
        Assert.That(server.LastMethod, Is.EqualTo("GET"));
        Assert.That(server.LastPath, Is.EqualTo("/openclaw/xrclaw/workspace/web/abc123/index.html?v=42"));
    }

    [Test]
    public async Task RelativeAssets_CssJsAndBinaryImage_ForwardOverPinnedHttps()
    {
        using var ca = TestCertAuthority.Create("XRClaw Web Assets CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0xFF, 0x42 };
        using var server = new BridgeTestTlsServer(leaf)
        {
            Handler = (method, path) => path switch
            {
                "/openclaw/xrclaw/workspace/web/k1/style.css" => (200, "text/css", Encoding.UTF8.GetBytes("body{color:red}")),
                "/openclaw/xrclaw/workspace/web/k1/app.js" => (200, "application/javascript", Encoding.UTF8.GetBytes("console.log(1);")),
                "/openclaw/xrclaw/workspace/web/k1/img/logo.png" => (200, "image/png", pngBytes),
                _ => (404, "text/plain", Encoding.UTF8.GetBytes("not found")),
            },
        };
        var trust = XrClawTlsTrust.FromPem(ca.CaPem);

        using var bridge = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => trust);

        using (var css = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/style.css"))
        {
            await css.SendWebRequest();
            Assert.That(css.responseCode, Is.EqualTo(200));
            Assert.That(css.GetResponseHeader("Content-Type"), Is.EqualTo("text/css"));
            Assert.That(css.downloadHandler.text, Is.EqualTo("body{color:red}"));
        }

        using (var js = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/app.js"))
        {
            await js.SendWebRequest();
            Assert.That(js.responseCode, Is.EqualTo(200));
            Assert.That(js.GetResponseHeader("Content-Type"), Is.EqualTo("application/javascript"));
            Assert.That(js.downloadHandler.text, Is.EqualTo("console.log(1);"));
        }

        using (var img = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/img/logo.png"))
        {
            await img.SendWebRequest();
            Assert.That(img.responseCode, Is.EqualTo(200));
            Assert.That(img.GetResponseHeader("Content-Type"), Is.EqualTo("image/png"));
            Assert.That(img.downloadHandler.data, Is.EqualTo(pngBytes));
        }

        using (var missing = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/missing.css"))
        {
            await missing.SendWebRequest();
            Assert.That(missing.responseCode, Is.EqualTo(404));
            Assert.That(missing.GetResponseHeader("Content-Type"), Is.EqualTo("text/plain"));
        }
    }

    [Test]
    public async Task HeadRequest_AndChunkedUpstream_WorkCleanly()
    {
        using var ca = TestCertAuthority.Create("XRClaw Web Head CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        const string body = "<html><body>Chunked response body for testing!</body></html>";
        using var server = new BridgeTestTlsServer(leaf)
        {
            SendChunked = true,
            Handler = (method, path) => (200, "text/html", Encoding.UTF8.GetBytes(body)),
        };
        var trust = XrClawTlsTrust.FromPem(ca.CaPem);

        using var bridge = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => trust);

        using (var head = UnityWebRequest.Head(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/index.html"))
        {
            await head.SendWebRequest();
            Assert.That(head.responseCode, Is.EqualTo(200));
            Assert.That(head.GetResponseHeader("Content-Type"), Is.EqualTo("text/html"));
            Assert.That(server.LastMethod, Is.EqualTo("HEAD"));
        }

        using (var get = UnityWebRequest.Get(bridge.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/index.html"))
        {
            await get.SendWebRequest();
            Assert.That(get.responseCode, Is.EqualTo(200));
            Assert.That(get.downloadHandler.text, Is.EqualTo(body));
        }
    }

    [Test]
    public async Task WrongOrMissingCa_FailsClosedWith502()
    {
        using var serverCa = TestCertAuthority.Create("Server CA");
        using var otherCa = TestCertAuthority.Create("Other CA");
        using var leaf = serverCa.IssueServerCert(IPAddress.Loopback);
        using var server = new BridgeTestTlsServer(leaf)
        {
            Handler = (method, path) => (200, "text/html", Encoding.UTF8.GetBytes("<h1>secret</h1>")),
        };

        LogAssert.ignoreFailingMessages = true;
        try
        {
            using (var bridgeMissing = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => XrClawTlsTrust.None))
            using (var req = UnityWebRequest.Get(bridgeMissing.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/index.html"))
            {
                await req.SendWebRequest();
                Assert.That(req.responseCode, Is.EqualTo(502));
                Assert.That(req.downloadHandler.text, Does.Not.Contain("secret"));
            }

            var wrongTrust = XrClawTlsTrust.FromPem(otherCa.CaPem);
            using (var bridgeWrong = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => wrongTrust))
            using (var req = UnityWebRequest.Get(bridgeWrong.LoopbackBaseUrl + "/xrclaw/workspace/web/k1/index.html"))
            {
                await req.SendWebRequest();
                Assert.That(req.responseCode, Is.EqualTo(502));
                Assert.That(req.downloadHandler.text, Does.Not.Contain("secret"));
            }
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task NonWorkspacePaths_PathTraversal_AndNonGetMethods_AreRejectedWithoutContactingUpstream()
    {
        using var ca = TestCertAuthority.Create("XRClaw Reject CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new BridgeTestTlsServer(leaf);
        var trust = XrClawTlsTrust.FromPem(ca.CaPem);

        using var bridge = new WorkspaceWebLoopbackBridge(() => server.HttpsUrl + "/openclaw", () => trust);

        var blockedPaths = new[]
        {
            "/xrclaw/workspace",
            "/xrclaw/workspace/files/secret.md",
            "/xrclaw/workspace/web",
            "/xrclaw/workspace/web/../files/secret.md",
            "/xrclaw/workspace/web/%2e%2e/files/secret.md",
            "/xrclaw/workspace/web/k1/../../etc/passwd",
            "/whisper/inference",
            "/",
        };

        foreach (var path in blockedPaths)
        {
            var status = await SendRawHttpRequestAsync(bridge.Port, $"GET {path} HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
            Assert.That(status, Is.EqualTo(403), $"Expected 403 for GET {path}");
        }

        var postStatus = await SendRawHttpRequestAsync(bridge.Port,
            "POST /xrclaw/workspace/web/k1/index.html HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        Assert.That(postStatus, Is.EqualTo(403), "POST must be rejected");

        var deleteStatus = await SendRawHttpRequestAsync(bridge.Port,
            "DELETE /xrclaw/workspace/web/k1/index.html HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
        Assert.That(deleteStatus, Is.EqualTo(403), "DELETE must be rejected");

        Assert.That(server.RequestCount, Is.EqualTo(0), "Blocked requests must never reach upstream");
    }

    [Test]
    public async Task Dispose_StopsListenerCleanly()
    {
        var bridge = new WorkspaceWebLoopbackBridge(() => "https://127.0.0.1:18443/openclaw", () => XrClawTlsTrust.None);
        var port = bridge.Port;
        bridge.Dispose();

        Exception caught = null;
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, port);
        }
        catch (Exception e)
        {
            caught = e;
        }

        Assert.That(caught, Is.Not.Null, "Disposed bridge must stop accepting connections");
    }

    [Test]
    public async Task WorkspaceHttpClient_GetWebUrl_InWifiHttpsMode_RoutesWorkspaceHtmlThroughLoopbackBridgeAndServesOverTls()
    {
        using var ca = TestCertAuthority.Create("XRClaw Client Web Bridge CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new BridgeTestTlsServer(leaf)
        {
            Handler = (method, path) => path switch
            {
                "/openclaw/xrclaw/workspace/web/key99/page.html?v=7" =>
                    (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<link rel='stylesheet' href='site.css'><h1>Page</h1>")),
                "/openclaw/xrclaw/workspace/web/key99/site.css" =>
                    (200, "text/css", Encoding.UTF8.GetBytes("h1{color:blue}")),
                _ => (404, "text/plain", Encoding.UTF8.GetBytes("missing")),
            },
        };
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        using var client = new WorkspaceHttpClient(() => server.HttpsUrl + "/openclaw");
        var entry = new WorkspaceManifestEntry("w1", "Page", "web", "pages/page.html", 1, "key99", "7");

        var url = client.GetWebUrl(entry);
        Assert.That(url, Does.StartWith("http://127.0.0.1:"));
        Assert.That(url, Does.EndWith("/xrclaw/workspace/web/key99/page.html?v=7"));

        // Fetch HTML through the resolved loopback URL.
        using (var htmlReq = UnityWebRequest.Get(url))
        {
            await htmlReq.SendWebRequest();
            Assert.That(htmlReq.result, Is.EqualTo(UnityWebRequest.Result.Success), htmlReq.error);
            Assert.That(htmlReq.GetResponseHeader("Content-Type"), Is.EqualTo("text/html; charset=utf-8"));
            Assert.That(htmlReq.downloadHandler.text, Does.Contain("<h1>Page</h1>"));
        }

        // Resolve relative CSS asset against the HTML URL (as Android WebView does) and fetch it.
        var cssUrl = new Uri(new Uri(url), "site.css").AbsoluteUri;
        using (var cssReq = UnityWebRequest.Get(cssUrl))
        {
            await cssReq.SendWebRequest();
            Assert.That(cssReq.result, Is.EqualTo(UnityWebRequest.Result.Success), cssReq.error);
            Assert.That(cssReq.GetResponseHeader("Content-Type"), Is.EqualTo("text/css"));
            Assert.That(cssReq.downloadHandler.text, Is.EqualTo("h1{color:blue}"));
        }
    }

    [Test]
    public void WorkspaceHttpClient_GetWebUrl_ExternalHttpsAndCableMode_BypassLoopbackBridge()
    {
        using var wifiClient = new WorkspaceHttpClient(() => "https://192.168.1.20:18443/openclaw");
        var externalEntry = new WorkspaceManifestEntry("w2", "External", "web", "https://example.com/docs", 1);
        Assert.That(wifiClient.GetWebUrl(externalEntry), Is.EqualTo("https://example.com/docs"));

        using var cableClient = new WorkspaceHttpClient(() => "http://127.0.0.1:18789");
        var localEntry = new WorkspaceManifestEntry("w3", "Local", "web", "index.html", 1, "abc", "9");
        Assert.That(cableClient.GetWebUrl(localEntry), Is.EqualTo("http://127.0.0.1:18789/xrclaw/workspace/web/abc/index.html?v=9"));
    }

#if UNITY_EDITOR
    [Test]
    public void AndroidCleartextManifest_IsRemoved()
    {
        Assert.That(File.Exists("Assets/Scripts/Editor/AndroidCleartextManifest.cs"), Is.False,
            "AndroidCleartextManifest.cs must be removed now that Wi-Fi uses HTTPS and the loopback bridge (#404)");
        var manifestType = Type.GetType("AndroidCleartextManifest, XRClaw.Editor");
        Assert.That(manifestType, Is.Null, "AndroidCleartextManifest type must no longer exist in XRClaw.Editor");
    }

    [Test]
    public void HeadsetBuild_AndProjectSettings_DisallowInsecureHttp()
    {
        Assert.That(UnityEditor.PlayerSettings.insecureHttpOption, Is.EqualTo(UnityEditor.InsecureHttpOption.NotAllowed),
            "ProjectSettings must disallow cleartext HTTP (#404)");

        var headsetBuildSource = File.ReadAllText("Assets/Scripts/Editor/HeadsetBuild.cs");
        Assert.That(headsetBuildSource, Does.Contain("InsecureHttpOption.NotAllowed"),
            "HeadsetBuild.ApplyAndroidSettings must set InsecureHttpOption.NotAllowed (#404)");
        Assert.That(headsetBuildSource, Does.Not.Contain("InsecureHttpOption.AlwaysAllowed"),
            "HeadsetBuild must no longer allow cleartext HTTP (#404)");
    }

    [Test]
    public void AndroidLoopbackNetworkSecurityConfig_BlocksCleartextGloballyAndAllowsLoopbackOnly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "xrclaw-nsc-" + Guid.NewGuid().ToString("N"));
        try
        {
            var mainDir = Path.Combine(tempRoot, "src", "main");
            Directory.CreateDirectory(mainDir);
            var manifestPath = Path.Combine(mainDir, "AndroidManifest.xml");
            File.WriteAllText(manifestPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                "  <application android:usesCleartextTraffic=\"true\" />\n" +
                "</manifest>\n");

            var hookType = Type.GetType("AndroidLoopbackNetworkSecurityConfig, XRClaw.Editor");
            Assert.That(hookType, Is.Not.Null, "AndroidLoopbackNetworkSecurityConfig must exist in XRClaw.Editor");
            var hook = Activator.CreateInstance(hookType);
            hookType.GetMethod("OnPostGenerateGradleAndroidProject").Invoke(hook, new object[] { tempRoot });

            var configPath = Path.Combine(mainDir, "res", "xml", "network_security_config.xml");
            Assert.That(File.Exists(configPath), Is.True);
            var configXml = File.ReadAllText(configPath);
            Assert.That(configXml, Does.Contain("<base-config cleartextTrafficPermitted=\"false\" />"));
            Assert.That(configXml, Does.Contain("<domain includeSubdomains=\"false\">127.0.0.1</domain>"));
            Assert.That(configXml, Does.Contain("<domain includeSubdomains=\"false\">localhost</domain>"));

            var manifestXml = File.ReadAllText(manifestPath);
            Assert.That(manifestXml, Does.Contain("networkSecurityConfig=\"@xml/network_security_config\""));
            Assert.That(manifestXml, Does.Not.Contain("usesCleartextTraffic"));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }
    }
#endif

    static async Task<int> SendRawHttpRequestAsync(int port, string rawRequest)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        using var stream = tcp.GetStream();
        var reqBytes = Encoding.ASCII.GetBytes(rawRequest);
        await stream.WriteAsync(reqBytes, 0, reqBytes.Length);
        await stream.FlushAsync();

        var buf = new byte[512];
        var read = await stream.ReadAsync(buf, 0, buf.Length);
        var firstLine = Encoding.ASCII.GetString(buf, 0, read).Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
        var parts = firstLine.Split(' ');
        return parts.Length >= 2 && int.TryParse(parts[1], out var code) ? code : 0;
    }

    sealed class BridgeTestTlsServer : IDisposable
    {
        readonly TcpListener listener;
        readonly X509Certificate2 serverCert;
        readonly CancellationTokenSource stop = new CancellationTokenSource();

        public int Port { get; }
        public string HttpsUrl => $"https://127.0.0.1:{Port}";
        public Func<string, string, (int status, string contentType, byte[] body)> Handler { get; set; }
        public bool SendChunked { get; set; }
        public int RequestCount { get; private set; }
        public string LastMethod { get; private set; }
        public string LastPath { get; private set; }

        public BridgeTestTlsServer(X509Certificate2 serverCert)
        {
            this.serverCert = serverCert;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _ = AcceptLoop();
        }

        async Task AcceptLoop()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync();
                }
                catch
                {
                    return;
                }
                _ = HandleClient(client);
            }
        }

        async Task HandleClient(TcpClient client)
        {
            using (client)
            using (var ssl = new SslStream(client.GetStream(), false))
            {
                try
                {
                    await ssl.AuthenticateAsServerAsync(serverCert, false, SslProtocols.Tls12, false);
                    var headerText = await ReadHttpHeaders(ssl);
                    if (string.IsNullOrEmpty(headerText))
                        return;

                    var firstLine = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
                    var parts = firstLine.Split(' ');
                    var method = parts.Length >= 1 ? parts[0] : "GET";
                    var path = parts.Length >= 2 ? parts[1] : "/";
                    LastMethod = method;
                    LastPath = path;
                    RequestCount++;

                    var status = 200;
                    var contentType = "text/plain";
                    var bodyBytes = Array.Empty<byte>();
                    if (Handler != null)
                    {
                        var result = Handler(method, path);
                        status = result.status;
                        contentType = result.contentType ?? "application/octet-stream";
                        bodyBytes = result.body ?? Array.Empty<byte>();
                    }

                    var reason = status == 200 ? "OK" : status == 404 ? "Not Found" : "Response";
                    var isHead = string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase);

                    if (SendChunked && !isHead)
                    {
                        var header =
                            $"HTTP/1.1 {status} {reason}\r\n" +
                            $"Content-Type: {contentType}\r\n" +
                            "Transfer-Encoding: chunked\r\n" +
                            "Connection: close\r\n\r\n";
                        var headerBytes = Encoding.ASCII.GetBytes(header);
                        await ssl.WriteAsync(headerBytes, 0, headerBytes.Length);

                        var split = bodyBytes.Length / 2;
                        if (split > 0)
                        {
                            var c1 = Encoding.ASCII.GetBytes($"{split:X}\r\n");
                            await ssl.WriteAsync(c1, 0, c1.Length);
                            await ssl.WriteAsync(bodyBytes, 0, split);
                            await ssl.WriteAsync(new byte[] { (byte)'\r', (byte)'\n' }, 0, 2);
                        }
                        var rem = bodyBytes.Length - split;
                        if (rem > 0)
                        {
                            var c2 = Encoding.ASCII.GetBytes($"{rem:X}\r\n");
                            await ssl.WriteAsync(c2, 0, c2.Length);
                            await ssl.WriteAsync(bodyBytes, split, rem);
                            await ssl.WriteAsync(new byte[] { (byte)'\r', (byte)'\n' }, 0, 2);
                        }
                        var endChunk = Encoding.ASCII.GetBytes("0\r\n\r\n");
                        await ssl.WriteAsync(endChunk, 0, endChunk.Length);
                        await ssl.FlushAsync();
                        return;
                    }

                    var response =
                        $"HTTP/1.1 {status} {reason}\r\n" +
                        $"Content-Type: {contentType}\r\n" +
                        $"Content-Length: {bodyBytes.Length}\r\n" +
                        "Connection: close\r\n\r\n";
                    var respBytes = Encoding.ASCII.GetBytes(response);
                    await ssl.WriteAsync(respBytes, 0, respBytes.Length);
                    if (!isHead && bodyBytes.Length > 0)
                        await ssl.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                    await ssl.FlushAsync();
                }
                catch
                {
                }
            }
        }

        static async Task<string> ReadHttpHeaders(Stream stream)
        {
            var sb = new StringBuilder();
            var buf = new byte[1];
            while (sb.Length < 16384)
            {
                var n = await stream.ReadAsync(buf, 0, 1);
                if (n <= 0)
                    break;
                sb.Append((char)buf[0]);
                if (sb.Length >= 4 &&
                    sb[sb.Length - 4] == '\r' && sb[sb.Length - 3] == '\n' &&
                    sb[sb.Length - 2] == '\r' && sb[sb.Length - 1] == '\n')
                    break;
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
            stop.Dispose();
        }
    }
}
