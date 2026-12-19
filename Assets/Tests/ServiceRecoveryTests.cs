using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ServiceRecoveryTests
{
    [Test]
    public async Task WatchAsync_ShowsTheMissingServices_UntilTheyAreUp_ThenShowsNothing_AndShowsThemAgainWhenOneStops()
    {
        using var up = new FakeHttpServer();
        using var late = new FakeHttpServer();
        var lateUrl = $"http://127.0.0.1:{UnusedPort()}";   // not served yet
        var shown = new List<IReadOnlyList<(string name, string url, string hint)>>();
        var rounds = 0;
        var services = new System.Func<IEnumerable<(string, string, string)>>(() =>
        {
            rounds++;
            if (rounds == 3)
                lateUrl = late.Url;   // the service comes up before the third check
            return new[] { ("Up", up.Url, "hint a"), ("Late", lateUrl, "hint b") };
        });

        using var cancel = new CancellationTokenSource();
        var watching = ServiceRecovery.WatchAsync(services, 3, 0.05f, shown.Add, cancel.Token);
        await TestUtil.WaitUntil(() => shown.Count >= 3);
        Assert.That(shown[2], Is.Null);   // all up: the message goes away
        var upAgain = shown.Count;
        await TestUtil.WaitUntil(() => shown.Count > upAgain);
        Assert.That(shown[upAgain], Is.Null);   // the check goes on
        late.Dispose();   // the service stops while the app runs
        await TestUtil.WaitUntil(() => shown[^1] != null);
        cancel.Cancel();
        Assert.CatchAsync<System.OperationCanceledException>(async () => await watching);

        Assert.That(shown.Count, Is.GreaterThan(3));
        Assert.That(shown[0].Select(m => m.name), Is.EqualTo(new[] { "Late" }));
        Assert.That(shown[0][0].hint, Is.EqualTo("hint b"));
        Assert.That(shown[1], Is.EqualTo(shown[0]));
        Assert.That(shown[^1].Select(m => m.name), Is.EqualTo(new[] { "Late" }));
    }

    [Test]
    public async Task WatchAsync_StopsWhenCancelled()
    {
        var closed = $"http://127.0.0.1:{UnusedPort()}";
        using var cancel = new CancellationTokenSource();
        var shown = new List<IReadOnlyList<(string name, string url, string hint)>>();

        var watching = ServiceRecovery.WatchAsync(() => new[] { ("Gone", closed, "hint") }, 3, 0.05f, shown.Add, cancel.Token);
        await TestUtil.WaitUntil(() => shown.Count > 0);
        cancel.Cancel();

        Assert.CatchAsync<System.OperationCanceledException>(async () => await watching);
    }

    static readonly (string, string, string)[] Two =
    {
        ("OpenClaw Server tunnel", "http://a:1", ServiceCheck.StartServices + " It also opens the tunnel."),
        ("Whisper", "http://a:2", ServiceCheck.StartServices),
    };

    GameObject host, head;

    [TearDown]
    public void TearDown()
    {
        if (host != null)
            Object.DestroyImmediate(host.GetComponent<ServiceRecovery>().Window.gameObject);
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(head);
    }

    ServiceRecovery Recovery(Vector3 headPosition)
    {
        head = new GameObject("Head") { tag = "MainCamera" };
        head.AddComponent<Camera>();
        head.transform.position = headPosition;
        host = new GameObject("ServiceRecovery");
        var recovery = host.AddComponent<ServiceRecovery>();
        return recovery;
    }

    [UnityTest]
    public IEnumerator Show_ListsEachService_WithTheSharedStartSentenceOnce_AndGrowsWithThem()
    {
        var recovery = Recovery(new Vector3(0, 1.6f, 0));
        yield return null;   // Start: there are no services to watch here

        recovery.Show(new[] { Two[1] });
        yield return null;
        yield return null;
        var document = recovery.Window.GetComponentInChildren<UIDocument>();
        var one = document.worldSpaceSize.y;

        recovery.Show(Two);
        yield return null;
        yield return null;

        var texts = document.rootVisualElement.Query<Label>().ToList().Select(l => l.text).ToList();
        CollectionAssert.IsSubsetOf(new[] { "OpenClaw Server tunnel", "http://a:1", "It also opens the tunnel.", "Whisper", "http://a:2" }, texts);
        Assert.That(texts.Count(t => t.Contains(ServiceCheck.StartServices)), Is.EqualTo(1));
        Assert.That(document.worldSpaceSize.y, Is.GreaterThan(one));

        recovery.Show(null);
        Assert.That(recovery.Window.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator TheWindow_AppearsOnlyOnceTheHeadIsTracked_InFrontAtEyeLevel_AndStaysUntilPlacedAgain()
    {
        var recovery = Recovery(Vector3.zero);
        yield return null;
        recovery.Show(Two);
        yield return null;
        var root = recovery.Window.GetComponentInChildren<UIDocument>().rootVisualElement;
        Assert.That(root.style.visibility.value, Is.EqualTo(Visibility.Hidden));

        head.transform.position = new Vector3(0, 1.6f, 0);
        yield return null;
        Assert.That(root.style.visibility.value, Is.EqualTo(Visibility.Visible));
        Assert.That(Vector3.Distance(recovery.Window.position, new Vector3(0, 1.6f, 0.9f)), Is.LessThan(0.001f));

        var moved = new Vector3(0.5f, 1.2f, 0.5f);
        recovery.Window.position = moved;
        recovery.Show(null);
        recovery.Show(Two);
        yield return null;
        Assert.That(recovery.Window.position, Is.EqualTo(moved));

        recovery.PlaceAgain();
        yield return null;
        Assert.That(Vector3.Distance(recovery.Window.position, new Vector3(0, 1.6f, 0.9f)), Is.LessThan(0.001f));
    }

    [UnityTest]
    public IEnumerator TheWindow_IsGrabbedByItsHandleOnly_AndStaysUpright()
    {
        var recovery = Recovery(new Vector3(0, 1.6f, 0));
        yield return null;
        recovery.Show(Two);
        var grab = recovery.Window.GetComponent<XRGrabInteractable>();

        Assert.That(grab.colliders, Is.EqualTo(new[] { recovery.Window.Find("Handle").GetComponent<BoxCollider>() }));
        Assert.That(grab.trackRotation, Is.False);
        // A panel below another panel in the hierarchy is drawn inside it: the handle's look would sit in the window's corner.
        Assert.That(recovery.Window.GetComponent<UIDocument>(), Is.Null);
        yield return null;
        yield return null;
        var height = recovery.Window.GetComponentInChildren<UIDocument>().worldSpaceSize.y * UiKit.MetersPerPixel;
        Assert.That(grab.attachTransform.localPosition.y, Is.EqualTo(-height / 2 - 0.04f).Within(0.001f));
    }

    [Test]
    public async Task WatchAsync_WhenTlsCertificateIsUntrusted_ShowsActionableTlsHint()
    {
        using var ca = TestCertAuthority.Create("XRClaw Recovery CA");
        using var leaf = ca.IssueServerCert(IPAddress.Loopback);
        using var tlsServer = new FakeTlsServer(leaf);
        using var cancel = new CancellationTokenSource();
        var shown = new List<IReadOnlyList<(string name, string url, string hint)>>();
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            XrClawTlsTrust.Current = XrClawTlsTrust.None;

            var watching = ServiceRecovery.WatchAsync(
                () => new[] { ("Whisper", tlsServer.HttpsUrl + "/whisper", ServiceCheck.StartServices) },
                3, 0.05f, shown.Add, cancel.Token);
            await TestUtil.WaitUntil(() => shown.Count > 0);
            cancel.Cancel();
            try { await watching; } catch (System.OperationCanceledException) { }

            StringAssert.Contains(XrClawTlsTrust.TlsFailurePrefix, shown[0][0].hint);
            StringAssert.Contains(XrClawTlsTrust.CaFileName, shown[0][0].hint);
            StringAssert.Contains(XrClawTlsTrust.DefaultTlsActionHint, shown[0][0].hint);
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
