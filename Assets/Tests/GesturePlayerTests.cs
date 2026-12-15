using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// The agent's gestures: one-off head movements added to the posture (#7, docs/research/head-gestures.md).
public class GesturePlayerTests
{
    GesturePlayer player;

    [SetUp]
    public void SetUp()
    {
        player = new GesturePlayer(Resources.Load<TextAsset>("Gestures").text);
    }

    static float Signed(float degrees) => degrees > 180 ? degrees - 360 : degrees;

    // The rotations (pitch, yaw, roll in degrees) of the gesture at 100 Hz until it is over, and the last one.
    List<Vector3> Play(string name, out Quaternion last)
    {
        Assert.That(player.Play(name), name);
        var angles = new List<Vector3>();
        last = Quaternion.identity;
        for (var i = 0; i < 400 && player.IsPlaying; i++)
        {
            last = player.Step(0.01f);
            var e = last.eulerAngles;
            angles.Add(new Vector3(Signed(e.x), Signed(e.y), Signed(e.z)));
        }
        return angles;
    }

    static float Min(List<Vector3> angles, int axis) { var m = 0f; angles.ForEach(a => m = Mathf.Min(m, a[axis])); return m; }
    static float Max(List<Vector3> angles, int axis) { var m = 0f; angles.ForEach(a => m = Mathf.Max(m, a[axis])); return m; }

    // The other axes do not move.
    static void AssertOnly(List<Vector3> angles, int axis)
    {
        foreach (var a in angles)
            for (var i = 0; i < 3; i++)
                if (i != axis)
                    Assert.That(a[i], Is.EqualTo(0).Within(0.01f), "only one axis moves");
    }

    void AssertStill(Quaternion last)
    {
        Assert.That(player.IsPlaying, Is.False);
        Assert.That(Quaternion.Angle(last, Quaternion.identity), Is.LessThan(0.01f));
        Assert.That(player.Step(0.01f), Is.EqualTo(Quaternion.identity));
    }

    [Test]
    public void Nod_PitchesTheFaceDownAndUp_AndThenIsStill()
    {
        var angles = Play("nod", out var last);

        Assert.That(Min(angles, 0), Is.LessThan(-5f).And.GreaterThan(-20f), "face down is negative pitch");
        Assert.That(Max(angles, 0), Is.LessThan(0.01f), "the face never goes up");
        AssertOnly(angles, 0);
        AssertStill(last);
    }

    [Test]
    public void Shake_TurnsTheFaceToBothSides_AndThenIsStill()
    {
        var angles = Play("shake", out var last);

        Assert.That(Min(angles, 1), Is.LessThan(-5f).And.GreaterThan(-20f));
        Assert.That(Max(angles, 1), Is.GreaterThan(5f).And.LessThan(20f));
        AssertOnly(angles, 1);
        AssertStill(last);
    }

    [Test]
    public void Doubt_RollsToOneSideAndHoldsIt_AndThenReturns()
    {
        var angles = Play("doubt", out var last);

        var roll = Mathf.Abs(Min(angles, 2)) > Mathf.Abs(Max(angles, 2)) ? Min(angles, 2) : Max(angles, 2);
        Assert.That(Mathf.Abs(roll), Is.GreaterThan(5f).And.LessThan(20f));
        AssertOnly(angles, 2);
        var held = angles.FindAll(a => Mathf.Abs(a.z) > 0.95f * Mathf.Abs(roll)).Count * 0.01f;
        Assert.That(held, Is.GreaterThan(0.9f), "the tilt is held, not a swing");
        AssertStill(last);
    }

    [Test]
    public void AHeadGestureOfAnUnknownName_IsIgnored()
    {
        Assert.That(player.Play("wave"), Is.False);
        Assert.That(player.IsPlaying, Is.False);
    }

    // A new head gesture replaces the one that plays, at once and from its own start (#365).
    [Test]
    public void AHeadGestureAskedForWhileAnotherPlays_ReplacesIt()
    {
        var reference = new GesturePlayer(Resources.Load<TextAsset>("Gestures").text);
        reference.Play("nod");
        Assert.That(player.Play("doubt"), Is.True);
        player.Step(0.5f);

        Assert.That(player.Play("nod"), Is.True);
        for (var i = 0; i < 20; i++)
            Assert.That(player.Step(0.01f), Is.EqualTo(reference.Step(0.01f)), $"step {i}");
    }

    [Test]
    public void AnAxisOrShapeThatDoesNotExist_ThrowsWhenTheTableIsRead()
    {
        const string json = "{\"gestures\":[{\"name\":\"x\",\"axis\":\"sideways\",\"shape\":\"dip\"}]}";
        Assert.Throws<System.ArgumentException>(() => new GesturePlayer(json));
    }
}
