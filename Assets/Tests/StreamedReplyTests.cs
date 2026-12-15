using NUnit.Framework;

public class StreamedReplyTests
{
    // #30: the reply is spoken while it streams, cut at sentence ends.
    [Test]
    public void StreamedReply_CutsAtSentenceEnds_AndJoinsShortPiecesButTheFirst()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Hi"), Is.Empty);
        Assert.That(reply.Arrived("Hi! It is"), Is.EqualTo(new[] { "Hi!" }), "the first goes out at once");
        Assert.That(reply.Arrived("Hi! It is 3.5 degrees. Cold"), Is.Empty, "not cut at 3.5; too short alone");
        Assert.That(reply.Arrived("Hi! It is 3.5 degrees. Cold today? Yes"), Is.EqualTo(new[] { "It is 3.5 degrees. Cold today?" }));
        Assert.That(reply.Arrived("Hi! It is 3.5 degrees. Cold today? Yes…\n\nTake a coat"), Is.Empty, "too short");
        Assert.That(reply.Complete(), Is.EqualTo(new[] { "Yes…\n\nTake a coat" }));
    }

    [Test]
    public void StreamedReply_CutsAtParagraphBreaks()
    {
        var reply = new StreamedReply();
        reply.Arrived("First");
        Assert.That(reply.Arrived("First\n\nThe second paragraph is long\n\nThird"), Is.EqualTo(new[] { "First", "The second paragraph is long" }));
    }

    // A holding remark is followed by a pause while the agent uses a tool: it goes out as soon as it has arrived.
    [Test]
    public void StreamedReply_CutsASentenceEndThatEndsWhatHasArrived_ButNotANumber()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Let me look that up."), Is.EqualTo(new[] { "Let me look that up." }));
        Assert.That(reply.Arrived("Let me look that up.\n\nIt is 3."), Is.Empty, "may go on as 3.5");
        Assert.That(reply.Arrived("Let me look that up.\n\nIt is 3.5 degrees in Kiel today."), Is.EqualTo(new[] { "It is 3.5 degrees in Kiel today." }));
        Assert.That(reply.Complete(), Is.Empty);
    }

    // ADR 0014: nothing is filtered out of the reply.
    [Test]
    public void StreamedReply_SpeaksBracketsAsTheyAre()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Let me check. [maybe"), Is.EqualTo(new[] { "Let me check." }));
        Assert.That(reply.Complete(), Is.EqualTo(new[] { "[maybe" }));
    }

    // Buffer replacements and non-monotonic updates (#171)

    // When an earlier segment is omitted from the buffer, the cutter continues without skipping text or repeating sentences.
    [Test]
    public void BufferReplaced_SpeaksNewTextWithoutDuplication()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Let me check Christchurch's forecast.\n\n"), Is.EqualTo(new[] { "Let me check Christchurch's forecast." }));

        var pieces = reply.Arrived("Tomorrow is wet, around 15 degrees. So a proper indoor kind of day.");
        Assert.That(pieces, Is.EqualTo(new[] { "Tomorrow is wet, around 15 degrees.", "So a proper indoor kind of day." }));
    }

    [Test]
    public void UnspokenTailReplaced_RollsBackUnspokenTailOnly()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Hi! It is"), Is.EqualTo(new[] { "Hi!" }));

        // "It is" was not cut yet and got replaced by "Actually sunny today."
        Assert.That(reply.Arrived("Hi! Actually sunny today."), Is.EqualTo(new[] { "Actually sunny today." }));
    }

    [Test]
    public void BufferTemporarilyShrinksToHoldingRemark_DoesNotRepeatSentencesWhenRestored()
    {
        var reply = new StreamedReply();
        Assert.That(reply.Arrived("Let me check.\n\n"), Is.EqualTo(new[] { "Let me check." }));
        Assert.That(reply.Arrived("Let me check.\n\nDunedin's weekend looks decent."), Is.EqualTo(new[] { "Dunedin's weekend looks decent." }));

        // Buffer temporarily contracts to earlier text (e.g. empty delta frame)
        Assert.That(reply.Arrived("Let me check.\n\n"), Is.Empty);

        // Final arrives with full text
        Assert.That(reply.Arrived("Let me check.\n\nDunedin's weekend looks decent. Sunday is sunny and warm."), Is.EqualTo(new[] { "Sunday is sunny and warm." }));
        Assert.That(reply.Complete(), Is.Empty);
    }
}
