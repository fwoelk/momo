using NUnit.Framework;

// The scenarios of the approved prototype (prototypes/136-parallel-status.html), set by hand.
public class PipelineStatusTests
{
    PipelineStatus status;

    [SetUp]
    public void SetUp() => status = new PipelineStatus();

    // States

    [Test]
    public void AtRest_EveryStageIsIdle_NothingWaits_AndTheLineIsBlank()
    {
        foreach (PipelineComponent component in System.Enum.GetValues(typeof(PipelineComponent)))
        {
            Assert.That(status.StateOf(component), Is.EqualTo(ComponentState.Idle));
            Assert.That(status.WaitingBefore(component), Is.Zero);
        }
        Assert.That(status.Line, Is.EqualTo(("", false)));
    }

    [Test]
    public void SeveralStages_CanBeBusyAtOnce()
    {
        status.Start(PipelineComponent.SpeechToText);
        status.Start(PipelineComponent.Agent);
        status.Start(PipelineComponent.Tts);

        Assert.That(status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Busy));
        Assert.That(status.StateOf(PipelineComponent.Agent), Is.EqualTo(ComponentState.Busy));
        Assert.That(status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Busy));
        Assert.That(status.StateOf(PipelineComponent.Vad), Is.EqualTo(ComponentState.Idle));
    }

    [Test]
    public void Finish_MakesTheStageIdle()
    {
        status.Start(PipelineComponent.Tts);

        status.Finish(PipelineComponent.Tts);

        Assert.That(status.StateOf(PipelineComponent.Tts), Is.EqualTo(ComponentState.Idle));
    }

    [Test]
    public void Activity_IsWhatTheAgentDoes()
    {
        status.SetActivity(AgentActivity.Remembering);

        Assert.That(status.Activity, Is.EqualTo(AgentActivity.Remembering));
    }

    [Test]
    public void Changed_IsRaisedOnlyWhenSomethingChanges()
    {
        var changes = 0;
        status.Changed += () => changes++;

        status.Start(PipelineComponent.Vad);
        status.Start(PipelineComponent.Vad);
        status.SetWaiting(PipelineComponent.Tts, 0);
        status.SetWaiting(PipelineComponent.Tts, 2);
        status.SetWaiting(PipelineComponent.Tts, 2);
        status.Tick(1);

        Assert.That(changes, Is.EqualTo(2));
    }

    // Failures

    [Test]
    public void Failure_TurnsTheStageRed_AndTheLineSaysWhy()
    {
        status.Start(PipelineComponent.SpeechToText);

        status.Fail(PipelineComponent.SpeechToText, PipelineStatus.TranscriptionFailed);

        Assert.That(status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Failed));
        Assert.That(status.Line, Is.EqualTo((PipelineStatus.TranscriptionFailed, true)));
    }

    [Test]
    public void Failure_ClearsAfterAFewSeconds()
    {
        status.Fail(PipelineComponent.VoiceAnalysis, PipelineStatus.AnalysisFailed);

        status.Tick(PipelineStatus.FailureSeconds - 0.5f);
        Assert.That(status.StateOf(PipelineComponent.VoiceAnalysis), Is.EqualTo(ComponentState.Failed));
        status.Tick(0.5f);

        Assert.That(status.StateOf(PipelineComponent.VoiceAnalysis), Is.EqualTo(ComponentState.Idle));
        Assert.That(status.Line, Is.EqualTo(("", false)));
    }

    [Test]
    public void Failure_ClearsWhenTheStageNextSucceeds()
    {
        status.Fail(PipelineComponent.SpeechToText, PipelineStatus.TranscriptionFailed);
        status.Start(PipelineComponent.SpeechToText);

        status.Finish(PipelineComponent.SpeechToText);

        Assert.That(status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Idle));
        Assert.That(status.Line, Is.EqualTo(("", false)));
    }

    [Test]
    public void Failure_WhileTheStageWorksOnTheNextEntry_ShowsItAsBusy_ButTheLineStaysUntilItSucceeds()
    {
        status.Fail(PipelineComponent.SpeechToText, PipelineStatus.TranscriptionFailed);

        status.Start(PipelineComponent.SpeechToText);

        Assert.That(status.StateOf(PipelineComponent.SpeechToText), Is.EqualTo(ComponentState.Busy));
        Assert.That(status.Line, Is.EqualTo((PipelineStatus.TranscriptionFailed, true)));
    }

    [Test]
    public void Failure_TheLatestOneIsInTheLine()
    {
        status.Fail(PipelineComponent.VoiceAnalysis, PipelineStatus.AnalysisFailed);
        status.Fail(PipelineComponent.Tts, PipelineStatus.SpeakingFailed);

        Assert.That(status.Line, Is.EqualTo((PipelineStatus.SpeakingFailed, true)));
        status.Finish(PipelineComponent.Tts);
        Assert.That(status.Line, Is.EqualTo((PipelineStatus.AnalysisFailed, true)));
    }

    [Test]
    public void Failure_ReplacesTheBacklogInTheLine()
    {
        status.SetWaiting(PipelineComponent.Tts, 3);

        status.Fail(PipelineComponent.Tts, PipelineStatus.SpeakingFailed);

        Assert.That(status.Line, Is.EqualTo((PipelineStatus.SpeakingFailed, true)));
    }

    // Queues and the backlog

    [Test]
    public void OneEntryWaiting_ShowsAsANumber_ButTheLineStaysBlank()
    {
        status.SetWaiting(PipelineComponent.Agent, 1);

        Assert.That(status.WaitingBefore(PipelineComponent.Agent), Is.EqualTo(1));
        Assert.That(status.Line, Is.EqualTo(("", false)));
    }

    [TestCase(PipelineComponent.Tts, "2 waiting to be spoken")]
    [TestCase(PipelineComponent.Agent, "2 waiting for Momo")]
    [TestCase(PipelineComponent.SpeechToText, "2 waiting to be transcribed")]
    [TestCase(PipelineComponent.VoiceAnalysis, "2 waiting to be analysed")]
    public void ABacklog_NamesItsQueue(PipelineComponent component, string text)
    {
        status.SetWaiting(component, 2);

        Assert.That(status.Line, Is.EqualTo((text, false)));
    }

    [Test]
    public void SeveralBacklogs_NameTheQueueNearestTheUsersEarFirst()
    {
        status.SetWaiting(PipelineComponent.VoiceAnalysis, 5);
        status.SetWaiting(PipelineComponent.SpeechToText, 4);
        status.SetWaiting(PipelineComponent.Agent, 3);
        Assert.That(status.Line.Text, Is.EqualTo("3 waiting for Momo"));

        status.SetWaiting(PipelineComponent.Tts, 2);
        Assert.That(status.Line.Text, Is.EqualTo("2 waiting to be spoken"));
    }

    [Test]
    public void Backlog_GoesWhenTheQueueEmpties()
    {
        status.SetWaiting(PipelineComponent.Tts, 3);

        status.SetWaiting(PipelineComponent.Tts, 1);

        Assert.That(status.Line, Is.EqualTo(("", false)));
    }

    // A note (#196)

    [Test]
    public void ANote_IsShownGrey_UntilItHasBeenThereForNoteSeconds()
    {
        var changes = 0;
        status.Changed += () => changes++;

        status.Note(PipelineStatus.NotUnderstood);

        Assert.That(status.Line, Is.EqualTo((PipelineStatus.NotUnderstood, false)));
        Assert.That(changes, Is.EqualTo(1));

        status.Tick(PipelineStatus.NoteSeconds - 0.1f);
        Assert.That(status.Line.Text, Is.EqualTo(PipelineStatus.NotUnderstood));

        status.Tick(0.2f);
        Assert.That(status.Line, Is.EqualTo(("", false)));
        Assert.That(changes, Is.EqualTo(2));
    }

    [Test]
    public void AnError_IsShownInsteadOfANote_AndANoteInsteadOfABacklog()
    {
        status.SetWaiting(PipelineComponent.SpeechToText, 2);
        status.Note(PipelineStatus.NotUnderstood);
        Assert.That(status.Line.Text, Is.EqualTo(PipelineStatus.NotUnderstood));

        status.Fail(PipelineComponent.Tts, PipelineStatus.SpeakingFailed);
        Assert.That(status.Line, Is.EqualTo((PipelineStatus.SpeakingFailed, true)));
    }
}
