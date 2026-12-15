using System;
using UnityEngine;

/// <summary>
/// Answers the agent's <c>look</c> calls on the headset (#293, ADR 0025): when <see cref="IAgentSession.LookRequested"/>
/// comes in and the Camera switch is On, it shows that Momo is looking, takes the picture through the <c>takeLook</c>
/// delegate, adds it to the conversation log and posts it back under the tool call's id; with the switch Off or without a
/// picture it posts that the camera is off (#294).
/// It has no camera of its own, so the Editor and the laptop build none and never answer a look. The
/// <see cref="Pipeline"/> owns it where there is a camera: <see cref="ConversationCoordinator"/> passes the headset's
/// <see cref="HeadsetLookCamera"/>.
/// </summary>
public sealed class LookTaker : IDisposable
{
    readonly IAgentSession agent;
    readonly Func<Awaitable<byte[]>> takeLook;
    readonly PipelineStatus status;
    readonly ConversationLog log;
    readonly Func<bool> cameraOn;
    readonly Func<DateTime> now;

    /// <param name="agent">The agent session whose <c>look</c> calls to answer.</param>
    /// <param name="takeLook">Takes the picture; null means there is none (the camera is off).</param>
    /// <param name="status">Where the Looking activity is shown.</param>
    /// <param name="log">The conversation log the look is added to.</param>
    /// <param name="cameraOn">Whether the Camera switch is On (#294); with it Off, every look is answered with <c>off</c>.</param>
    /// <param name="now">The time now, in UTC, for the look's caption.</param>
    public LookTaker(IAgentSession agent, Func<Awaitable<byte[]>> takeLook, PipelineStatus status, ConversationLog log, Func<bool> cameraOn, Func<DateTime> now)
    {
        this.agent = agent;
        this.takeLook = takeLook;
        this.status = status;
        this.log = log;
        this.cameraOn = cameraOn;
        this.now = now;
        agent.LookRequested += OnLookRequested;
    }

    /// <summary>Stops answering looks.</summary>
    public void Dispose() => agent.LookRequested -= OnLookRequested;

    async void OnLookRequested(string toolCallId)
    {
        byte[] jpeg = null;
        if (cameraOn())
        {
            status.SetActivity(AgentActivity.Looking);
            try
            {
                jpeg = await takeLook();
            }
            catch (Exception e)
            {
                AppLog.Warn("Look: taking the picture failed: " + e.Message);
            }
            if (jpeg != null)
                log.AddLook(jpeg, now());
        }
        try
        {
            await agent.PostLookAsync(toolCallId, jpeg);
        }
        catch (Exception e)
        {
            AppLog.Warn("Look: posting the picture failed: " + e.Message);
        }
    }
}
