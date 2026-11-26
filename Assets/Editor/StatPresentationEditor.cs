using UnityEditor;

public static class StatPresentationEditor
{
    public static void Draw(SerializedObject serialized, bool ship)
    {
        EditorGUILayout.PropertyField(serialized.FindProperty("localizedDisplayName"));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Detailed Presentation", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serialized.FindProperty("detailedPortraitSprite"));
        EditorGUILayout.HelpBox("Use a finished, colored portrait sprite. Empty uses the current content icon; Summary/recoloring remain unchanged.", MessageType.None);
        if (ship)
        {
            EditorGUILayout.PropertyField(serialized.FindProperty("detailedActiveAbilityName"));
            EditorGUILayout.PropertyField(serialized.FindProperty("detailedPassiveAbilityName"));
        }
        else
        {
            EditorGUILayout.PropertyField(serialized.FindProperty("detailedEffectName"));
            EditorGUILayout.PropertyField(serialized.FindProperty("overrideDetailedOverview"));
            if (serialized.FindProperty("overrideDetailedOverview").boolValue)
                StatDisplayLayoutEditor.Draw(serialized.FindProperty("detailedOverviewStats"), false);
            else EditorGUILayout.HelpBox("Top-left overview uses Summary cards when configured, otherwise existing Stat Display. Full cards stay below the description.", MessageType.None);
        }
        var summary = serialized.FindProperty("summary");
        summary.isExpanded = EditorGUILayout.Foldout(summary.isExpanded, "Summary (Hangar)", true);
        if (summary.isExpanded)
        {
            EditorGUILayout.PropertyField(summary.FindPropertyRelative("overrideExisting"));
            if (summary.FindPropertyRelative("overrideExisting").boolValue)
            {
                StatDisplayLayoutEditor.Draw(summary.FindPropertyRelative("stats"), false);
                if (ship)
                {
                    EditorGUILayout.LabelField("Passive Summary Cards");
                    StatDisplayLayoutEditor.Draw(summary.FindPropertyRelative("passiveStats"), false);
                    StatDescriptionEditor.Draw(summary.FindPropertyRelative("passiveDescription"), "Passive Summary Description");
                    EditorGUILayout.LabelField("Active Summary Cards");
                    StatDisplayLayoutEditor.Draw(summary.FindPropertyRelative("activeStats"), false);
                    StatDescriptionEditor.Draw(summary.FindPropertyRelative("activeDescription"), "Active Summary Description");
                }
                else StatDescriptionEditor.Draw(summary.FindPropertyRelative("description"), "Summary Description");
            }
            else EditorGUILayout.HelpBox("Compatibility: Summary uses existing cards and descriptions. Enable Override Existing to select a separate brief layout; values still use the same stat catalog.", MessageType.Info);
        }
        if (!ship) return;
        var details = serialized.FindProperty("detailedStats");
        details.isExpanded = EditorGUILayout.Foldout(details.isExpanded, "Detailed Ship Card Sections", true);
        if (!details.isExpanded) return;
        EditorGUILayout.PropertyField(details.FindPropertyRelative("overrideExisting"));
        if (!details.FindPropertyRelative("overrideExisting").boolValue)
        { EditorGUILayout.HelpBox("Compatibility: ability cards come from the existing inline description bindings; remaining existing cards stay in General. Enable Override Existing for explicit independent layouts.", MessageType.Info); return; }
        foreach (string section in new[] { "general", "passive", "active" })
        {
            EditorGUILayout.LabelField(section, EditorStyles.boldLabel);
            StatDisplayLayoutEditor.Draw(details.FindPropertyRelative(section), false);
        }
    }
}
