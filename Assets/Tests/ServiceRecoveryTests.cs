using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public class ServiceRecoveryTests
{
    [Test]
    public void Message_NamesEachMissingServiceWithItsAddressAndHint_AndTheRetryInterval()
    {
        var message = ServiceRecovery.Message(new[] { ("TTS server", "http://192.168.1.20:8100", "start ./start-xr-claw-services.sh"), ("Whisper", "http://192.168.1.20:8080", "start whisper") }, 5);

        StringAssert.Contains("- TTS server (http://192.168.1.20:8100): not reachable, start ./start-xr-claw-services.sh", message);
        StringAssert.Contains("- Whisper (http://192.168.1.20:8080): not reachable, start whisper", message);
        StringAssert.Contains("every 5 seconds", message);
    }

    [Test]
    public async Task WatchAsync_ShowsTheMissingServices_UntilTheyAreUp_ThenShowsNothing_AndStops()
    {
        using var up = new FakeHttpServer();
        using var late = new FakeHttpServer();
        var lateUrl = $"http://127.0.0.1:{UnusedPort()}";   // not served yet
        var shown = new List<string>();
        var rounds = 0;
        var services = new System.Func<IEnumerable<(string, string, string)>>(() =>
        {
            rounds++;
            if (rounds == 3)
                lateUrl = late.Url;   // the service comes up before the third check
            return new[] { ("Up", up.Url, "hint a"), ("Late", lateUrl, "hint b") };
        });

        await ServiceRecovery.WatchAsync(services, 3, 0.05f, shown.Add, CancellationToken.None);

        Assert.That(rounds, Is.EqualTo(3));
        Assert.That(shown.Count, Is.EqualTo(3));
        StringAssert.Contains("- Late (", shown[0]);
        StringAssert.Contains("): not reachable, hint b", shown[0]);
        StringAssert.DoesNotContain("Up:", shown[0]);
        Assert.That(shown[1], Is.EqualTo(shown[0]));
        Assert.That(shown[2], Is.Null);   // all up: the message goes away
    }

    [Test]
    public async Task WatchAsync_StopsWhenCancelled()
    {
        var closed = $"http://127.0.0.1:{UnusedPort()}";
        using var cancel = new CancellationTokenSource();
        var shown = new List<string>();

        var watching = ServiceRecovery.WatchAsync(() => new[] { ("Gone", closed, "hint") }, 3, 0.05f, shown.Add, cancel.Token);
        await TestUtil.WaitUntil(() => shown.Count > 0);
        cancel.Cancel();

        Assert.CatchAsync<System.OperationCanceledException>(async () => await watching);
    }

    [Test]
    public void Show_PutsTheMessageInAWindow_AndHidesIt()
    {
        var go = new GameObject("ServiceRecovery");
        go.SetActive(false);   // no Start: the scene has no services to watch
        var recovery = go.AddComponent<ServiceRecovery>();

        recovery.Show("TTS server: not reachable");
        var window = recovery.Window;
        Assert.That(window.gameObject.activeSelf, Is.True);
        Assert.That(window.GetComponent<UIDocument>().rootVisualElement.Q<Label>(ServiceRecovery.MessageName).text, Is.EqualTo("TTS server: not reachable"));

        recovery.Show(null);
        Assert.That(window.gameObject.activeSelf, Is.False);
        Object.Destroy(go);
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
