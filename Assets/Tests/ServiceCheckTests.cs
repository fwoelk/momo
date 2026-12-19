using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using NUnit.Framework;

public class ServiceCheckTests
{
    [Test]
    public async Task FindUnavailableAsync_AnyHttpResponseCountsAsAvailable()
    {
        using var ok = new FakeHttpServer();
        using var notFound = new FakeHttpServer { StatusCode = 404 };

        var unavailable = await ServiceCheck.FindUnavailableAsync(new[] { ("A", ok.Url), ("B", notFound.Url + "/") }, 3);

        Assert.That(unavailable, Is.Empty);
    }

    [Test]
    public async Task FindUnavailableAsync_ReportsServicesWithoutServer()
    {
        using var ok = new FakeHttpServer();
        var closed = $"http://127.0.0.1:{UnusedPort()}";

        var unavailable = await ServiceCheck.FindUnavailableAsync(new[] { ("Running", ok.Url), ("Voice analysis server", closed) }, 3);

        Assert.That(unavailable.Count, Is.EqualTo(1));
        StringAssert.StartsWith($"- Voice analysis server ({closed}): ", unavailable[0]);
    }

    [Test]
    public async Task FindUnavailableAsync_InCableMode_OmitsAuthorizationHeader()
    {
        var savedConfig = XrClawConfig.Current;
        var savedToken = System.Environment.GetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN");
        try
        {
            XrClawConfig.Current = new XrClawConfig();
            System.Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", "cable-token");
            using var ok = new FakeHttpServer();

            var unavailable = await ServiceCheck.FindUnavailableAsync(new[] { ("Whisper", ok.Url) }, 3);

            Assert.That(unavailable, Is.Empty);
            Assert.That(ok.LastRequest.Authorization, Is.Null);
        }
        finally
        {
            XrClawConfig.Current = savedConfig;
            System.Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", savedToken);
        }
    }

    [Test]
    public async Task FindUnavailableAsync_InWifiMode_SendsBearerTokenAndSucceedsOverHttpsWithTrustedCa()
    {
        var savedConfig = XrClawConfig.Current;
        var savedToken = System.Environment.GetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN");
        using var ca = TestCertAuthority.Create("XRClaw ServiceCheck CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var tlsServer = new FakeTlsServer(leaf);
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse(
                "{ \"serviceHost\": \"127.0.0.1\", \"httpsPort\": " + tlsServer.Port + " }", out _);
            XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);
            System.Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", "wifi-probe-token");

            var unavailable = await ServiceCheck.FindUnavailableAsync(
                new[] { ("Whisper", XrClawConfig.Current.WithServiceHost("http://127.0.0.1:8080")) }, 3);

            Assert.That(unavailable, Is.Empty);
            Assert.That(tlsServer.LastPath, Is.EqualTo("/whisper"));
            Assert.That(tlsServer.LastAuthorization, Is.EqualTo("Bearer wifi-probe-token"));
        }
        finally
        {
            XrClawConfig.Current = savedConfig;
            XrClawTlsTrust.Current = null;
            System.Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", savedToken);
        }
    }

    [Test]
    public async Task FindUnavailableAsync_WithUntrustedCa_ReportsActionableTlsFailure()
    {
        using var ca = TestCertAuthority.Create("XRClaw ServiceCheck CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var tlsServer = new FakeTlsServer(leaf);
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            XrClawTlsTrust.Current = XrClawTlsTrust.None;

            var unavailable = await ServiceCheck.FindUnavailableAsync(
                new[] { ("Whisper", tlsServer.HttpsUrl + "/whisper") }, 3);

            Assert.That(unavailable.Count, Is.EqualTo(1));
            StringAssert.Contains(XrClawTlsTrust.TlsFailurePrefix, unavailable[0]);
            StringAssert.Contains(XrClawTlsTrust.CaFileName, unavailable[0]);
            StringAssert.Contains(XrClawTlsTrust.DefaultTlsActionHint, unavailable[0]);
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            XrClawTlsTrust.Current = null;
        }
    }

    static int UnusedPort()
    {
        var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }
}
