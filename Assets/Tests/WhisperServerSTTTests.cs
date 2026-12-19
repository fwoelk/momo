using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public class WhisperServerSTTTests
{
    FakeHttpServer server;
    GameObject go;
    WhisperServerSTT stt;

    [SetUp]
    public void SetUp()
    {
        server = new FakeHttpServer { ResponseBody = "{\"text\":\" Hello world\\n\"}" };
        go = new GameObject("WhisperServerSTT");
        stt = go.AddComponent<WhisperServerSTT>();
        TestUtil.SetField(stt, "baseUrl", server.Url + "/");
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.Destroy(go);
        server.Dispose();
    }

    [Test]
    public async Task TranscribeAsync_PostsMultipartToInferenceAndReturnsTrimmedText()
    {
        var text = (await stt.TranscribeAsync(new float[16], 16000)).Text;

        Assert.That(text, Is.EqualTo("Hello world"));
        var request = server.LastRequest;
        Assert.That(request.Method, Is.EqualTo("POST"));
        Assert.That(request.Path, Is.EqualTo("/inference"));
        StringAssert.StartsWith("multipart/form-data", request.ContentType);
        StringAssert.Contains("name=\"file\"; filename=\"audio.wav\"", request.BodyText);
        StringAssert.Contains("name=\"response_format\"", request.BodyText);
    }

    [TestCase("English", "en")]
    [TestCase("French", "fr")]
    [TestCase("German", "de")]
    public async Task TranscribeAsync_FixedLanguage_SendsItsCodeAsWhisperLanguage(string language, string code)
    {
        var settings = new SttSettings();
        settings.SelectLanguage(language);
        stt.Settings = settings;

        await stt.TranscribeAsync(new float[16], 16000);

        StringAssert.IsMatch($"name=\"language\"[^\r\n]*\r\n(Content-Type:[^\r\n]*\r\n)?\r\n{code}\r\n", server.LastRequest.BodyText);
    }

    [Test]
    public async Task TranscribeAsync_Auto_SendsWhisperAutomaticLanguage()
    {
        stt.Settings = new SttSettings();

        await stt.TranscribeAsync(new float[16], 16000);

        StringAssert.IsMatch("name=\"language\"[^\r\n]*\r\n(Content-Type:[^\r\n]*\r\n)?\r\n" + "auto\r\n", server.LastRequest.BodyText);
    }

    [Test]
    public async Task TranscribeAsync_AsksForTheResponseFormatThatCarriesTheLanguage()
    {
        await stt.TranscribeAsync(new float[16], 16000);

        StringAssert.IsMatch("name=\"response_format\"[^\r\n]*\r\n(Content-Type:[^\r\n]*\r\n)?\r\nverbose_json\r\n", server.LastRequest.BodyText);
    }

    [TestCase("german", "German")]
    [TestCase("english", "English")]
    [TestCase("spanish", "Spanish")]
    public async Task TranscribeAsync_ReturnsTheDetectedLanguageWithTheText(string whisperName, string expected)
    {
        server.ResponseBody = "{\"task\":\"transcribe\",\"language\":\"" + whisperName + "\",\"text\":\" Hallo\\n\"}";

        var result = await stt.TranscribeAsync(new float[16], 16000);

        Assert.That(result.Text, Is.EqualTo("Hallo"));
        Assert.That(result.Language, Is.EqualTo(expected));
    }

    [Test]
    public async Task TranscribeAsync_AnswerWithoutLanguage_HasNone()
    {
        var result = await stt.TranscribeAsync(new float[16], 16000);

        Assert.That(result.Language, Is.Null);
    }

    [Test]
    public async Task TranscribeAsync_SendsMono16BitWav()
    {
        var samples = new[] { 0f, 1f, -1f, 0.5f, 2f, -2f };
        await stt.TranscribeAsync(samples, 22050);

        var body = server.LastRequest.Body;
        var wav = IndexOf(body, "RIFF");
        Assert.That(wav, Is.GreaterThanOrEqualTo(0), "No WAV data in request.");
        Assert.That(Encoding.ASCII.GetString(body, wav + 8, 8), Is.EqualTo("WAVEfmt "));
        Assert.That(BitConverter.ToInt32(body, wav + 4), Is.EqualTo(36 + samples.Length * 2), "RIFF size");
        Assert.That(BitConverter.ToInt16(body, wav + 20), Is.EqualTo(1), "PCM format");
        Assert.That(BitConverter.ToInt16(body, wav + 22), Is.EqualTo(1), "channels");
        Assert.That(BitConverter.ToInt32(body, wav + 24), Is.EqualTo(22050), "sample rate");
        Assert.That(BitConverter.ToInt32(body, wav + 28), Is.EqualTo(22050 * 2), "byte rate");
        Assert.That(BitConverter.ToInt16(body, wav + 32), Is.EqualTo(2), "block align");
        Assert.That(BitConverter.ToInt16(body, wav + 34), Is.EqualTo(16), "bits per sample");
        Assert.That(Encoding.ASCII.GetString(body, wav + 36, 4), Is.EqualTo("data"));
        Assert.That(BitConverter.ToInt32(body, wav + 40), Is.EqualTo(samples.Length * 2), "data size");

        var pcm = new short[samples.Length];
        for (var i = 0; i < pcm.Length; i++)
            pcm[i] = BitConverter.ToInt16(body, wav + 44 + i * 2);
        // Out-of-range samples are clamped.
        Assert.That(pcm, Is.EqualTo(new short[] { 0, 32767, -32767, 16383, 32767, -32767 }));
    }

    // Logging of the requests (#167): what was sent, the status, how long it took, what came back

    async Task<List<string>> LoggedBy(Func<Awaitable<Transcription>> action)
    {
        using var logged = new LoggedLines();
        try
        {
            await action();
        }
        catch (Exception)
        {
        }
        return logged.Lines;
    }

    [Test]
    public async Task TranscribeAsync_LogsTheRequest_WithBytesStatusDurationAndCharacters()
    {
        var lines = await LoggedBy(() => stt.TranscribeAsync(new float[16], 16000));

        var line = lines.Single(l => l.StartsWith("Whisper: "));
        var bytes = Wav.Encode(new float[16], 16000).Length;
        StringAssert.Contains($"{bytes} bytes (16 samples at 16000 Hz) sent, HTTP 200", line);
        StringAssert.Contains("13 characters", line);   // as the server sent it: " Hello world\n"
        StringAssert.DoesNotContain("answer", line);
    }

    [TestCase("{\"text\":\"\"}", "0 characters, answer {\"text\":\"\"}")]
    [TestCase("{\"text\":\" [BLANK_AUDIO]\\n\"}", "15 characters, answer {\"text\":\" [BLANK_AUDIO]\\n\"}")]
    public async Task TranscribeAsync_AnswerWithoutText_LogsTheRawAnswer(string body, string expected)
    {
        server.ResponseBody = body;

        var lines = await LoggedBy(() => stt.TranscribeAsync(new float[16], 16000));

        StringAssert.Contains(expected, lines.Single(l => l.StartsWith("Whisper: ")));
    }

    [Test]
    public async Task TranscribeAsync_HttpError_LogsTheFailedRequest()
    {
        server.StatusCode = 500;

        var lines = await LoggedBy(() => stt.TranscribeAsync(new float[16], 16000));

        var line = lines.Single(l => l.StartsWith("Whisper: "));
        StringAssert.Contains($"request of {Wav.Encode(new float[16], 16000).Length} bytes (16 samples) failed after", line);
        StringAssert.Contains("(500)", line);
    }

    [Test]
    public async Task TranscribeAsync_HttpError_Throws()
    {
        server.StatusCode = 500;
        server.ResponseBody = "model not loaded";

        var error = await Catch(() => stt.TranscribeAsync(new float[16], 16000));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("500", error.Message);
        StringAssert.Contains("model not loaded", error.Message);
    }

    [Test]
    public async Task TranscribeAsync_ResponseWithoutText_Throws()
    {
        server.ResponseBody = "{\"error\":\"failed to read audio\"}";

        var error = await Catch(() => stt.TranscribeAsync(new float[16], 16000));

        Assert.That(error, Is.Not.Null);
        StringAssert.Contains("Unexpected Whisper response", error.Message);
    }

    [Test]
    public async Task TranscribeAsync_ReplacesLineBreaksWithSpaces()
    {
        server.ResponseBody = "{\"text\":\" And so, my fellow Americans,\\n ask not\\r\\n what your country can do\"}";

        var text = (await stt.TranscribeAsync(new float[16], 16000)).Text;

        Assert.That(text, Is.EqualTo("And so, my fellow Americans, ask not what your country can do"));
    }

    [Test]
    public async Task TranscribeAsync_InCableMode_OmitsAuthorizationHeader()
    {
        var savedConfig = XrClawConfig.Current;
        var savedToken = Environment.GetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN");
        try
        {
            XrClawConfig.Current = new XrClawConfig();
            Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", "test-secret-token");

            await stt.TranscribeAsync(new float[16], 16000);

            Assert.That(server.LastRequest.Authorization, Is.Null);
        }
        finally
        {
            XrClawConfig.Current = savedConfig;
            Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", savedToken);
        }
    }

    [Test]
    public async Task TranscribeAsync_InWifiMode_SendsBearerTokenOverHttpsWithTrustedCa()
    {
        var savedConfig = XrClawConfig.Current;
        var savedToken = Environment.GetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN");
        using var ca = TestCertAuthority.Create("XRClaw Whisper Test CA");
        using var leaf = ca.IssueServerCert(System.Net.IPAddress.Loopback);
        using var tlsServer = new FakeTlsServer(leaf) { ResponseBody = "{\"text\":\" Hi TLS\\n\"}" };
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse(
                "{ \"serviceHost\": \"127.0.0.1\", \"httpsPort\": " + tlsServer.Port + " }", out _);
            XrClawTlsTrust.Current = XrClawTlsTrust.FromPem(ca.CaPem);
            Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", "wifi-secret-token");
            TestUtil.SetField(stt, "baseUrl", "http://127.0.0.1:8080");

            var text = (await stt.TranscribeAsync(new float[16], 16000)).Text;

            Assert.That(text, Is.EqualTo("Hi TLS"));
            Assert.That(tlsServer.LastPath, Is.EqualTo("/whisper/inference"));
            Assert.That(tlsServer.LastAuthorization, Is.EqualTo("Bearer wifi-secret-token"));
        }
        finally
        {
            XrClawConfig.Current = savedConfig;
            XrClawTlsTrust.Current = null;
            Environment.SetEnvironmentVariable("OPENCLAW_GATEWAY_TOKEN", savedToken);
        }
    }

    [Test]
    public async Task TranscribeAsync_InWifiMode_WithUntrustedCa_FailsClosed()
    {
        var savedConfig = XrClawConfig.Current;
        using var ca = TestCertAuthority.Create("XRClaw Whisper Test CA");
        using var leaf = ca.IssueServerCert(System.Net.IPAddress.Loopback);
        using var tlsServer = new FakeTlsServer(leaf) { ResponseBody = "{\"text\":\" Hi TLS\\n\"}" };
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            XrClawConfig.Current = XrClawConfig.Parse(
                "{ \"serviceHost\": \"127.0.0.1\", \"httpsPort\": " + tlsServer.Port + " }", out _);
            XrClawTlsTrust.Current = XrClawTlsTrust.None;
            TestUtil.SetField(stt, "baseUrl", "http://127.0.0.1:8080");

            var error = await Catch(() => stt.TranscribeAsync(new float[16], 16000));

            Assert.That(error, Is.Not.Null);
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            XrClawConfig.Current = savedConfig;
            XrClawTlsTrust.Current = null;
        }
    }

    static async Task<Exception> Catch(Func<Awaitable<Transcription>> action)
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

    static int IndexOf(byte[] haystack, string needle)
    {
        var bytes = Encoding.ASCII.GetBytes(needle);
        for (var i = 0; i <= haystack.Length - bytes.Length; i++)
        {
            var match = true;
            for (var j = 0; j < bytes.Length && match; j++)
                match = haystack[i + j] == bytes[j];
            if (match)
                return i;
        }
        return -1;
    }
}
