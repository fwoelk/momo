using System.IO;
using NUnit.Framework;
using UnityEngine;

public class EmotionSmileyTests
{
    static readonly string SmileyDir = Path.Combine(Application.dataPath, "Smiley");

    SmileyFaces faces, russellFaces;

    [SetUp]
    public void SetUp()
    {
        var json = File.ReadAllText(Path.Combine(SmileyDir, "emotion_faces.json"));
        faces = new SmileyFaces(json, EmotionModel.Plutchik);
        russellFaces = new SmileyFaces(json, EmotionModel.Russell);
    }

    [Test]
    public void Interpolate_ReturnsReferenceFacesAtTheirPositions()
    {
        Assert.That(faces.All.Length, Is.EqualTo(14));
        foreach (var face in faces.All)
        {
            var p = faces.Interpolate(face.pad[0], face.pad[1], face.pad[2]);
            Assert.That(p.ToVector(), Is.EqualTo(face.ToVector()).Within(1e-4f), face.label);
        }
        Assert.That(russellFaces.All.Length, Is.EqualTo(13));
        foreach (var face in russellFaces.All)
        {
            var p = russellFaces.Interpolate(face.pad[0], face.pad[1], face.pad[2]);
            Assert.That(p.ToVector(), Is.EqualTo(face.ToVector()).Within(1e-4f), face.label);
        }
    }

    // Expected values computed with tools/smiley/smiley.py.
    [TestCase(-0.4f, 0.6f, 0.2f, new[] { -0.3339f, -3.3880f, 1.7770f, 70.4130f, -77.4221f, 103.1216f, -27.0014f, 20.6638f, 2.6608f, 0f })]
    [TestCase(0.8f, -0.6f, -0.2f, new[] { 0.1822f, 8.7398f, 9.7592f, 42.2558f, -57.8127f, 105.9211f, 38.0640f, 19.9710f, 0.6791f, 0f })]
    public void Interpolate_MatchesPythonImplementation(float v, float a, float d, float[] expected)
    {
        Assert.That(faces.Interpolate(v, a, d).ToVector(), Is.EqualTo(expected).Within(1e-3f));
    }

    // Expected values computed with tools/smiley/smiley.py -m russell.
    [TestCase(-0.4f, 0.6f, new[] { 0.7108f, 22.5802f, -11.1231f, 142.1080f, -132.5618f, 100.9066f, -96.0177f, 36.4543f, 0.0226f, 0.0071f })]
    [TestCase(0.3f, -0.5f, new[] { 0.1642f, -1.0474f, 7.2039f, 21.3717f, -69.9158f, 105.1799f, 35.9750f, 1.5025f, 0.4730f, 0.0069f })]
    public void Interpolate_RussellFaces_MatchesPythonImplementation(float v, float a, float[] expected)
    {
        Assert.That(russellFaces.Interpolate(v, a, 0).ToVector(), Is.EqualTo(expected).Within(1e-3f));
    }

    // Each emotion model brings its own faces (docs/adr/0008): the same point is shown differently.
    [Test]
    public void TheSamePoint_HasADifferentFacePerEmotionModel()
    {
        // The direction of Russell's "angry": lowered brows there, raised ones with Plutchik's faces.
        new EmotionTranslationRussell().TryToPad("angry", out var angry);

        Assert.That(russellFaces.Interpolate(angry.x, angry.y, 0).brow_tilt, Is.LessThan(-0.9f));
        Assert.That(faces.Interpolate(angry.x, angry.y, 0).brow_tilt, Is.GreaterThan(-0.5f));
    }

    // The faces for single emotion categories of Russell look as designed at the typical points of the translation.
    [TestCase("astonished")]
    [TestCase("angry")]
    [TestCase("afraid")]
    [TestCase("bored")]
    public void RussellCategoryFaces_AreAtTheTypicalPointsOfTheTranslation(string category)
    {
        new EmotionTranslationRussell().TryToPad(category, out var typical);
        var face = System.Array.Find(russellFaces.All, f => f.label == category);

        Assert.That(Vector3.Distance(new Vector3(face.pad[0], face.pad[1], face.pad[2]), typical), Is.LessThan(1e-4f));
        Assert.That(russellFaces.Interpolate(typical.x, typical.y, typical.z).ToVector(), Is.EqualTo(face.ToVector()).Within(1e-2f));
    }

