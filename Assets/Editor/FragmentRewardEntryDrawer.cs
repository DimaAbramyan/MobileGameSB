using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(FragmentRewardEntry))]
public sealed class FragmentRewardEntryDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => EditorGUIUtility.singleLineHeight * 5 + 10;
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        float h = EditorGUIUtility.singleLineHeight;
        var row = new Rect(position.x, position.y, position.width, h);
        EditorGUI.LabelField(row, label, EditorStyles.boldLabel); row.y += h + 2;
        EditorGUI.PropertyField(row, property.FindPropertyRelative("selectionMode")); row.y += h + 2;
        EditorGUI.PropertyField(row, property.FindPropertyRelative("rarity")); row.y += h + 2;
        EditorGUI.PropertyField(row, property.FindPropertyRelative("amount")); row.y += h + 2;
        if (property.FindPropertyRelative("selectionMode").intValue == (int)FragmentSelectionMode.Wishlist)
            EditorGUI.PropertyField(row, property.FindPropertyRelative("wishlistFallback"));
        EditorGUI.EndProperty();
    }
}
