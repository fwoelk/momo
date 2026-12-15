using NUnit.Framework;
using UnityEngine.Networking;

public class QwenTtsFailureReasonTests
{
    [Test]
    public void FailureReason_NoConnection_IsUnreachable() =>
        Assert.That(QwenTtsServerTTS.FailureReason(UnityWebRequest.Result.ConnectionError, 0, "Cannot connect to destination host"), Is.EqualTo("unreachable"));

    [Test]
    public void FailureReason_ATimeout_IsATimeout()
    {
        Assert.That(QwenTtsServerTTS.FailureReason(UnityWebRequest.Result.ConnectionError, 0, "Request timeout"), Is.EqualTo("timeout"));
        Assert.That(QwenTtsServerTTS.FailureReason(UnityWebRequest.Result.ConnectionError, 0, "Operation timed out"), Is.EqualTo("timeout"));
    }

    [Test]
    public void FailureReason_AnErrorStatus_IsAServerErrorWithItsCode() =>
        Assert.That(QwenTtsServerTTS.FailureReason(UnityWebRequest.Result.ProtocolError, 500, "HTTP/1.1 500 Internal Server Error"), Is.EqualTo("server error 500"));

    [Test]
    public void FailureReason_NoAudioInASuccessfulResponse_IsAServerError() =>
        Assert.That(QwenTtsServerTTS.FailureReason(UnityWebRequest.Result.Success, 200, null), Is.EqualTo("server error 200"));
}