    // The eight sectors of Russell's circle lie at steps of 45° on the circle of his emotion categories, in the plane of pleasure and arousal.
    [Test]
    public void RussellSectorFaces_AreAtStepsOf45DegreesOnTheCircle()
    {
        var sectors = new[] { "pleasure", "excitement", "arousal", "distress", "misery", "depression", "sleepiness", "contentment" };
        for (var i = 0; i < sectors.Length; i++)
        {
            var face = System.Array.Find(russellFaces.All, f => f.label == sectors[i]);
            var angle = i * 45 * Mathf.Deg2Rad;
            Assert.That(face.pad[0], Is.EqualTo(0.7f * Mathf.Cos(angle)).Within(1e-4f), sectors[i]);
            Assert.That(face.pad[1], Is.EqualTo(0.7f * Mathf.Sin(angle)).Within(1e-4f), sectors[i]);
            Assert.That(face.pad[2], Is.Zero, sectors[i]);
        }
    }

    // The faces of Plutchik's emotion categories look as designed at the typical points of the translation (docs/adr/0007).
    [TestCase("joy")]
    [TestCase("trust")]
    [TestCase("fear")]
    [TestCase("surprise")]
    [TestCase("sadness")]
    [TestCase("disgust")]
    [TestCase("anger")]
    public void PlutchikFaces_AreAtTheTypicalPointsOfTheTranslation(string category)
    {
        new EmotionTranslationPlutchik().TryToPad(category, out var typical);
        var face = System.Array.Find(faces.All, f => f.label == category);

        Assert.That(Vector3.Distance(new Vector3(face.pad[0], face.pad[1], face.pad[2]), typical), Is.LessThan(1e-4f));
        Assert.That(faces.Interpolate(typical.x, typical.y, typical.z).ToVector(), Is.EqualTo(face.ToVector()).Within(1e-2f));
    }

    [Test]
    public void AnticipationFace_IsFurtherOutThanItsTypicalPointWhichIsAlmostNeutral()
    {
        new EmotionTranslationPlutchik().TryToPad("anticipation", out var typical);
        var face = System.Array.Find(faces.All, f => f.label == "anticipation");
        var point = new Vector3(face.pad[0], face.pad[1], face.pad[2]);

        Assert.That(Vector3.Angle(point, typical), Is.LessThan(0.1f));
        Assert.That(point.magnitude, Is.EqualTo(0.7f).Within(1e-3f));
        // At the typical point it shows a quarter of the designed expression.
        var shown = faces.Interpolate(typical.x, typical.y, typical.z);
        Assert.That(shown.brow_raise, Is.EqualTo(face.brow_raise * typical.magnitude / 0.7f).Within(0.1f));
    }

    [Test]
    public void Interpolate_GrowsWithTheDistanceUpToTheLimit()
    {
        // Along the direction of the corner (1, 1, 1), whose face has a mouth curve of 150 at the distance √3.
        float Curve(float c) => faces.Interpolate(c, c, c).mouth_curve;

        Assert.That(Curve(0), Is.Zero);
        Assert.That(Curve(0.5f), Is.EqualTo(75).Within(1e-3f));
        Assert.That(Curve(1), Is.EqualTo(150).Within(1e-3f));
        // Beyond the cube the expression is exaggerated, but not more than MaxStrength.
        Assert.That(Curve(1.2f), Is.EqualTo(180).Within(1e-3f));
        Assert.That(Curve(3), Is.EqualTo(150 * SmileyFaces.MaxStrength).Within(1e-3f));
    }

