using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public class VoiceAnalysisServerTests
{
    FakeHttpServer server;
    GameObject sphere;
    VoiceAnalysisServer voiceAnalysisServer;

    [SetUp]
    public void SetUp()
    {
        server = new FakeHttpServer { ResponseBody = VoiceResponse };

        // Configure the components while inactive so Awake sees the test setup.
        sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.SetActive(false);
        voiceAnalysisServer = sphere.AddComponent<VoiceAnalysisServer>();
        TestUtil.SetField(voiceAnalysisServer, "baseUrl", server.Url + "/");
        sphere.SetActive(true);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.Destroy(sphere);
        server.Dispose();
    }

    [Test]
    public async Task RecognizeAsync_PostsWavToVoiceAndParsesEmotion()
    {
        var emotion = await voiceAnalysisServer.RecognizeAsync(new float[1600], 16000);

        Assert.That(emotion.arousal, Is.EqualTo(0.8f));
        Assert.That(emotion.dominance, Is.EqualTo(0.7f));
        Assert.That(emotion.pleasure, Is.EqualTo(0.9f));
        var request = server.LastRequest;
        Assert.That(request.Method, Is.EqualTo("POST"));
        Assert.That(request.Path, Is.EqualTo("/analysis"));
        Assert.That(request.ContentType, Is.EqualTo("audio/wav"));
        Assert.That(Encoding.ASCII.GetString(request.Body, 0, 4), Is.EqualTo("RIFF"));
        Assert.That(request.Body.Length, Is.EqualTo(44 + 1600 * 2));
    }

    [Test]
    public async Task EveryRequest_SendsTheGatewayTokenAsABearerHeader()
    {
        var originalToken = Environment.GetEnvironmentVariable(TestUtil.TokenEnvVar);
        Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, "test-token");
        try
        {
            server.ResponseBodies["/users"] = "{\"users\": []}";
            server.ResponseBodies["/users/Anna"] = "{\"user\": \"Anna\", \"count\": 1}";

            await voiceAnalysisServer.RecognizeAsync(new float[1600], 16000);
            await voiceAnalysisServer.StoreAsync("Anna", new[] { new[] { 1f } });
            await voiceAnalysisServer.ListUsersAsync();
            await voiceAnalysisServer.DeleteAsync("Anna");

            Assert.That(server.Requests.Select(r => r.Method), Is.EqualTo(new[] { "POST", "POST", "GET", "DELETE" }));
            Assert.That(server.Requests.Select(r => r.Authorization), Has.All.EqualTo("Bearer test-token"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestUtil.TokenEnvVar, originalToken);
        }
    }

    // Assert.ThrowsAsync would block the main thread, which the web request needs to complete.
    [Test]
    public async Task RecognizeAsync_ResponseWithoutValues_Throws()
    {
        server.ResponseBody = "{\"error\": \"nope\"}";

        var error = await Catch(() => voiceAnalysisServer.RecognizeAsync(new float[1600], 16000));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("nope", error.Message);
    }

    [Test]
    public async Task RecognizeAsync_HttpError_Throws()
    {
        server.StatusCode = 400;
        server.ResponseBody = "{\"error\": \"invalid WAV\"}";

        var error = await Catch(() => voiceAnalysisServer.RecognizeAsync(new float[1600], 16000));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("400", error.Message);
        StringAssert.Contains("invalid WAV", error.Message);
    }

    [Test]
    public async Task RecognizeAsync_ParsesVoiceprintAndMatches()
    {
        var recognition = await voiceAnalysisServer.RecognizeAsync(new float[1600], 16000);

        Assert.That(recognition.voiceprint, Is.EqualTo(new[] { 0.6f, 0.8f }));
        Assert.That(recognition.matches, Has.Length.EqualTo(2));
        Assert.That((recognition.matches[0].user, recognition.matches[0].score), Is.EqualTo(("Jane", 0.71f)));
        Assert.That((recognition.matches[1].user, recognition.matches[1].score), Is.EqualTo(("Anna", 0.12f)));
    }

    [Test]
    public async Task RecognizeAsync_ResponseWithoutVoiceprint_Throws()
    {
        server.ResponseBody = "{\"arousal\": 0.8, \"dominance\": 0.7, \"pleasure\": 0.9}";

        var error = await Catch(() => voiceAnalysisServer.RecognizeAsync(new float[1600], 16000));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("Unexpected voice response", error.Message);
    }

    [Test]
    public void ZoneOf_FollowsTheSpeakerThresholdsOfTheSettings()
    {
        var saved = XrClawConfig.Current;
        try
        {
            XrClawConfig.Current = new XrClawConfig();
            XrClawConfig.Current.Speaker.Set(0.7f, 0.5f);

            Assert.That(voiceAnalysisServer.ZoneOf(0.7f), Is.EqualTo(UserRecognition.Zone.Sure));
            Assert.That(voiceAnalysisServer.ZoneOf(0.69f), Is.EqualTo(UserRecognition.Zone.Unsure));
            Assert.That(voiceAnalysisServer.ZoneOf(0.49f), Is.EqualTo(UserRecognition.Zone.Below));
        }
        finally
        {
            XrClawConfig.Current = saved;
        }
    }

    [Test]
    public async Task StoreAsync_PostsTheVoiceprintsToTheUserAndReturnsTheCount()
    {
        server.ResponseBody = "{\"user\": \"Anna Lena\", \"count\": 5}";

        var count = await voiceAnalysisServer.StoreAsync("Anna Lena", new[] { new[] { 0.6f, 0.8f }, new[] { 1f, 0f } });

        Assert.That(count, Is.EqualTo(5));
        Assert.That(server.LastRequest.Path, Is.EqualTo("/users/Anna%20Lena"));
        Assert.That(server.LastRequest.BodyText.Replace(" ", ""), Is.EqualTo("{\"voiceprints\":[[0.6,0.8],[1.0,0.0]]}"));
    }

    [Test]
    public async Task StoreAsync_HttpError_Throws()
    {
        server.StatusCode = 400;
        server.ResponseBody = "{\"error\": \"invalid user name\"}";

        var error = await Catch(() => voiceAnalysisServer.StoreAsync("x/y", new[] { new[] { 1f } }));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("invalid user name", error.Message);
    }

    [Test]
    public async Task ListUsersAsync_GetsTheStoredUsers()
    {
        server.ResponseBodies["/users"] = "{\"users\": [{\"user\": \"Anna\", \"count\": 3}, {\"user\": \"Jane\", \"count\": 1}]}";

        var users = await voiceAnalysisServer.ListUsersAsync();

        Assert.That(server.LastRequest.Method, Is.EqualTo("GET"));
        Assert.That(users.Select(u => (u.user, u.count)), Is.EqualTo(new[] { ("Anna", 3), ("Jane", 1) }));
    }

    [Test]
    public async Task DeleteAsync_DeletesTheUserAndReturnsTheStoredName()
    {
        server.ResponseBodies["/users/Anna%20Lena"] = "{\"user\": \"anna lena\"}";

        var deleted = await voiceAnalysisServer.DeleteAsync("Anna Lena");

        Assert.That(server.LastRequest.Method, Is.EqualTo("DELETE"));
        Assert.That(server.LastRequest.Path, Is.EqualTo("/users/Anna%20Lena"));
        Assert.That(deleted, Is.EqualTo("anna lena"));
    }

    const string VoiceResponse = "{\"arousal\": 0.8, \"dominance\": 0.7, \"pleasure\": 0.9, \"voiceprint\": [0.6, 0.8], " +
                                 "\"matches\": [{\"user\": \"Jane\", \"score\": 0.71}, {\"user\": \"Anna\", \"score\": 0.12}]}";

    static async Task<Exception> Catch<T>(Func<Awaitable<T>> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}
