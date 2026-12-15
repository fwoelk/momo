using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector of <see cref="EmotionInput"/>, one slider per PAD dimension (slider mode), an Emotion menu that picks an emotion
/// category (category mode) or, in slider mode, shows the category closest to the smiley's emotion and its distance,
/// and the emotion model. The labels of the active mode are bold, and the hints are those of the tab. In Play mode
/// it changes the smiley like the tab; in edit mode it sets the smiley's starting values, and a picked category sets
/// them to its typical point at once.
/// </summary>
[CustomEditor(typeof(EmotionInput))]
public class EmotionInputEditor : Editor
{
    const string ModelHint = "Names the emotion and decides which reference faces show it.";

    // The smiley moves by itself in Play mode, during a transition.
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        var input = (EmotionInput)target;
        var smiley = input.Smiley;
        var categoryMode = input.SelectedCategory != null;
        var hasDominance = input.EmotionModel != EmotionModel.Russell;
        var sliderStyle = categoryMode ? EditorStyles.label : EditorStyles.boldLabel;
        EditorGUI.BeginChangeCheck();
        var v = Slider(new GUIContent("Pleasure", EmotionInput.PleasureHint + EmotionInput.SliderHint), smiley.Pleasure, sliderStyle);
        var a = Slider(new GUIContent("Arousal", EmotionInput.ArousalHint + EmotionInput.SliderHint), smiley.Arousal, sliderStyle);
        var d = hasDominance
            ? Slider(new GUIContent("Dominance", EmotionInput.DominanceHint + EmotionInput.SliderHint), smiley.Dominance, sliderStyle)
            : Slider(new GUIContent("Dominance", EmotionInput.NoDominanceHint), smiley.Dominance, EditorStyles.label, false);
        // Only write back when a slider was moved, so a running transition is not cancelled.
        if (EditorGUI.EndChangeCheck())
            Change(smiley, "Set Emotion", () => smiley.SetEmotion(v, a, d));

        var rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent("Emotion", EmotionInput.EmotionHint),
            categoryMode ? EditorStyles.boldLabel : EditorStyles.label);
        if (EditorGUI.DropdownButton(rect, new GUIContent(input.EmotionText), FocusType.Keyboard))
        {
            var menu = new GenericMenu();
            var picked = categoryMode ? input.EmotionCategory : null;
            foreach (var category in input.EmotionCategories)
                menu.AddItem(new GUIContent(category), category == picked, () => SelectEmotionCategory(input, category));
            menu.DropDown(rect);
        }

        EditorGUI.BeginChangeCheck();
        var model = (EmotionModel)EditorGUILayout.EnumPopup(new GUIContent("Emotion Model", ModelHint), input.EmotionModel);
        if (EditorGUI.EndChangeCheck())
            Change(smiley, "Set Emotion Model", () => input.SelectEmotionModel(model));
    }

    // In Play mode the smiley glides to the typical point; in edit mode it is set there as its starting values.
    static void SelectEmotionCategory(EmotionInput input, string category)
    {
        if (Application.isPlaying)
            input.SelectEmotionCategory(category);
        else if (input.EmotionTranslation.TryToPad(category, out var pad))
            Change(input.Smiley, "Set Emotion", () => input.Smiley.SetEmotion(pad.x, pad.y, pad.z));
    }

    // In edit mode the change is one of the smiley's starting values, so it can be undone and is saved.
    static void Change(EmotionSmiley smiley, string name, System.Action change)
    {
        if (!Application.isPlaying)
            Undo.RecordObject(smiley, name);
        change();
        if (!Application.isPlaying)
            PrefabUtility.RecordPrefabInstancePropertyModifications(smiley);
    }

    static float Slider(GUIContent label, float value, GUIStyle labelStyle, bool enabled = true)
    {
        var rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label, labelStyle);
        // Only the slider is disabled, so the label still shows its hint.
        using (new EditorGUI.DisabledScope(!enabled))
            return EditorGUI.Slider(rect, value, -1, 1);
    }
}
