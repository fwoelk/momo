using System.IO;
using NUnit.Framework;
using UnityEngine;

// The saved placements (#289). Restoring them needs the headset's anchor and is checked there.
public class PlacementsTests
{
    string file;

    [SetUp]
    public void SetUp() => file = Path.Combine(Application.temporaryCachePath, "placements-test.json");

    [TearDown]
    public void TearDown() => File.Delete(file);

    [Test]
    public void SavedPlacements_AreLoadedAgain()
    {
        var placements = new Placements { anchorId = "0123", momo = new Pose(new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0)) };
        var notes = placements.Add("notes");
        notes.following = true;
        notes.size = WorkspaceItem.WindowSize.Large;
        notes.pose = new Pose(new Vector3(-1, 0.5f, 0), Quaternion.Euler(0, 10, 0));
        placements.Save(file);

        var loaded = Placements.Load(file);

        Assert.That(loaded.HasSavedRoom, Is.True);
        Assert.That(loaded.anchorId, Is.EqualTo("0123"));
        Assert.That(loaded.momo, Is.EqualTo(placements.momo));
        Assert.That(loaded.items.Count, Is.EqualTo(1));
        Assert.That(loaded.Find("notes").following, Is.True);
        Assert.That(loaded.Find("notes").size, Is.EqualTo(WorkspaceItem.WindowSize.Large));
        Assert.That(loaded.Find("notes").pose, Is.EqualTo(notes.pose));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("{ \"anchorId\": \"01")]
    public void AMissingOrDamagedFile_GivesNoPlacements(string text)
    {
        if (text != null)
            File.WriteAllText(file, text);

        var loaded = Placements.Load(file);

        Assert.That(loaded.HasSavedRoom, Is.False);
        Assert.That(loaded.items, Is.Empty);
    }

    [Test]
    public void Forget_RemovesTheClosedItems_AndKeepsTheOthers()
    {
        var placements = new Placements();
        placements.Add("notes");
        placements.Add("closed");

        Assert.That(placements.Forget(id => id == "closed"), Is.True);
        Assert.That(placements.Find("closed"), Is.Null);
        Assert.That(placements.Find("notes"), Is.Not.Null);
        Assert.That(placements.Forget(id => id == "closed"), Is.False);
    }
}
