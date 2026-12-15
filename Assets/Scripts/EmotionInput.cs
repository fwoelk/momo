using System.Linq;
using UnityEngine;

/// <summary>
/// Sets the emotion of the <see cref="EmotionSmiley"/> on this object in two ways: as a PAD point (slider mode), or by
/// picking an emotion category of its <see cref="EmotionModel"/>, which moves the smiley smoothly to the typical point
/// of the category (category mode). Anything else that moves the smiley ends the category mode. In slider mode it gives
/// the category closest to the smiley's emotion and its distance. Shown by its own inspector; the
/// <see cref="AffectTab"/> of the settings window uses its emotion model.
/// </summary>
[RequireComponent(typeof(EmotionSmiley))]
public class EmotionInput : MonoBehaviour
{
    public const string PleasureHint = "Unpleasant (-1) to pleasant (1).";
    public const string ArousalHint = "Calm (-1) to activated (1).";
    public const string DominanceHint = "Controlled (-1) to in control (1).";
    public const string EmotionHint = "Pick an emotion category. The sliders move to its typical point.";
    public const string SliderHint = " Moving a slider shows the closest emotion category.";
    public const string NoDominanceHint = "Russell's emotion model has no dominance: it stays at 0.";

    [Tooltip("Optional: the emotion category the smiley starts with, instead of neutral.")]
    [SerializeField] string startEmotion;

    EmotionSmiley smiley;
    string[] emotionCategories;
    string selectedCategory;
    Vector3 selectedPad;
    IEmotionTranslation translation;
    EmotionModel translationModel;

    // Also used by the inspector in edit mode, where Awake has not run.
    public EmotionSmiley Smiley => smiley != null ? smiley : smiley = GetComponent<EmotionSmiley>();

    /// <summary>The emotion model of the smiley.</summary>
    public EmotionModel EmotionModel => Smiley.EmotionModel;

    /// <summary>The translation between PAD points and the categories of the <see cref="EmotionModel"/>.</summary>
    public IEmotionTranslation EmotionTranslation
    {
        get
        {
            FollowEmotionModel();
            return translation;
        }
    }

    /// <summary>The emotion categories of the <see cref="EmotionModel"/>.</summary>
    public string[] EmotionCategories
    {
        get
        {
            FollowEmotionModel();
            return emotionCategories;
        }
    }

    /// <summary>The emotion category picked with <see cref="SelectEmotionCategory"/> (category mode); null in slider mode.</summary>
    public string SelectedCategory
    {
        get
        {
            FollowEmotionModel();
            // Anything else that moves the smiley ends the category mode.
            if (selectedCategory != null && Smiley.Destination != selectedPad)
                selectedCategory = null;
            return selectedCategory;
        }
    }

    /// <summary>
    /// The category of the smiley's emotion in the selected <see cref="EmotionModel"/>: the picked category in category mode,
    /// the category closest to the smiley's emotion in slider mode.
    /// </summary>
    public string EmotionCategory =>
        SelectedCategory ?? EmotionTranslation.ToCategory(new Vector3(Smiley.Pleasure, Smiley.Arousal, Smiley.Dominance));

    /// <summary>
    /// The text of the Emotion menu: the picked category in category mode; in slider mode the closest category with its
    /// distance from the smiley's emotion, e.g. "anger (0.32)".
    /// </summary>
    public string EmotionText => SelectedCategory ??
        EmotionTranslations.CategoryWithDistance(EmotionTranslation, new Vector3(Smiley.Pleasure, Smiley.Arousal, Smiley.Dominance));

    void Awake()
    {
        smiley = GetComponent<EmotionSmiley>();
    }

    void Start()
    {
        if (string.IsNullOrEmpty(startEmotion))
            return;
        if (!SelectEmotionCategory(startEmotion))
        {
            AppLog.Warn($"EmotionInput: the emotion model has no category '{startEmotion}' to start with.");
            return;
        }
        var pad = Smiley.Destination;   // there at once, not gliding there
        Smiley.SetEmotion(pad.x, pad.y, pad.z);
    }

    /// <summary>
    /// Selects the emotion model of the smiley, which gives the categories of <see cref="EmotionTranslation"/> and the
    /// faces. The smiley keeps its pleasure and arousal; Russell's model sets the dominance to 0. A picked category is
    /// not a category of the new model, so this ends the category mode.
    /// </summary>
    public void SelectEmotionModel(EmotionModel model)
    {
        Smiley.EmotionModel = model;
    }

    // The model can also be changed on the smiley itself, so the translation follows it on every use.
    void FollowEmotionModel()
    {
        if (translation != null && translationModel == EmotionModel)
            return;
        translationModel = EmotionModel;
        translation = EmotionTranslations.Create(translationModel);
        emotionCategories = translation.Categories.ToArray();
        selectedCategory = null;
    }

    /// <summary>
    /// Picks an emotion category of the selected <see cref="EmotionModel"/> (category mode): the smiley moves smoothly to
    /// the typical point of the category. False if the model does not have this category.
    /// </summary>
    public bool SelectEmotionCategory(string category)
    {
        if (!EmotionTranslation.TryToPad(category, out var pad))
            return false;
        Smiley.TransitionTo(pad.x, pad.y, pad.z);
        selectedCategory = category.ToLowerInvariant();
        selectedPad = pad;
        return true;
    }
}
