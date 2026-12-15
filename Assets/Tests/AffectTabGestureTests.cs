using System.Collections.Generic;
using NUnit.Framework;

// The Gesture card of the Affect tab (#7): a button for each gesture, to play it without the agent.
public partial class AffectTabTests
{
    [Test]
    public void GestureCard_SitsBelowTheArtificialImpulse_AndEachButtonPlaysItsGesture()
    {
        CreateTab();
        var played = new List<string>();
        turns.GesturePlayed += played.Add;

        Assert.That(Content.IndexOf(Find(AffectTab.GesturePath)), Is.EqualTo(Content.IndexOf(Find(AffectTab.ArtificialImpulsePath)) + 1));
        Assert.That(Text(AffectTab.GesturePath + "/Title"), Is.EqualTo("Head gesture"));
        foreach (var button in new[] { "Nod", "Shake", "Doubt" })
            Click(AffectTab.GesturePath + "/Buttons/" + button);

        Assert.That(played, Is.EqualTo(new[] { "nod", "shake", "doubt" }));
    }

    [Test]
    public void WithEmotionalReactionOff_TheGestureCardIsHidden()
    {
        CreateTab();

        turns.EmotionalReaction = false;
        tab.Refresh();
        Assert.That(Shown(Find(AffectTab.GesturePath)), Is.False);

        turns.EmotionalReaction = true;
        tab.Refresh();
        Assert.That(Shown(Find(AffectTab.GesturePath)), Is.True);
    }
}
