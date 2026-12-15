using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Utils;

public class EmotionInputTests
{
    GameObject go;
    EmotionSmiley smiley;
    EmotionInput input;

    [SetUp]
    public void SetUp()
    {
        go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        smiley = go.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson",
            new TextAsset(File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 256);
        input = go.AddComponent<EmotionInput>();
        go.SetActive(true);
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(go);
    }

    Vector3 Pad => new Vector3(smiley.Pleasure, smiley.Arousal, smiley.Dominance);

    [Test]
    public void StartEmotion_SetsTheSmileyAtOnce_AndShowsTheCategory()
    {
        var other = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        other.SetActive(false);
        var otherSmiley = other.AddComponent<EmotionSmiley>();
        TestUtil.SetField(otherSmiley, "facesJson", new TextAsset(File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"))));
        TestUtil.SetField(otherSmiley, "textureWidth", 256);
        var otherInput = other.AddComponent<EmotionInput>();
        TestUtil.SetField(otherInput, "startEmotion", "trust");

        try
        {
            other.SetActive(true);
            // Start runs on the first frame; the test calls it as Unity would.
            other.SendMessage("Start");

            Assert.That(otherInput.SelectedCategory, Is.EqualTo("trust"));
            otherInput.EmotionTranslation.TryToPad("trust", out var pad);
            Assert.That(new Vector3(otherSmiley.Pleasure, otherSmiley.Arousal, otherSmiley.Dominance), Is.EqualTo(pad).Using(new Vector3EqualityComparer(1e-3f)), "no glide");
        }
        finally
        {
            Object.Destroy(other);
        }
    }

    [Test]
    public void StartsInSliderMode()
    {
        Assert.That(input.SelectedCategory, Is.Null);
        Assert.That(input.EmotionCategory, Is.EqualTo("neutral"));
    }

    [Test]
    public async System.Threading.Tasks.Task SelectEmotionCategory_GlidesToTheTypicalPointAndKeepsTheCategory()
    {
        Assert.That(input.SelectEmotionCategory("Anger"), Is.True);

        Assert.That(input.SelectedCategory, Is.EqualTo("anger"));
        Assert.That(input.EmotionCategory, Is.EqualTo("anger"), "the picked category, although the smiley is still neutral");
        Assert.That(Pad, Is.EqualTo(Vector3.zero), "should not jump to the typical point");

        input.EmotionTranslation.TryToPad("anger", out var anger);
        await TestUtil.WaitUntil(() => Pad == anger);
        Assert.That(input.SelectedCategory, Is.EqualTo("anger"));
    }

    [Test]
    public void MovingTheSmiley_ReturnsToSliderMode()
    {
        input.SelectEmotionCategory("anger");

        // What a slider of the Affect tab or the inspector does, and what any other code does that sets the emotion.
        smiley.SetEmotion(0.8f, 0.5f, 0.4f);

        Assert.That(input.SelectedCategory, Is.Null);
        Assert.That(input.EmotionCategory, Is.EqualTo("joy"));
    }

    [Test]
    public void EmotionText_ShowsTheDistanceInSliderModeOnly()
    {
        Assert.That(input.EmotionText, Is.EqualTo($"neutral ({0f:0.00})"));

        smiley.SetEmotion(0, 0.12f, 0);
        Assert.That(input.EmotionText, Is.EqualTo($"neutral ({0.12f:0.00})"));

        input.SelectEmotionCategory("anger");
        Assert.That(input.EmotionText, Is.EqualTo("anger"));
    }

    [Test]
    public void SelectEmotionModel_ReturnsToSliderModeAndKeepsPleasureAndArousal()
    {
        input.SelectEmotionCategory("anger");
        input.EmotionTranslation.TryToPad("anger", out var anger);

        input.SelectEmotionModel(EmotionModel.Russell);

        Assert.That(input.SelectedCategory, Is.Null);
        // Russell's model has no dominance.
        Assert.That(smiley.Destination, Is.EqualTo(new Vector3(anger.x, anger.y, 0)));
    }

    [Test]
    public void SelectEmotionModel_SetsTheModelOfTheSmiley()
    {
        input.SelectEmotionModel(EmotionModel.Russell);

        Assert.That(smiley.EmotionModel, Is.EqualTo(EmotionModel.Russell));
    }

    [Test]
    public void EmotionModelSetOnTheSmiley_ChangesTheCategories()
    {
        input.SelectEmotionCategory("anger");

        smiley.EmotionModel = EmotionModel.Russell;

        Assert.That(input.EmotionModel, Is.EqualTo(EmotionModel.Russell));
        Assert.That(input.SelectedCategory, Is.Null);
        Assert.That(input.EmotionTranslation, Is.InstanceOf<EmotionTranslationRussell>());
        Assert.That(input.SelectEmotionCategory("excited"), Is.True);
    }

    [Test]
    public void SelectEmotionCategory_UnknownCategory_ChangesNothing()
    {
        input.SelectEmotionCategory("anger");

        // A category of Russell, not of Plutchik.
        Assert.That(input.SelectEmotionCategory("excited"), Is.False);

        Assert.That(input.SelectedCategory, Is.EqualTo("anger"));
    }
}
