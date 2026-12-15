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

    static int UnusedPort()
    {
        var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }
}
