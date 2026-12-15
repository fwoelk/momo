using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

/// <summary><see cref="WorkspaceHttpClient.ToggleTaskAsync"/> against a fake gateway (#342): the request it sends and how it reads the answers of the plugin's task route.</summary>
[TestFixture]
public class WorkspaceHttpClientToggleTaskTests
{
    FakeHttpServer gateway;
    WorkspaceHttpClient client;

    [SetUp]
    public void SetUp()
    {
        gateway = new FakeHttpServer();
        client = new WorkspaceHttpClient(() => gateway.Url, () => "test-token");
    }

    [TearDown]
    public void TearDown() => gateway.Dispose();

    // the request

    [Test]
    public async Task Request_PostsCheckedAndRevision_ToTheTaskRoute_WithTheToken()
    {
        gateway.ResponseBody = ItemBody(5);

        await client.ToggleTaskAsync("my notes", 3, true, 4);

        var request = gateway.LastRequest;
        Assert.That(request.Method, Is.EqualTo("POST"));
        Assert.That(request.Path, Is.EqualTo("/xrclaw/workspace/items/my%20notes/tasks/3"));
        Assert.That(request.Authorization, Is.EqualTo("Bearer test-token"));
        var body = JObject.Parse(request.BodyText);
        Assert.That((bool)body["checked"], Is.True);
        Assert.That((int)body["revision"], Is.EqualTo(4));
    }

    // the answers

    [Test]
    public async Task Ok_CarriesTheRevisionOfTheAnsweredItem()
    {
        gateway.ResponseBody = ItemBody(5);

        var result = await client.ToggleTaskAsync("notes", 0, true, 4);

        Assert.That(result.Outcome, Is.EqualTo(TaskToggleOutcome.Ok));
        Assert.That(result.Revision, Is.EqualTo(5));
    }

    [Test]
    public async Task Answer409_IsOutdated()
    {
        gateway.StatusCode = 409;
        gateway.ResponseBody = "{\"error\":\"Workspace item \\\"notes\\\" changed\"}";

        var result = await client.ToggleTaskAsync("notes", 0, true, 1);

        Assert.That(result.Outcome, Is.EqualTo(TaskToggleOutcome.Outdated));
    }

    [TestCase(404, "Workspace item \"notes\" has no task item 9.")]
    [TestCase(400, "Workspace item \"notes\" is not a markdown note in a workspace file.")]
    public async Task OtherRefusals_FailWithTheMessageOfThePlugin(int status, string message)
    {
        gateway.StatusCode = status;
        gateway.ResponseBody = new JObject { ["error"] = message }.ToString();

        var result = await client.ToggleTaskAsync("notes", 9, true, 1);

        Assert.That(result.Outcome, Is.EqualTo(TaskToggleOutcome.Failed));
        Assert.That(result.Error, Is.EqualTo(message));
    }

    [Test]
    public async Task Refusal_WithoutAMessage_FailsWithTheStatus()
    {
        gateway.StatusCode = 500;
        gateway.ResponseBody = "not json";

        var result = await client.ToggleTaskAsync("notes", 0, true, 1);

        Assert.That(result.Outcome, Is.EqualTo(TaskToggleOutcome.Failed));
        Assert.That(result.Error, Does.Contain("500"));
    }

    [Test]
    public async Task Answer200_WithoutAReadableItem_IsOkWithAnUnknownRevision_BecauseTheFileWasWritten()
    {
        gateway.ResponseBody = "ok";

        var result = await client.ToggleTaskAsync("notes", 0, true, 1);

        Assert.That(result.Outcome, Is.EqualTo(TaskToggleOutcome.Ok));
        Assert.That(result.Revision, Is.EqualTo(TaskToggleResult.UnknownRevision));
    }

    static string ItemBody(int revision) =>
        new JObject { ["item"] = new JObject { ["id"] = "notes", ["revision"] = revision } }.ToString();
}
