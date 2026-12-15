using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.TestTools;

// The agent's head gesture signal through the conversation coordinator (#7): the sphere plays it, unless Emotional reaction is Off.
public partial class ConversationCoordinatorTests
{
    // A sphere with the agent's voice, face and posture, and the chat that uses it; destroy the sphere at the end.
    GameObject CreateSphereChat(out FakeTextToSpeech tts, out AgentVoice voice, out EmotionPosture posture)
    {
        var sphere = AgentVoiceTests.CreateVoice(out _, out tts, out voice);
        sphere.AddComponent<EmotionInput>();
        posture = sphere.AddComponent<EmotionPosture>();
        CreateChat(withSpeechToText: true, agentVoice: voice, emotionInput: sphere.GetComponent<EmotionInput>());
        return sphere;
    }

    [Test]
    public async Task HeadGesture_OfAReplyThatIsNotSpoken_IsPlayedOnTheSphereAtOnce()
    {
        using var logged = new LoggedLines();
        var sphere = CreateSphereChat(out _, out _, out var posture);
        try
        {
            var run = await StartRun();

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Head gesture: nod")));

            Assert.That(posture.Gestures.IsPlaying, Is.True);
            Assert.That(logged.Lines.Single(l => l.Contains("Head gesture: nod")), Does.Not.Contain("ignored"));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    // A head gesture of a spoken reply waits for the voice, not for the tool call (#365).
    [Test]
    public async Task HeadGesture_OfASpokenReply_IsPlayedWhenItsVoiceStarts()
    {
        var sphere = CreateSphereChat(out var tts, out _, out var posture);
        tts.Hold = true;
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            gateway.Send(TestUtil.ChatDelta(run, "Yes, it is Berlin. ", snapshot: true));
            await TestUtil.WaitUntil(() => tts.Requests.Count > 0);
            await Awaitable.NextFrameAsync();
            Assert.That(posture.Gestures.IsPlaying, Is.False, "the voice has not started yet");

            tts.Finish(0);
            await TestUtil.WaitUntil(() => posture.Gestures.IsPlaying);
            gateway.Send(TestUtil.ChatFinal(run, "Yes, it is Berlin. "));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task HeadGesture_OfASpokenReplyCutOffBeforeItsVoiceStarts_IsDropped()
    {
        using var logged = new LoggedLines();
        var sphere = CreateSphereChat(out var tts, out var voice, out var posture);
        tts.Hold = true;
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            gateway.Send(TestUtil.ChatDelta(run, "Yes, it is Berlin. ", snapshot: true));
            await TestUtil.WaitUntil(() => tts.Requests.Count > 0);
            voice.Stop();
            await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Head gesture: nod dropped")));

            Assert.That(posture.Gestures.IsPlaying, Is.False);
            gateway.Send(TestUtil.ChatFinal(run, "Yes, it is Berlin. "));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task HeadGesture_OfASpokenReplyWithNothingToSay_IsPlayedWhenTheReplyIsComplete()
    {
        var sphere = CreateSphereChat(out _, out _, out var posture);
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            Assert.That(posture.Gestures.IsPlaying, Is.False, "held while the reply may still bring words");

            gateway.Send(TestUtil.ChatFinal(run, ""));
            await TestUtil.WaitUntil(() => posture.Gestures.IsPlaying);
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task HeadGesture_OfAReplyThatFailsBeforeItsVoiceStarts_IsDropped()
    {
        using var logged = new LoggedLines();
        var sphere = CreateSphereChat(out _, out _, out var posture);
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            LogAssert.Expect(LogType.Error, new Regex("the agent's reply failed"));
            gateway.Send(TestUtil.ChatError(run, "The model is overloaded."));
            await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Head gesture: nod dropped")));

            Assert.That(posture.Gestures.IsPlaying, Is.False);
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    [Test]
    public async Task HeadGesture_WhileItsReplyIsBeingSpoken_IsPlayedAtOnce()
    {
        var sphere = CreateSphereChat(out _, out var voice, out var posture);
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");
            gateway.Send(TestUtil.ChatDelta(run, "Let me think about that for a moment. ", snapshot: true));
            await TestUtil.WaitUntil(() => voice.IsSpeaking);

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            await TestUtil.WaitUntil(() => posture.Gestures.IsPlaying);
            gateway.Send(TestUtil.ChatFinal(run, "Let me think about that for a moment. "));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    // Two head gestures before the voice of their reply: the later one replaces the held one, and only it is played.
    [Test]
    public async Task HeadGesture_HeldForAReplyThatHasOneHeldAlready_ReplacesIt()
    {
        using var logged = new LoggedLines();
        var sphere = CreateSphereChat(out var tts, out _, out var posture);
        tts.Hold = true;
        try
        {
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run, id: "call-1"));
            gateway.Send(TestUtil.GestureToolEvent("doubt", runId: run, id: "call-2"));
            gateway.Send(TestUtil.ChatDelta(run, "Maybe it is Berlin. ", snapshot: true));
            await TestUtil.WaitUntil(() => tts.Requests.Count > 0);
            tts.Finish(0);
            await TestUtil.WaitUntil(() => posture.Gestures.IsPlaying);

            Assert.That(logged.Lines.Count(l => l.Contains("Head gesture: nod")), Is.EqualTo(2), "held, then replaced");
            Assert.That(logged.Lines.Last(l => l.Contains("Head gesture: nod")), Does.Contain("replaced"));
            Assert.That(logged.Lines.Last(l => l.Contains("Head gesture: doubt")), Does.EndWith("Head gesture: doubt"));
            gateway.Send(TestUtil.ChatFinal(run, "Maybe it is Berlin. "));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }

    // While Off, the head gesture of a spoken reply is ignored at once, not held first (#365).
    [Test]
    public async Task HeadGesture_WhileEmotionalReactionIsOff_IsLoggedAndIgnored()
    {
        using var logged = new LoggedLines();
        var sphere = CreateSphereChat(out _, out _, out var posture);
        try
        {
            Chat.Pipeline.EmotionalReaction = false;
            await Awaitable.NextFrameAsync();
            var run = await StartRun(spoken: true, text: "Is it Berlin?");

            gateway.Send(TestUtil.GestureToolEvent("nod", runId: run));
            await TestUtil.WaitUntil(() => logged.Lines.Any(l => l.Contains("Head gesture: nod")));
            await Awaitable.NextFrameAsync();

            Assert.That(logged.Lines.Single(l => l.Contains("Head gesture: nod")), Does.Contain("ignored"));
            Assert.That(posture.Gestures.IsPlaying, Is.False);
            gateway.Send(TestUtil.ChatFinal(run, ""));
        }
        finally
        {
            Object.Destroy(sphere);
        }
    }
}