    [Test]
    public void Interpolate_BlendsNeighbouringFacesByTheAngle()
    {
        FaceParams Reference(string label) => System.Array.Find(faces.All, f => f.label == label);
        Vector3 Point(FaceParams f) => new Vector3(f.pad[0], f.pad[1], f.pad[2]);
        FaceParams anger = Reference("anger"), disgust = Reference("disgust"), joy = Reference("joy");

        // A little off the direction of a reference face it is still almost that face.
        var nearJoy = Point(joy) + new Vector3(0, 0.03f, 0);
        Assert.That(faces.Interpolate(nearJoy.x, nearJoy.y, nearJoy.z).mouth_curve, Is.EqualTo(joy.mouth_curve).Within(5));

        // Between two neighbouring directions the face is between the two faces: brows between angry and disgusted.
        var between = (Point(anger) + Point(disgust)) / 2;
        Assert.That(faces.Interpolate(between.x, between.y, between.z).brow_tilt,
            Is.GreaterThan(anger.brow_tilt + 0.05f).And.LessThan(disgust.brow_tilt - 0.05f));
    }

    // Every reference face brings a reference posture (docs/adr/0013); the neutral one is rest.
    [Test]
    public void EveryReferenceFace_HasAPosture_AndNeutralIsRest()
    {
        foreach (var set in new[] { faces, russellFaces })
            foreach (var face in set.All)
            {
                Assert.That(face.posture, Is.Not.Null, face.label);
                var isNeutral = System.Array.TrueForAll(face.pad, c => c == 0);
                Assert.That(System.Array.Exists(face.posture.ToVector(), v => v != 0), Is.EqualTo(!isNeutral), face.label);
            }
    }

    [Test]
    public void InterpolatePosture_ReturnsReferencePosturesAtTheirPositions()
    {
        foreach (var set in new[] { faces, russellFaces })
            foreach (var face in set.All)
                Assert.That(set.InterpolatePosture(face.pad[0], face.pad[1], face.pad[2]).ToVector(),
                    Is.EqualTo(face.posture.ToVector()).Within(1e-4f), face.label);
    }

    [Test]
    public void InterpolatePosture_BlendsLikeTheFaces()
    {
        PostureParams Reference(string label) => System.Array.Find(faces.All, f => f.label == label).posture;
        new EmotionTranslationPlutchik().TryToPad("anger", out var anger);
        new EmotionTranslationPlutchik().TryToPad("disgust", out var disgust);

        // Halfway to the typical point the posture is half as strong.
        var half = anger / 2;
        Assert.That(faces.InterpolatePosture(half.x, half.y, half.z).approach, Is.EqualTo(Reference("anger").approach / 2).Within(1e-4f));

        // Between two neighbouring directions it is between the two postures: anger approaches, disgust withdraws.
        var between = (anger + disgust) / 2;
        Assert.That(faces.InterpolatePosture(between.x, between.y, between.z).approach,
            Is.GreaterThan(Reference("disgust").approach).And.LessThan(Reference("anger").approach));
    }

    [Test]
    public void InterpolatePosture_StaysInTheRanges()
    {
        foreach (var x in new[] { -3f, -1f, 0f, 1f, 3f })
            foreach (var y in new[] { -3f, -1f, 0f, 1f, 3f })
                foreach (var z in new[] { -3f, -1f, 0f, 1f, 3f })
                    foreach (var set in new[] { faces, russellFaces })
                    {
                        var p = set.InterpolatePosture(x, y, z);
                        foreach (var v in new[] { p.rise, p.pitch, p.roll, p.yaw, p.scale, p.approach, p.bob_frequency })
                            Assert.That(v, Is.InRange(-1f, 1f));
                        foreach (var v in new[] { p.bob_amplitude, p.bob_bounce, p.tremble })
                            Assert.That(v, Is.InRange(0f, 1f));
                    }
    }

    [Test]
    public void Interpolate_KeepsTheFeaturesOnTheFace()
    {
        foreach (var x in new[] { -3f, -1f, 0f, 1f, 3f })
            foreach (var y in new[] { -3f, -1f, 0f, 1f, 3f })
                foreach (var z in new[] { -3f, -1f, 0f, 1f, 3f })
                {
                    var face = faces.Interpolate(x, y, z);
                    Assert.That(face.brow_raise, Is.InRange(-30f, 34f));
                    Assert.That(face.mouth_width, Is.AtLeast(50f));
                    Assert.That(face.eye_top, Is.AtLeast(face.eye_bottom));
                    Assert.That(russellFaces.Interpolate(x, y, z).mouth_round, Is.InRange(0f, 1f));
                }
    }

