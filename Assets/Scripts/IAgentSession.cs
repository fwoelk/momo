using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The agent session as <see cref="Pipeline"/> uses it: messages go to the agent and its replies stream back, the
/// last messages can be read, and the agent's signals are followed. <see cref="OpenClawAgentSession"/> is the
/// gateway's.
/// </summary>
public interface IAgentSession
{
    /// <summary>
    /// Sends <paramref name="message"/> with its cue line; the reply streams into what this returns. If the message
    /// cannot be sent, the reply fails.
    /// </summary>
    AgentReply Send(string message);

    /// <summary>
    /// The last <paramref name="count"/> messages of the agent session, oldest first: the role "user" or "assistant",
    /// the speaker of a user message (null without one), and the text without the cue line. A message that is only a
    /// cue line is left out.
    /// </summary>
    Awaitable<List<(string role, string speaker, string text)>> LastMessagesAsync(int count);

    /// <summary>Whether the agent session can be reached now.</summary>
    bool IsConnected { get; }

    event Action<bool> ConnectionChanged;
    /// <summary>The agent reported who the user is with its tool <c>report_user</c>: their name and their consent.</summary>
    event Action<string, bool> UserReported;
    /// <summary>The agent reported its emotion with its tool <c>report_emotion</c>: one of the nine categories, and its intensity from 0 to 1 (#247).</summary>
    event Action<string, float> EmotionReported;
    /// <summary>The agent plays a head gesture with its tool <c>gesture</c>: the name of the head gesture, such as "nod" (#7).</summary>
    event Action<string> GestureRequested;
    /// <summary>The agent reported a lesson with its tool <c>report_lesson</c> (#351, ADR 0028): "start" with the lesson's language and the user's CEFR level, or "end" with both null.</summary>
    event Action<string, string, string> LessonReported;
    /// <summary>
    /// The agent called its tool <c>look</c> in this session: the tool call's id, to post the picture back under (#293, ADR 0025).
    /// Raised once per call, from the tool item's start, which every client subscribed to the session receives.
    /// </summary>
    event Action<string> LookRequested;

    /// <summary>
    /// Posts the JPEG of a look back to the gateway plugin under the tool call's id, with the gateway token; null posts
    /// that there is no picture (the camera is off) instead (#293, ADR 0025).
    /// </summary>
    Awaitable PostLookAsync(string toolCallId, byte[] jpeg);

    /// <summary>
    /// Raised when <c>open_workspace_item</c>, <c>update_workspace_item</c>, or <c>close_workspace_item</c>
    /// completes successfully on the subscribed agent session (#217, #219, #232, ADR 0021).
    /// </summary>
    event Action WorkspaceChanged;
    /// <summary>
    /// Raised when a shell tool (<c>exec</c>) completes successfully on the subscribed agent session so XR Claw
    /// can reconcile open items if a backing file was deleted or moved on disk (#217, #219, #232, ADR 0021).
    /// </summary>
    event Action WorkspaceFilesChanged;
    /// <summary>
    /// Raised when the agent calls <c>scroll_workspace_item(id, direction, pages?)</c>: item id, direction
    /// (<c>up</c>, <c>down</c>, <c>top</c>, <c>bottom</c>), and viewport-fraction pages (#310, ADR 0021).
    /// </summary>
    event Action<string, string, float> WorkspaceItemScrollRequested;
    /// <summary>
    /// Raised when the agent calls <c>get_workspace_item_scroll(id)</c>: tool call id and workspace item id (#310, ADR 0021).
    /// </summary>
    event Action<string, string> WorkspaceItemScrollQueried;
}
