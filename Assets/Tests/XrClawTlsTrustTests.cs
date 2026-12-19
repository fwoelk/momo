using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;

public class XrClawTlsTrustTests
{
    string tempDir;

    [SetUp]
    public void SetUp()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "xrclaw-tls-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        XrClawTlsTrust.Current = null;
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);
    }

    [Test]
    public void FromFile_MissingFile_HasNoLocalCaAndFailsClosed()
    {
        var missingPath = Path.Combine(tempDir, "missing-ca.crt");
        var trust = XrClawTlsTrust.FromFile(missingPath);

        Assert.That(trust.HasLocalCa, Is.False);
        Assert.That(trust.LoadError, Does.Contain(XrClawTlsTrust.CaFileName));

        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        var ok = trust.ValidateCertificate(leaf, null, "127.0.0.1", SslPolicyErrors.RemoteCertificateChainErrors, out var reason);

        Assert.That(ok, Is.False);
        Assert.That(reason, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void FromFile_LoadsValidPemCaFile()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        var caPath = Path.Combine(tempDir, XrClawTlsTrust.CaFileName);
        File.WriteAllText(caPath, ca.CaPem);

        var trust = XrClawTlsTrust.FromFile(caPath);

        Assert.That(trust.HasLocalCa, Is.True);
        Assert.That(trust.LoadError, Is.Null);
    }

    [Test]
    public void FromPem_InvalidPem_FailsClosed()
    {
        var trust = XrClawTlsTrust.FromPem("not a certificate");

        Assert.That(trust.HasLocalCa, Is.False);
        Assert.That(trust.LoadError, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public async Task UnityWebRequest_Https_WithTrustedLocalCa_Succeeds()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
        var handler = XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.Success), request.error);
        Assert.That(request.downloadHandler.text, Is.EqualTo("pong"));
        Assert.That(handler.CertificateRejected, Is.False);
    }

    [Test]
    public async Task UnityWebRequest_Https_WithMissingCa_FailsClosed()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.None;

        LogAssert.ignoreFailingMessages = true;
        try
        {
            using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
            var handler = XrClawTlsTrust.AttachCertificateHandler(request);
            await request.SendWebRequest();

            Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.ConnectionError));
            Assert.That(handler.CertificateRejected, Is.True);
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task UnityWebRequest_Https_WithWrongCa_FailsClosed()
    {
        using var serverCa = TestCertAuthority.Create("Server CA");
        using var clientCa = TestCertAuthority.Create("Other CA");
        using var leaf = serverCa.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(clientCa.CaPem);

        LogAssert.ignoreFailingMessages = true;
        try
        {
            using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
            var handler = XrClawTlsTrust.AttachCertificateHandler(request);
            await request.SendWebRequest();

            Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.ConnectionError));
            Assert.That(handler.CertificateRejected, Is.True);
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task UnityWebRequest_Https_WithMismatchedIpSan_FailsClosed()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Parse("192.168.99.99"));
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        LogAssert.ignoreFailingMessages = true;
        try
        {
            using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
            var handler = XrClawTlsTrust.AttachCertificateHandler(request);
            await request.SendWebRequest();

            Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.ConnectionError));
            Assert.That(handler.CertificateRejected, Is.True);
            StringAssert.Contains("127.0.0.1", handler.FailureReason);
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task UnityWebRequest_Https_WithExpiredLeafCert_FailsClosed()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback, DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow.AddDays(-1));
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        LogAssert.ignoreFailingMessages = true;
        try
        {
            using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
            var handler = XrClawTlsTrust.AttachCertificateHandler(request);
            await request.SendWebRequest();

            Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.ConnectionError));
            Assert.That(handler.CertificateRejected, Is.True);
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task WebSocket_Wss_WithTrustedLocalCa_Succeeds()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        var uri = new Uri(server.WssUrl + "/openclaw");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var ws = await XrClawTlsTrust.ConnectWebSocketAsync(uri, cts.Token);

        Assert.That(ws.State, Is.EqualTo(WebSocketState.Open));
    }

    [Test]
    public async Task WebSocket_Wss_WithWrongCa_FailsClosed()
    {
        using var serverCa = TestCertAuthority.Create("Server CA");
        using var clientCa = TestCertAuthority.Create("Other CA");
        using var leaf = serverCa.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(clientCa.CaPem);

        LogAssert.ignoreFailingMessages = true;
        try
        {
            var uri = new Uri(server.WssUrl + "/openclaw");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            Exception caught = null;
            try
            {
                using var ws = await XrClawTlsTrust.ConnectWebSocketAsync(uri, cts.Token);
            }
            catch (Exception e)
            {
                caught = e;
            }

            Assert.That(caught, Is.Not.Null, "WSS connection must fail closed with untrusted CA");
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task WebSocket_Wss_WithMismatchedIpSan_FailsClosed()
    {
        using var ca = TestCertAuthority.Create("XRClaw Test CA");
        using var leaf = ca.IssueServerCert(IPAddress.Parse("192.168.99.99"));
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        LogAssert.ignoreFailingMessages = true;
        try
        {
            var uri = new Uri(server.WssUrl + "/openclaw");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            Exception caught = null;
            try
            {
                using var ws = await XrClawTlsTrust.ConnectWebSocketAsync(uri, cts.Token);
            }
            catch (Exception e)
            {
                caught = e;
            }

            Assert.That(caught, Is.Not.Null, "WSS connection must fail closed with mismatched IP SAN");
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task WorkspaceHttpClient_GatewayRequest_UsesTrustedLocalCa_AndExternalHttpsDoesNot()
    {
        using var ca = TestCertAuthority.Create("XRClaw Workspace CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf) { ResponseBody = "{\"items\":[]}" };
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        var client = new WorkspaceHttpClient(() => server.HttpsUrl + "/openclaw", () => "gw-token");
        var items = await client.GetManifestAsync();

        Assert.That(items, Is.Empty);
        Assert.That(server.LastPath, Is.EqualTo("/openclaw/xrclaw/workspace"));
        Assert.That(server.LastAuthorization, Is.EqualTo("Bearer gw-token"));

        // External https:// URL (sendGatewayToken == false) must NOT use our local CA handler.
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Exception caught = null;
            try
            {
                await client.GetContentAsync(server.HttpsUrl + "/external.txt");
            }
            catch (Exception e)
            {
                caught = e;
            }
            Assert.That(caught, Is.Not.Null, "External https:// URL must not trust the local XR Claw CA");
        }
        finally
        {
            LogAssert.ignoreFailingMessages = false;
        }
    }

    [Test]
    public async Task OpenClawAgentSession_PostLookAsync_UsesTrustedLocalCa()
    {
        using var ca = TestCertAuthority.Create("XRClaw Look CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf) { ResponseBody = "{\"ok\":true}" };
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);

        var session = new OpenClawAgentSession(() => server.WssUrl + "/openclaw", "agent:xrclaw-dev:xrclaw", () => "look-token");
        await session.PostLookAsync("call-1", new byte[] { 0xFF, 0xD8, 0xFF });

        Assert.That(server.LastPath, Is.EqualTo("/openclaw/xrclaw/look/call-1"));
        Assert.That(server.LastAuthorization, Is.EqualTo("Bearer look-token"));
    }

    [Test]
    public void ValidateCertificate_ThreeLevelChain_WithRootAndIntermediateInPem_SucceedsAndRejectsUntrustedRoot()
    {
        using var root = TestCertAuthority.Create("XRClaw Test Root CA");
        using var intermediate = root.IssueIntermediateCa("XRClaw Test Intermediate CA");
        using var leaf = intermediate.IssueServerCert(IPAddress.Loopback);

        // Bundled root + intermediate succeeds even when presentedChain == null (Unity CertificateHandler).
        var bundledTrust = XrClawTlsTrust.FromPem(root.CaPem + "\n" + intermediate.CaPem);
        Assert.That(bundledTrust.HasLocalCa, Is.True);
        Assert.That(bundledTrust.ValidateCertificate(leaf.RawData, "127.0.0.1", out var reason), Is.True, reason);

        // Intermediate alone (without root) must fail closed.
        var intermediateOnly = XrClawTlsTrust.FromPem(intermediate.CaPem);
        Assert.That(intermediateOnly.HasLocalCa, Is.False);
        Assert.That(intermediateOnly.ValidateCertificate(leaf.RawData, "127.0.0.1", out _), Is.False);

        // A leaf signed by a different root+intermediate must still be rejected even with bundledTrust.
        using var otherRoot = TestCertAuthority.Create("Untrusted Root CA");
        using var otherIntermediate = otherRoot.IssueIntermediateCa("Untrusted Intermediate CA");
        using var untrustedLeaf = otherIntermediate.IssueServerCert(IPAddress.Loopback);
        Assert.That(bundledTrust.ValidateCertificate(untrustedLeaf.RawData, "127.0.0.1", out _), Is.False);
    }

    [Test]
    public async Task UnityWebRequest_Https_ThreeLevelChain_WithRootAndIntermediateInPem_Succeeds()
    {
        using var root = TestCertAuthority.Create("XRClaw Test Root CA");
        using var intermediate = root.IssueIntermediateCa("XRClaw Test Intermediate CA");
        using var leaf = intermediate.IssueServerCert(IPAddress.Loopback);
        using var server = new FakeTlsServer(leaf);
        XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(root.CaPem + "\n" + intermediate.CaPem);

        using var request = UnityWebRequest.Get(server.HttpsUrl + "/ping");
        var handler = XrClawTlsTrust.AttachCertificateHandler(request);
        await request.SendWebRequest();

        Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.Success), request.error);
        Assert.That(request.downloadHandler.text, Is.EqualTo("pong"));
        Assert.That(handler.CertificateRejected, Is.False);
    }
}

/// <summary>Ephemeral in-memory X.509 CA for TLS handshake tests (generated via /usr/bin/openssl for Mono compatibility).</summary>
public sealed class TestCertAuthority : IDisposable
{
    readonly string dir;
    readonly string caKeyPath;
    readonly string caCertPath;
    int serialCounter = 1;

    public X509Certificate2 CaCert { get; }
    public string CaPem { get; }

    TestCertAuthority(string dir, string caKeyPath, string caCertPath, X509Certificate2 caCert, string caPem)
    {
        this.dir = dir;
        this.caKeyPath = caKeyPath;
        this.caCertPath = caCertPath;
        CaCert = caCert;
        CaPem = caPem;
    }

    public static TestCertAuthority Create(string commonName)
    {
        var dir = Path.Combine(Path.GetTempPath(), "xrclaw-ca-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var caKeyPath = Path.Combine(dir, "ca.key");
        var caCertPath = Path.Combine(dir, "ca.crt");
        var caExtPath = Path.Combine(dir, "ca.ext");
        File.WriteAllText(caExtPath,
            "[req]\n" +
            "distinguished_name=dn\n" +
            "x509_extensions=v3_ca\n" +
            "prompt=no\n" +
            "[dn]\n" +
            $"CN={commonName}\n" +
            "[v3_ca]\n" +
            "basicConstraints=critical,CA:TRUE\n" +
            "keyUsage=critical,keyCertSign,cRLSign\n");

        RunOpenSsl($"req -x509 -newkey rsa:2048 -nodes -keyout \"{caKeyPath}\" -out \"{caCertPath}\" -days 30 -config \"{caExtPath}\"");
        var pem = File.ReadAllText(caCertPath);
        var cert = ParseFirstPemCert(pem);
        return new TestCertAuthority(dir, caKeyPath, caCertPath, cert, pem);
    }

    public TestCertAuthority IssueIntermediateCa(string commonName)
    {
        var intDir = Path.Combine(Path.GetTempPath(), "xrclaw-int-ca-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(intDir);
        var intKeyPath = Path.Combine(intDir, "ca.key");
        var intCsrPath = Path.Combine(intDir, "ca.csr");
        var intCertPath = Path.Combine(intDir, "ca.crt");
        var intExtPath = Path.Combine(intDir, "ca.ext");

        File.WriteAllText(intExtPath,
            "[v3_ca]\n" +
            "basicConstraints=critical,CA:TRUE,pathlen:0\n" +
            "keyUsage=critical,keyCertSign,cRLSign\n");

        RunOpenSsl($"req -new -newkey rsa:2048 -nodes -keyout \"{intKeyPath}\" -out \"{intCsrPath}\" -subj \"/CN={commonName}\"");
        RunOpenSsl($"x509 -req -in \"{intCsrPath}\" -CA \"{caCertPath}\" -CAkey \"{caKeyPath}\" -CAcreateserial -out \"{intCertPath}\" -days 15 -sha256 -extfile \"{intExtPath}\" -extensions v3_ca");
        var pem = File.ReadAllText(intCertPath);
        var cert = ParseFirstPemCert(pem);
        return new TestCertAuthority(intDir, intKeyPath, intCertPath, cert, pem);
    }

    public X509Certificate2 IssueServerCert(IPAddress ipSan, DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null)
    {
        var id = serialCounter++;
        var leafKey = Path.Combine(dir, $"leaf-{id}.key");
        var leafCsr = Path.Combine(dir, $"leaf-{id}.csr");
        var leafCert = Path.Combine(dir, $"leaf-{id}.crt");
        var leafPfx = Path.Combine(dir, $"leaf-{id}.p12");
        var extFile = Path.Combine(dir, $"leaf-{id}.ext");

        File.WriteAllText(extFile,
            "[v3_req]\n" +
            "basicConstraints=CA:FALSE\n" +
            "keyUsage=critical,digitalSignature,keyEncipherment\n" +
            "extendedKeyUsage=serverAuth\n" +
            $"subjectAltName=IP:{ipSan}\n");

        RunOpenSsl($"req -new -newkey rsa:2048 -nodes -keyout \"{leafKey}\" -out \"{leafCsr}\" -subj \"/CN={ipSan}\"");

        if (notBefore.HasValue || notAfter.HasValue)
        {
            var dbDir = Path.Combine(dir, $"db-{id}");
            Directory.CreateDirectory(dbDir);
            var indexFile = Path.Combine(dbDir, "index.txt");
            var serialFile = Path.Combine(dbDir, "serial");
            File.WriteAllText(indexFile, "");
            File.WriteAllText(serialFile, $"{id + 100:X4}\n");
            var caConf = Path.Combine(dbDir, "ca.cnf");
            File.WriteAllText(caConf,
                "[ca]\n" +
                "default_ca=CA_default\n" +
                "[CA_default]\n" +
                $"database={indexFile}\n" +
                $"serial={serialFile}\n" +
                $"new_certs_dir={dbDir}\n" +
                $"certificate={caCertPath}\n" +
                $"private_key={caKeyPath}\n" +
                "default_md=sha256\n" +
                "policy=policy_any\n" +
                "[policy_any]\n" +
                "commonName=supplied\n");
            var start = (notBefore ?? DateTimeOffset.UtcNow.AddDays(-1)).ToUniversalTime().ToString("yyMMddHHmmss") + "Z";
            var end = (notAfter ?? DateTimeOffset.UtcNow.AddDays(7)).ToUniversalTime().ToString("yyMMddHHmmss") + "Z";
            RunOpenSsl($"ca -batch -config \"{caConf}\" -in \"{leafCsr}\" -out \"{leafCert}\" -startdate {start} -enddate {end} -extfile \"{extFile}\" -extensions v3_req");
        }
        else
        {
            RunOpenSsl($"x509 -req -in \"{leafCsr}\" -CA \"{caCertPath}\" -CAkey \"{caKeyPath}\" -CAcreateserial -out \"{leafCert}\" -days 7 -sha256 -extfile \"{extFile}\" -extensions v3_req");
        }

        RunOpenSsl($"pkcs12 -export -inkey \"{leafKey}\" -in \"{leafCert}\" -certfile \"{caCertPath}\" -out \"{leafPfx}\" -passout pass:");
        return new X509Certificate2(File.ReadAllBytes(leafPfx), "", X509KeyStorageFlags.Exportable);
    }

    static X509Certificate2 ParseFirstPemCert(string pem)
    {
        var match = Regex.Match(pem, @"-----BEGIN CERTIFICATE-----\s*([A-Za-z0-9+/=\s]+?)\s*-----END CERTIFICATE-----");
        if (!match.Success)
            throw new InvalidOperationException("No certificate block in PEM");
        var b64 = Regex.Replace(match.Groups[1].Value, @"\s+", "");
        return new X509Certificate2(Convert.FromBase64String(b64));
    }

    static void RunOpenSsl(string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "/usr/bin/openssl",
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = System.Diagnostics.Process.Start(psi);
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"openssl failed ({proc.ExitCode}): {stderr}");
    }

    public void Dispose()
    {
        CaCert.Dispose();
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
        catch
        {
        }
    }
}

/// <summary>Minimal in-process TLS HTTP + WebSocket test server backed by TcpListener + SslStream.</summary>
public sealed class FakeTlsServer : IDisposable
{
    readonly TcpListener listener;
    readonly X509Certificate2 serverCert;
    readonly CancellationTokenSource stop = new CancellationTokenSource();

    public int Port { get; }
    public string HttpsUrl => $"https://127.0.0.1:{Port}";
    public string WssUrl => $"wss://127.0.0.1:{Port}";
    public string ResponseBody { get; set; } = "pong";
    public string LastAuthorization { get; private set; }
    public string LastPath { get; private set; }

    public FakeTlsServer(X509Certificate2 serverCert)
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
                if (parts.Length >= 2)
                    LastPath = parts[1];

                var authMatch = Regex.Match(headerText, @"^Authorization:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                LastAuthorization = authMatch.Success ? authMatch.Groups[1].Value.Trim() : null;

                var wsKeyMatch = Regex.Match(headerText, @"^Sec-WebSocket-Key:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (wsKeyMatch.Success)
                {
                    var key = wsKeyMatch.Groups[1].Value.Trim();
                    using var sha1 = SHA1.Create();
                    var accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                    var upgrade =
                        "HTTP/1.1 101 Switching Protocols\r\n" +
                        "Upgrade: websocket\r\n" +
                        "Connection: Upgrade\r\n" +
                        $"Sec-WebSocket-Accept: {accept}\r\n\r\n";
                    var upgradeBytes = Encoding.ASCII.GetBytes(upgrade);
                    await ssl.WriteAsync(upgradeBytes, 0, upgradeBytes.Length);
                    await ssl.FlushAsync();

                    var buf = new byte[1024];
                    while (!stop.IsCancellationRequested)
                    {
                        var read = await ssl.ReadAsync(buf, 0, buf.Length, stop.Token);
                        if (read <= 0)
                            break;
                    }
                    return;
                }

                // Consume Content-Length body if present
                var clMatch = Regex.Match(headerText, @"^Content-Length:\s*(\d+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (clMatch.Success && int.TryParse(clMatch.Groups[1].Value, out var contentLength) && contentLength > 0)
                {
                    var discard = new byte[Math.Min(contentLength, 4096)];
                    var remaining = contentLength;
                    while (remaining > 0)
                    {
                        var n = await ssl.ReadAsync(discard, 0, Math.Min(remaining, discard.Length));
                        if (n <= 0) break;
                        remaining -= n;
                    }
                }

                var bodyBytes = Encoding.UTF8.GetBytes(ResponseBody ?? "");
                var response =
                    "HTTP/1.1 200 OK\r\n" +
                    "Content-Type: application/json\r\n" +
                    $"Content-Length: {bodyBytes.Length}\r\n" +
                    "Connection: close\r\n\r\n";
                var respBytes = Encoding.ASCII.GetBytes(response);
                await ssl.WriteAsync(respBytes, 0, respBytes.Length);
                await ssl.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                await ssl.FlushAsync();
            }
            catch
            {
                // Handshake rejection or client disconnect — expected in negative TLS tests.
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
