using UnityEditor;
using UnityEngine;

public static class PixelTrailPalettePreview
{
    public static void Draw(PixelTrailPalette palette)
    {
        if (palette == null) return;
        Rect r = GUILayoutUtility.GetRect(16, 24);
        for (int i = 0; i < 16; i++) EditorGUI.DrawRect(new Rect(r.x + r.width * i / 16, r.y, r.width / 16, r.height), palette[i]);
    }
}
[CustomEditor(typeof(PixelTrailProfile))]
public sealed class PixelTrailPaletteProfileEditor : Editor
{
    private PixelTrailPalette preview;
    private void OnEnable() => Rebuild();
    private void Rebuild() { var p = (PixelTrailProfile)target; preview = p.IsValid ? PixelTrailPalette.Create(p) : null; }
    public override void OnInspectorGUI()
    {
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "composition");
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Additional Visual Layers", EditorStyles.boldLabel);
            var composition = serializedObject.FindProperty("composition");
            var effect = composition.FindPropertyRelative("effect");
            EditorGUILayout.PropertyField(effect, new GUIContent("Composition"));
            if (effect.enumValueIndex != 0)
            {
                EditorGUILayout.PropertyField(composition.FindPropertyRelative("maxActiveElements"));
                EditorGUILayout.PropertyField(composition.FindPropertyRelative("maxBirthsPerFrame"));
                EditorGUILayout.PropertyField(composition.FindPropertyRelative("maxVisualQuads"));
                EditorGUILayout.PropertyField(composition.FindPropertyRelative("seed"));
                string field = ((PixelTrailVisualEffect)effect.enumValueIndex).ToString().ToLowerInvariant();
                EditorGUILayout.PropertyField(composition.FindPropertyRelative(field), true);
                EditorGUILayout.HelpBox("Primary particles use the settings above. Additional layers share their births, palette and hull modifiers. Budgets are per Host group, shared by all engines. Crystal/Digital breakup is bounded analytic geometry, without recursive emission.", MessageType.Info);
            }
            if (serializedObject.ApplyModifiedProperties()) Rebuild();
            if (!((PixelTrailProfile)target).IsValid)
                EditorGUILayout.HelpBox("Invalid profile configuration. Check material, palette and ranges of the selected composition.", MessageType.Warning);
        }
        EditorGUILayout.LabelField("Effective 16-color palette"); PixelTrailPalettePreview.Draw(preview);
        if (Application.isPlaying) EditorGUILayout.HelpBox("Change runtime colors on PixelTrailPaletteDemo; profile assets stay unchanged.", MessageType.Info);
    }
}
[CustomEditor(typeof(PixelTrailRenderer))]
public sealed class PixelTrailRuntimePaletteEditor : Editor
{
    public override void OnInspectorGUI() { DrawDefaultInspector(); EditorGUILayout.LabelField("Actual runtime palette"); PixelTrailPalettePreview.Draw(((PixelTrailRenderer)target).RuntimePalette); }
}
[CustomEditor(typeof(PixelTrailPaletteDemo))]
public sealed class PixelTrailPaletteDemoEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
            if (GUILayout.Button("Apply Runtime Trail Color")) ((PixelTrailPaletteDemo)target).ApplyColor();
    }
}