    // The C# rasterizer must look like the PNGs rendered by smiley.py (Inkscape).
    // Anti-aliasing differs slightly, so only pixels that are clearly different are counted.
    [TestCase("-1_1_1")]
    [TestCase("1_1_1")]
    [TestCase("0_0_0")]
    [TestCase("joy")]
    [TestCase("fear")]
    [TestCase("surprise")]
    [TestCase("disgust")]
    [TestCase("anger")]
    public void Draw_MatchesPythonRenderedTexture(string name)
    {
        AssertDrawnLike(faces.All[System.Array.FindIndex(faces.All, f => Name(f) == name)], $"Smiley_{name}.png");
    }

    [TestCase("excitement")]
    [TestCase("sleepiness")]
    [TestCase("astonished")]   // the round mouth
    [TestCase("afraid")]
    [TestCase("bored")]
    public void Draw_RussellFace_MatchesPythonRenderedTexture(string label)
    {
        AssertDrawnLike(System.Array.Find(russellFaces.All, f => f.label == label), $"Russell_{label}.png");
    }

    static void AssertDrawnLike(FaceParams face, string image)
    {
        var reference = new Texture2D(2, 2);
        reference.LoadImage(File.ReadAllBytes(Path.Combine(SmileyDir, "Emotions", image)));
        var expected = reference.GetPixels32();
        Object.DestroyImmediate(reference);

        var pixels = new Color32[2048 * 1024];
        SmileyRasterizer.Draw(face, pixels, 2048, 1024);

        var different = 0;
        for (var i = 0; i < pixels.Length; i++)
            if (Mathf.Abs(pixels[i].r - expected[i].r) + Mathf.Abs(pixels[i].g - expected[i].g) +
                Mathf.Abs(pixels[i].b - expected[i].b) > 192)
                different++;
        Assert.That(different, Is.LessThan(500), $"{different} pixels differ clearly from {image}");
    }

    [Test]
    public void Draw_MouthRoundTurnsTheMouthIntoAnOvalWithoutTeeth()
    {
        // An open mouth: 50 to each side of the centre and, in the middle, from 50 above to 50 below the corners,
        // which are at (462, 682) and (562, 672) in texture pixels from the top left.
        var face = faces.Interpolate(0, 0, 0);
        (face.mouth_width, face.mouth_curve, face.mouth_open) = (50, -100, 100);
        var teeth = (1024 - 1 - 650) * 2048 + 522;          // below the upper lip, in the middle
        var aboveCorner = (1024 - 1 - 650) * 2048 + 466;    // above the left corner: beside two arcs, on the outline of an oval
        var pixels = new Color32[2048 * 1024];

        SmileyRasterizer.Draw(face, pixels, 2048, 1024);
        Assert.That(pixels[teeth], Is.EqualTo(SmileyRasterizer.White));
        Assert.That(pixels[aboveCorner], Is.EqualTo(SmileyRasterizer.Background));

        face.mouth_round = 1;
        SmileyRasterizer.Draw(face, pixels, 2048, 1024);
        Assert.That(pixels[teeth], Is.EqualTo(SmileyRasterizer.Ink));
        Assert.That(pixels[aboveCorner], Is.EqualTo(SmileyRasterizer.Ink));
    }

    [Test]
    public void Draw_MouthSlantPullsTheRightCornerUp()
    {
        var face = faces.Interpolate(0, 0, 0);
        // The right mouth corner of the neutral face is at (612, 597) in texture pixels from the top left; a slant
        // of 30 lifts it to (612, 567).
        var lifted = (1024 - 1 - 567) * 2048 + 612;
        var pixels = new Color32[2048 * 1024];

        SmileyRasterizer.Draw(face, pixels, 2048, 1024);
        Assert.That(pixels[lifted], Is.EqualTo(SmileyRasterizer.Background));

        face.mouth_slant = 30;
        SmileyRasterizer.Draw(face, pixels, 2048, 1024);
        Assert.That(pixels[lifted], Is.EqualTo(SmileyRasterizer.Ink));
    }

