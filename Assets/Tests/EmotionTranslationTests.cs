using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

public class EmotionTranslationTests
{
    static readonly EmotionModel[] Models = { EmotionModel.Plutchik, EmotionModel.Russell };

    [TestCase(EmotionModel.Plutchik, typeof(EmotionTranslationPlutchik), "Plutchik")]
    [TestCase(EmotionModel.Russell, typeof(EmotionTranslationRussell), "Russell")]
    public void Create_ReturnsTheTranslationOfTheModel(EmotionModel model, System.Type type, string name)
    {
        var translation = EmotionTranslations.Create(model);

        Assert.That(translation, Is.InstanceOf(type));
        Assert.That(translation.Name, Is.EqualTo(name));
    }

    [Test]
    public void EmotionInput_SelectEmotionModel_SelectsTheTranslation()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        TestUtil.SetField(go.AddComponent<EmotionSmiley>(), "facesJson",
            new TextAsset(File.ReadAllText(Path.Combine(Application.dataPath, "Smiley", "emotion_faces.json"))));
        var input = go.AddComponent<EmotionInput>();
        go.SetActive(true);

        Assert.That(input.EmotionTranslation, Is.InstanceOf<EmotionTranslationPlutchik>());
        input.SelectEmotionModel(EmotionModel.Russell);

