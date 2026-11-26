using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(CosmeticRewardEntry))]
public sealed class CosmeticRewardEntryDrawer : PropertyDrawer
{
    const float Line = 21;
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => (property.FindPropertyRelative("mode").enumValueIndex == 0 ? 6 : 11) * Line + 8;
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        var rect = new Rect(position.x, position.y, position.width, 19);
        EditorGUI.LabelField(rect, label, EditorStyles.boldLabel); rect.y += Line;
        Draw(ref rect, property, "mode", "Reward Mode");
        Draw(ref rect, property, "policy", "Completion Policy");
        Draw(ref rect, property, "chance", "Reward Chance (1 = guaranteed)");
        if (property.FindPropertyRelative("mode").enumValueIndex == 0)
        {
            var id = property.FindPropertyRelative("contentId");
            string[] guids = AssetDatabase.FindAssets("t:CosmeticCatalog");
            var catalog = guids.Length == 1 ? AssetDatabase.LoadAssetAtPath<CosmeticCatalog>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
            if (catalog != null)
            {
                var items = catalog.ReadItems();
                var names = new string[items.Count + 1]; names[0] = "Select cosmetic (required)";
                int index = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    names[i + 1] = $"{items[i].Type}/{items[i].DisplayName} · {items[i].Rarity}";
                    if (items[i].ContentId == id.stringValue) index = i + 1;
                }
                EditorGUI.BeginChangeCheck();
                int selected = EditorGUI.Popup(rect, "Cosmetic", index, names);
                if (EditorGUI.EndChangeCheck()) id.stringValue = selected > 0 ? items[selected - 1].ContentId : "";
            }
            else EditorGUI.PropertyField(rect, id);
            rect.y += Line;
            EditorGUI.LabelField(rect, "Already owned: skip. Fixed grants one complete item.", EditorStyles.miniLabel);
        }
        else
        {
            Draw(ref rect, property, "type", "Cosmetic Type");
            Draw(ref rect, property, "allowedRarities", "Allowed Rarities");
            Draw(ref rect, property, "count", "Unique Items");
            var weights = property.FindPropertyRelative("rarityWeights");
            foreach (string field in new[] { "common", "rare", "epic", "legendary" }) Draw(ref rect, weights, field, field + " weight (> 0)");
        }
        EditorGUI.EndProperty();
    }
    private static void Draw(ref Rect rect, SerializedProperty parent, string field, string label)
    { EditorGUI.PropertyField(rect, parent.FindPropertyRelative(field), new GUIContent(label)); rect.y += Line; }
}