    [Test]
    public void EmotionSmiley_RedrawsTextureWhenValuesChange()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        var smiley = go.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson", new TextAsset(File.ReadAllText(Path.Combine(SmileyDir, "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 512);
        go.SetActive(true);

        Assert.That(go.GetComponent<Renderer>().material.mainTexture, Is.SameAs(smiley.Texture));
        var neutral = smiley.Texture.GetPixels32();

        smiley.SetEmotion(1, 1, 1);
        smiley.SendMessage("Update");

        Assert.That(smiley.Texture.GetPixels32(), Is.Not.EqualTo(neutral));
        Object.Destroy(go);
    }

    [Test]
    public void EmotionSmiley_EmotionModel_ChangesTheFaceAndRussellFixesDominanceAtZero()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        var smiley = go.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson", new TextAsset(File.ReadAllText(Path.Combine(SmileyDir, "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 512);
        go.SetActive(true);
        Assert.That(smiley.EmotionModel, Is.EqualTo(EmotionModel.Plutchik));

        smiley.SetEmotion(-0.1f, 0.7f, 0.5f);
        smiley.SendMessage("Update");
        var plutchik = smiley.Texture.GetPixels32();

        smiley.EmotionModel = EmotionModel.Russell;
        Assert.That((smiley.Pleasure, smiley.Arousal, smiley.Dominance), Is.EqualTo((-0.1f, 0.7f, 0f)));
        smiley.SendMessage("Update");
        Assert.That(smiley.Texture.GetPixels32(), Is.Not.EqualTo(plutchik), "the model alone changes the face");

        smiley.SetEmotion(0.2f, 0.3f, 0.9f);
        Assert.That(smiley.Dominance, Is.Zero);
        smiley.TransitionTo(1, 1, 1);
        Assert.That(smiley.Destination, Is.EqualTo(new Vector3(1, 1, 0)));

        smiley.EmotionModel = EmotionModel.Plutchik;
        smiley.Dominance = 0.9f;
        Assert.That(smiley.Dominance, Is.EqualTo(0.9f));
        Object.Destroy(go);
    }

    [Test]
    public async System.Threading.Tasks.Task EmotionSmiley_TransitionTo_MovesGraduallyAndSetCancels()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.SetActive(false);
        var smiley = go.AddComponent<EmotionSmiley>();
        TestUtil.SetField(smiley, "facesJson", new TextAsset(File.ReadAllText(Path.Combine(SmileyDir, "emotion_faces.json"))));
        TestUtil.SetField(smiley, "textureWidth", 256);
        go.SetActive(true);

        smiley.TransitionTo(1, 1, 1);
        await TestUtil.WaitUntil(() => smiley.Pleasure > 0.2f);
        Assert.That(smiley.Pleasure, Is.LessThan(1), "should not jump to the target");
        await TestUtil.WaitUntil(() => smiley.Pleasure == 1 && smiley.Arousal == 1 && smiley.Dominance == 1);

        smiley.TransitionTo(-1, -1, -1);
        await Awaitable.NextFrameAsync();
        smiley.SetEmotion(0.4f, 0.4f, 0.4f);
        await Awaitable.NextFrameAsync();
        await Awaitable.NextFrameAsync();
        Assert.That(smiley.Pleasure, Is.EqualTo(0.4f), "setting a value cancels the transition");
        Object.Destroy(go);
    }

    // As smiley.py names the images: after the point if it is a corner or the centre of the cube, else after the label.
    static string Name(FaceParams f) =>
        System.Array.TrueForAll(f.pad, c => c == -1 || c == 0 || c == 1)
            ? string.Join("_", System.Array.ConvertAll(f.pad, c => c.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            : f.label;
}