        Assert.That(input.EmotionModel, Is.EqualTo(EmotionModel.Russell));
        Assert.That(input.EmotionTranslation, Is.InstanceOf<EmotionTranslationRussell>());
        Assert.That(input.EmotionCategory, Is.EqualTo("neutral"));
        go.GetComponent<EmotionSmiley>().SetEmotion(0.8f, 0, 0);
        Assert.That(input.EmotionCategory, Is.EqualTo("pleased"));
        Object.Destroy(go);
    }

    [TestCase(EmotionModel.Plutchik, 8)]
    [TestCase(EmotionModel.Russell, 28)]
    public void Categories_AreThoseOfTheModelAndNeutral(EmotionModel model, int count)
    {
        var categories = EmotionTranslations.Create(model).Categories;

        Assert.That(categories.Count, Is.EqualTo(count + 1));
        Assert.That(categories, Is.Unique);
        Assert.That(categories, Does.Contain("neutral"));
        Assert.That(categories, Is.All.Matches<string>(l => l == l.ToLowerInvariant()));
    }

    [TestCaseSource(nameof(Models))]
    public void EveryCategory_TranslatesToPadAndBack(EmotionModel model)
    {
        var translation = EmotionTranslations.Create(model);
        foreach (var category in translation.Categories)
        {
            Assert.That(translation.TryToPad(category, out var pad), Is.True, category);
            Assert.That(new[] { pad.x, pad.y, pad.z }, Is.All.InRange(-1f, 1f), category);
            Assert.That(translation.ToCategory(pad), Is.EqualTo(category));
        }
    }

    [TestCaseSource(nameof(Models))]
    public void NeutralPoint_IsNeutral(EmotionModel model)
    {
        var translation = EmotionTranslations.Create(model);

        Assert.That(translation.ToCategory(new Vector3(0f, 0f, 0f)), Is.EqualTo("neutral"));
        Assert.That(translation.ToCategory(new Vector3(0.1f, -0.1f, 0f)), Is.EqualTo("neutral"));
        Assert.That(translation.TryToPad("neutral", out var pad), Is.True);
        Assert.That(pad, Is.EqualTo(new Vector3(0f, 0f, 0f)));
    }

    [TestCaseSource(nameof(Models))]
    public void TryToPad_IgnoresCaseAndRejectsUnknownCategories(EmotionModel model)
    {
        var translation = EmotionTranslations.Create(model);
        var category = translation.Categories[0];

        Assert.That(translation.TryToPad(category.ToUpperInvariant(), out var upper), Is.True);
        translation.TryToPad(category, out var lower);
        Assert.That(upper, Is.EqualTo(lower));
        Assert.That(translation.TryToPad("no such emotion", out _), Is.False);
        Assert.That(translation.TryToPad(null, out _), Is.False);
    }

    [TestCaseSource(nameof(Models))]
    public void TryGetDistance_IsZeroAtTheTypicalPointAndRejectsUnknownCategories(EmotionModel model)
    {
        var translation = EmotionTranslations.Create(model);
        foreach (var category in translation.Categories)
        {
            translation.TryToPad(category, out var pad);
            Assert.That(translation.TryGetDistance(pad, category.ToUpperInvariant(), out var distance), Is.True, category);
            Assert.That(distance, Is.Zero, category);
        }
        Assert.That(translation.TryGetDistance(Vector3.zero, "no such emotion", out _), Is.False);
    }

    [Test]
    public void TryGetDistance_IsTheDistanceFromTheTypicalPoint()
    {
        var plutchik = new EmotionTranslationPlutchik();
        plutchik.TryToPad("anger", out var anger);

        plutchik.TryGetDistance(anger + new Vector3(0.3f, 0, 0.4f), "anger", out var distance);
        Assert.That(distance, Is.EqualTo(0.5f).Within(1e-5f));
        // Neutral is measured from the neutral point.
        plutchik.TryGetDistance(new Vector3(0, 0.1f, 0), "neutral", out distance);
        Assert.That(distance, Is.EqualTo(0.1f).Within(1e-5f));
    }

    [Test]
    public void TryGetDistance_Russell_IgnoresDominance()
    {
        var russell = new EmotionTranslationRussell();
        russell.TryToPad("happy", out var happy);

        russell.TryGetDistance(happy + new Vector3(0, 0.2f, 0.9f), "happy", out var distance);
        Assert.That(distance, Is.EqualTo(0.2f).Within(1e-5f));
    }

    [Test]
    public void CategoryWithDistance_ShowsTheClosestCategoryAndItsDistance()
    {
        var plutchik = new EmotionTranslationPlutchik();
        plutchik.TryToPad("anger", out var anger);

        Assert.That(EmotionTranslations.CategoryWithDistance(plutchik, anger + new Vector3(-0.1f, 0, 0)),
            Is.EqualTo($"anger ({0.1f:0.00})"));
        Assert.That(EmotionTranslations.CategoryWithDistance(plutchik, new Vector3(0, 0.12f, 0)),
            Is.EqualTo($"neutral ({0.12f:0.00})"));
    }

    // Emotion categories on the circle after Russell (1980), each naming the points whose angle is nearest to its own.
    [TestCase(0.8f, 0.1f, "happy")]         // 7.1°
    [TestCase(0.6f, 0.6f, "excited")]       // 45°
    [TestCase(0f, 0.8f, "tense")]           // 90°
    [TestCase(-0.5f, 0.7f, "annoyed")]      // 125.5°
    [TestCase(-0.8f, 0f, "miserable")]      // 180°
    [TestCase(-0.7f, -0.5f, "depressed")]   // 215.5°
    [TestCase(0.1f, -0.8f, "sleepy")]       // 277.1°
    [TestCase(0.6f, -0.6f, "calm")]         // 315°
    public void Russell_NamesThePointByItsAngle(float v, float a, string category)
    {
        var russell = new EmotionTranslationRussell();

        foreach (var dominance in new[] { -1f, 0f, 1f })
            Assert.That(russell.ToCategory(new Vector3(v, a, dominance)), Is.EqualTo(category), $"dominance {dominance}");
    }

    // Angles of Russell (1980): published in the text, or recomputed from his Table 2 (see EmotionTranslationRussell).
    [TestCase("happy", 7.8f)]
    [TestCase("angry", 99.4f)]
    [TestCase("annoyed", 128.8f)]
    [TestCase("sad", 207.5f)]
    [TestCase("tired", 267.7f)]
    [TestCase("at ease", 319.9f)]
    [TestCase("pleased", 353.2f)]
    public void Russell_TypicalPointsAreOnACircleAtRussellsAngles(string category, float degrees)
    {
        Assert.That(new EmotionTranslationRussell().TryToPad(category, out var pad), Is.True);

        Assert.That(Mathf.Repeat(Mathf.Atan2(pad.y, pad.x) * Mathf.Rad2Deg, 360), Is.EqualTo(degrees).Within(0.01f));
        Assert.That(new Vector2(pad.x, pad.y).magnitude, Is.EqualTo(0.7f).Within(1e-5f));
        Assert.That(pad.z, Is.Zero);
    }

    [Test]
    public void Russell_ListsTheCategoriesInTheOrderOfTheCircle()
    {
        var categories = new EmotionTranslationRussell().Categories;

        Assert.That(categories.Take(3), Is.EqualTo(new[] { "happy", "delighted", "excited" }));
        Assert.That(categories.Skip(categories.Count - 2), Is.EqualTo(new[] { "pleased", "neutral" }));
    }

    [Test]
    public void Russell_IgnoresDominanceForNeutral()
    {
        Assert.That(new EmotionTranslationRussell().ToCategory(new Vector3(0f, 0f, 1f)), Is.EqualTo("neutral"));
        // Plutchik's model has dominance and does not.
        Assert.That(new EmotionTranslationPlutchik().ToCategory(new Vector3(0f, 0f, 1f)), Is.Not.EqualTo("neutral"));
    }

    [TestCase(0.8f, 0.5f, 0.4f, "joy")]
    [TestCase(0.5f, -0.3f, 0.5f, "trust")]
    [TestCase(-0.6f, 0.7f, -0.6f, "fear")]
    [TestCase(0.4f, 0.7f, -0.2f, "surprise")]
    [TestCase(-0.7f, -0.4f, -0.4f, "sadness")]
    [TestCase(-0.4f, -0.1f, -0.1f, "disgust")]
    [TestCase(-0.6f, 0.7f, 0.6f, "anger")]
    [TestCase(0.1f, 0.2f, 0.3f, "anticipation")]
    public void Plutchik_NamesTheNearestCategory(float v, float a, float d, string category)
    {
        Assert.That(new EmotionTranslationPlutchik().ToCategory(new Vector3(v, a, d)), Is.EqualTo(category));
    }

    // Ratings of Warriner et al. (2013) on their scale of 1..9, see docs/adr/0006.
    [TestCase("joy", 8.21f, 5.55f, 7.00f)]
    [TestCase("trust", 7.24f, 4.30f, 6.95f)]
    [TestCase("fear", 2.93f, 6.14f, 3.32f)]
    [TestCase("surprise", 7.44f, 6.57f, 5.17f)]
    [TestCase("sadness", 2.40f, 2.81f, 3.84f)]
    [TestCase("disgust", 3.32f, 5.00f, 4.84f)]
    [TestCase("anger", 2.50f, 5.93f, 5.14f)]
    [TestCase("anticipation", 5.26f, 5.39f, 5.53f)]
    public void Plutchik_TypicalPointsAreTheRatingsOfWarriner(string category, float pleasure, float arousal, float dominance)
    {
        Assert.That(new EmotionTranslationPlutchik().TryToPad(category, out var pad), Is.True);

        var expected = (new Vector3(pleasure, arousal, dominance) - Vector3.one * 5) / 4;
        Assert.That(Vector3.Distance(pad, expected), Is.LessThan(1e-4f));
    }

    // Neutral is a category like the others, with the neutral point as its typical point: a point is neutral
    // where no other typical point is closer, however far from the neutral point that is.
    [TestCase(EmotionModel.Russell, 0.3f, 0f, 1f, "neutral")]           // dominance is ignored
    [TestCase(EmotionModel.Russell, 0.4f, 0f, -1f, "pleased")]
    [TestCase(EmotionModel.Plutchik, -0.15f, 0f, 0f, "neutral")]
    [TestCase(EmotionModel.Plutchik, 0.05f, 0.07f, 0.1f, "anticipation")]   // anticipation is rated close to neutral
    public void Neutral_IsTheCategoryWhereItsTypicalPointIsTheNearest(EmotionModel model, float p, float a, float d, string category)
    {
        Assert.That(EmotionTranslations.Create(model).ToCategory(new Vector3(p, a, d)), Is.EqualTo(category));
    }

    [Test]
    public void Plutchik_DominanceSeparatesAngerFromFear()
    {
        var plutchik = new EmotionTranslationPlutchik();
        var anger = new Vector3(-0.6f, 0.26f, 0.6f);
        var fear = new Vector3(-0.6f, 0.26f, -0.6f);

        Assert.That(plutchik.ToCategory(anger), Is.EqualTo("anger"));
        Assert.That(plutchik.ToCategory(fear), Is.EqualTo("fear"));
        // Russell's model has no dominance and gives both the same category.
        var russell = new EmotionTranslationRussell();
        Assert.That(russell.ToCategory(anger), Is.EqualTo(russell.ToCategory(fear)));
    }

    [Test]
    public void Translations_DisagreeOnCategoriesButAllDescribeThePoint()
    {
        var joyful = new Vector3(0.8f, 0.5f, 0.4f);

        Assert.That(Models.Select(m => EmotionTranslations.Create(m).ToCategory(joyful)),
            Is.EqualTo(new[] { "joy", "delighted" }));
    }
}
