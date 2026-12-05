using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BattleAnomalyDefinition))]
public sealed class BattleAnomalyDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        Draw("stableId");
        Draw("icon");
        Draw("title");
        Draw("description");
        Draw("englishTitle");
        Draw("englishDescription");
        Draw("russianTitle");
        Draw("russianDescription");
        Draw("incompatibleIds");
        var settings = serializedObject.FindProperty("settings");
        var kind = settings.FindPropertyRelative("kind");
        EditorGUILayout.PropertyField(kind);
        string property = (BattleAnomalyKind)kind.intValue switch
        {
            BattleAnomalyKind.Ricochet => "ricochet",
            BattleAnomalyKind.ShieldSuppression => "hullMultiplier",
            BattleAnomalyKind.Nebulae => "nebulae",
            BattleAnomalyKind.MeteorShower => "meteors",
            BattleAnomalyKind.SpatialPortals => "portals",
            BattleAnomalyKind.LightAbsorption => "lightAbsorption",
            BattleAnomalyKind.IndestructibleProjectiles => "playerProjectileDamageMultiplier",
            BattleAnomalyKind.EnergyOversaturation => "energyOversaturation",
            _ => null
        };
        if (property != null)
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(property), true);
        serializedObject.ApplyModifiedProperties();

        try { BattleAnomalyPlan.Create(0, new[] { (BattleAnomalyDefinition)target }); }
        catch (System.ArgumentException)
        {
            EditorGUILayout.HelpBox("Use a unique lowercase ID and check the configuration ranges.", MessageType.Error);
        }
    }

    private void Draw(string field) => EditorGUILayout.PropertyField(serializedObject.FindProperty(field), true);
}
