using System.IO;
using NUnit.Framework;
using UnityEngine;

public class EmotionPostureTests
{
    GameObject go;
    EmotionSmiley smiley;
    EmotionPosture posture;

    [SetUp]
    public void SetUp()
    {
        go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        go.transform.localPosition = new Vector3(1, 2, 3);
        go.transform.localScale = Vector3.one * 0.3f;
        smiley = go.AddComponent<EmotionSmiley>();
        var json = File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"));
        TestUtil.SetField(smiley, "facesJson", new TextAsset(json));
        TestUtil.SetField(smiley, "textureWidth", 256);
        posture = go.AddComponent<EmotionPosture>();
        go.SetActive(true);
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(go);
    }

    // Without bobbing and tremble the pose depends on the emotion only.
    void StandStill()
    {
        TestUtil.SetField(posture, "maxBobAmplitude", 0f);
        TestUtil.SetField(posture, "maxTremble", 0f);
    }

    void Pose(float v, float a, float d)
    {
        smiley.SetEmotion(v, a, d);
        posture.SendMessage("Update");
    }

    void Pose(IEmotionTranslation model, string category)
    {
        Assert.That(model.TryToPad(category, out var p), category);
        Pose(p.x, p.y, p.z);
    }

    // The face is on the -z side of the sphere.
    float FaceUp => (go.transform.localRotation * Vector3.back).y;

    [Test]
    public void Neutral_KeepsTheStartPose()
    {
        for (var i = 0; i < 100; i++)
        {
            Pose(0, 0, 0);
            Assert.That(Vector3.Distance(go.transform.localPosition, new Vector3(1, 2, 3)), Is.LessThan(1e-5f));
        }
        Assert.That(Quaternion.Angle(go.transform.localRotation, Quaternion.identity), Is.LessThan(1e-3f));
        Assert.That(go.transform.localScale.x, Is.EqualTo(0.3f).Within(1e-5f));
    }

    [Test]
    public void Joy_RisesAndFacesUp_SadnessSinksAndFacesDown()
    {
        StandStill();
        var plutchik = new EmotionTranslationPlutchik();

        Pose(plutchik, "joy");
        Assert.That(go.transform.localPosition.y, Is.GreaterThan(2.02f));
        Assert.That(FaceUp, Is.GreaterThan(0.05f));
        Assert.That(go.transform.localScale.x, Is.GreaterThan(0.3f));

        Pose(plutchik, "sadness");
        Assert.That(go.transform.localPosition.y, Is.LessThan(1.98f));
        Assert.That(FaceUp, Is.LessThan(-0.05f));
        Assert.That(go.transform.localScale.x, Is.LessThan(0.3f));
    }

    [Test]
    public void Anger_Approaches_FearWithdraws()
    {
        StandStill();
        var plutchik = new EmotionTranslationPlutchik();

        // The face looks towards -z.
        Pose(plutchik, "anger");
        Assert.That(go.transform.localPosition.z, Is.LessThan(2.96f));

        Pose(plutchik, "fear");
        Assert.That(go.transform.localPosition.z, Is.GreaterThan(3.04f));
    }

    [Test]
    public void Fear_Trembles_JoyDoesNot()
    {
        Assert.That(SidewaysRange("fear"), Is.GreaterThan(1e-4f));
        Assert.That(SidewaysRange("joy"), Is.LessThan(1e-6f));
    }

    // Range of the sideways position over some simulated updates: only the tremble moves the face sideways.
    float SidewaysRange(string category)
    {
        var plutchik = new EmotionTranslationPlutchik();
        float min = float.MaxValue, max = float.MinValue;
        for (var i = 0; i < 500; i++)
        {
            Pose(plutchik, category);
            min = Mathf.Min(min, go.transform.localPosition.x);
            max = Mathf.Max(max, go.transform.localPosition.x);
        }
        return max - min;
    }

    [Test]
    public void Joy_BobsFurtherThanSadness()
    {
        TestUtil.SetField(posture, "maxTremble", 0f);
        var plutchik = new EmotionTranslationPlutchik();

        Assert.That(BobRange(plutchik, "joy"), Is.GreaterThan(BobRange(plutchik, "sadness")));
    }

    float BobRange(IEmotionTranslation model, string category)
    {
        float min = float.MaxValue, max = float.MinValue;
        for (var i = 0; i < 2000; i++)
        {
            Pose(model, category);
            min = Mathf.Min(min, go.transform.localPosition.y);
            max = Mathf.Max(max, go.transform.localPosition.y);
        }
        return max - min;
    }

    // Russell's model has no dominance: before the reference postures, its "angry" rose like "excited" (issue #19).
    [Test]
    public void RussellsAngry_ApproachesAndDoesNotRise()
    {
        StandStill();
        smiley.EmotionModel = EmotionModel.Russell;

        Pose(new EmotionTranslationRussell(), "angry");

        Assert.That(go.transform.localPosition.y, Is.LessThan(2));
        Assert.That(go.transform.localPosition.z, Is.LessThan(2.96f));
    }

    [Test]
    public void ChangingTheEmotionModel_GlidesToTheNewPosture()
    {
        StandStill();
        Assert.That(new EmotionTranslationRussell().TryToPad("angry", out var angry));
        Pose(angry.x, angry.y, angry.z);
        var before = go.transform.localPosition;

        // A long transition: right after the change the posture has hardly moved.
        TestUtil.SetField(smiley, "transitionTime", 1000f);
        smiley.EmotionModel = EmotionModel.Russell;
        Pose(angry.x, angry.y, 0);
        Assert.That(Vector3.Distance(go.transform.localPosition, before), Is.LessThan(0.001f));

        // The end of the transition: Russell's angry approaches.
        TestUtil.SetField(smiley, "transitionTime", 1e-4f);
        Pose(angry.x, angry.y, 0);
        Assert.That(go.transform.localPosition.z, Is.LessThan(before.z - 0.04f));
    }

    // A gesture (#7) adds its rotation to the posture and leaves position and size alone; when it is over, the posture is as before.
    [Test]
    public void Gesture_AddsItsRotationToThePosture_AndLeavesPositionAndSize()
    {
        StandStill();
        var plutchik = new EmotionTranslationPlutchik();
        Pose(plutchik, "joy");
        var position = go.transform.localPosition;
        var rotation = go.transform.localRotation;
        var scale = go.transform.localScale;

        var gesture = posture.Gestures;
        Assert.That(gesture.Play("nod"));
        gesture.Step(0.175f);   // the middle of the first dip
        posture.SendMessage("Update");

        Assert.That(Quaternion.Angle(go.transform.localRotation, rotation), Is.GreaterThan(5f));
        Assert.That(FaceUp, Is.LessThan((rotation * Vector3.back).y - 0.05f), "a nod lowers the face");
        Assert.That(Vector3.Distance(go.transform.localPosition, position), Is.LessThan(1e-5f));
        Assert.That(go.transform.localScale, Is.EqualTo(scale));

        gesture.Step(2f);
        posture.SendMessage("Update");

        Assert.That(Quaternion.Angle(go.transform.localRotation, rotation), Is.LessThan(0.01f));
    }
}
