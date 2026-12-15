using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

// The headset answers a look with a picture from the takeLook delegate, or with "camera off" (#293, ADR 0025).
public class PipelineLookTests
{
    FakeAgentSession agent;
    Pipeline pipeline;
    DateTime time = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    [SetUp]
    public void SetUp() => agent = new FakeAgentSession();

    [TearDown]
    public void TearDown() => pipeline?.Dispose();

    void Create(Func<Awaitable<byte[]>> takeLook) =>
        pipeline = new Pipeline(agent, null, null, null, null, () => time, TimeSpan.FromMinutes(5), 0, takeLook: takeLook);

    static Awaitable<byte[]> Complete(byte[] jpeg)
    {
        var source = new AwaitableCompletionSource<byte[]>();
        source.SetResult(jpeg);
        return source.Awaitable;
    }

    [Test]
    public async Task LookRequested_TakesThePicture_ShowsLooking_AddsItToTheLog_AndPostsIt()
    {
        var take = new AwaitableCompletionSource<byte[]>();
        var jpeg = new byte[] { 0xff, 0xd8, 0xff, 0x42 };
        Create(() => take.Awaitable);

        agent.RequestLook("call_look_1");

        Assert.That(pipeline.Status.Activity, Is.EqualTo(AgentActivity.Looking), "the status shows that Momo is looking while the picture is taken");
        Assert.That(pipeline.Log.Entries, Is.Empty, "the look is in the log once it is taken");

        take.SetResult(jpeg);
        await TestUtil.WaitUntil(() => agent.Looks.Count == 1);

        Assert.That(agent.Looks[0].toolCallId, Is.EqualTo("call_look_1"));
        Assert.That(agent.Looks[0].jpeg, Is.EqualTo(jpeg));
        var look = pipeline.Log.Entries.Last();
        Assert.That(look.IsLook, Is.True);
        Assert.That(look.Look, Is.EqualTo(jpeg));
        Assert.That(look.At, Is.EqualTo(time), "when the headset took it, for the chat window's caption");
    }

    [Test]
    public async Task LookRequested_WithoutAPicture_PostsThatTheCameraIsOff_AndAddsNoLogEntry()
    {
        Create(() => Complete(null));

        agent.RequestLook("call_look_1");
        await TestUtil.WaitUntil(() => agent.Looks.Count == 1);

        Assert.That(agent.Looks[0].toolCallId, Is.EqualTo("call_look_1"));
        Assert.That(agent.Looks[0].jpeg, Is.Null);
        Assert.That(pipeline.Log.Entries, Is.Empty);
    }

    [Test]
    public async Task LookRequested_WithTheCameraSwitchOff_PostsOffWithoutTakingThePicture()
    {
        var taken = false;
        Create(() =>
        {
            taken = true;
            return Complete(new byte[] { 0xff, 0xd8, 0xff, 0x42 });
        });
        pipeline.Camera = false;

        agent.RequestLook("call_look_1");
        await TestUtil.WaitUntil(() => agent.Looks.Count == 1);

        Assert.That(agent.Looks[0].toolCallId, Is.EqualTo("call_look_1"));
        Assert.That(agent.Looks[0].jpeg, Is.Null, "the camera is off");
        Assert.That(taken, Is.False, "nothing is taken while the camera is off");
        Assert.That(pipeline.Log.Entries, Is.Empty);
        Assert.That(pipeline.Status.Activity, Is.EqualTo(AgentActivity.Thinking));
    }

    [Test]
    public async Task LookRequested_WithoutALookTaker_PostsNothing()
    {
        Create(null);

        agent.RequestLook("call_look_1");
        await Awaitable.NextFrameAsync();

        Assert.That(agent.Looks, Is.Empty, "the desktop has no camera, so it never answers a look");
        Assert.That(pipeline.Log.Entries, Is.Empty);
        Assert.That(pipeline.Status.Activity, Is.EqualTo(AgentActivity.Thinking));
    }
}
