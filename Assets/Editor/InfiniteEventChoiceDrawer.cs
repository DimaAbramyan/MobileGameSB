using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

[CustomPropertyDrawer(typeof(InfiniteEventChoice))]
public sealed class InfiniteEventChoiceDrawer : PropertyDrawer
{
    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        var foldout = new Foldout { text = property.displayName, value = false };
        var consequences = property.FindPropertyRelative("consequences");
        foldout.Add(new PropertyField(property.FindPropertyRelative("label")));
        foldout.Add(new PropertyField(property.FindPropertyRelative("nextStageId")));
        foldout.Add(new PropertyField(consequences));
        var serialized = property.serializedObject;
        string path = consequences.propertyPath;
        foldout.Add(new Button(() => ShowConsequenceMenu(serialized, path)) { text = "Add consequence" });
        return foldout;
    }

    private static void ShowConsequenceMenu(SerializedObject serialized, string path)
    {
        var menu = new GenericMenu();
        foreach (var type in TypeCache.GetTypesDerivedFrom<InfiniteEventConsequence>())
        {
            if (type.IsAbstract || !type.IsDefined(typeof(SerializableAttribute), false)) continue;
            string name = ObjectNames.NicifyVariableName(type.Name.Replace("InfiniteEvent", ""));
            menu.AddItem(new UnityEngine.GUIContent(name), false, () =>
            {
                serialized.Update();
                var list = serialized.FindProperty(path);
                int index = list.arraySize;
                list.arraySize++;
                list.GetArrayElementAtIndex(index).managedReferenceValue = Activator.CreateInstance(type);
                serialized.ApplyModifiedProperties();
            });
        }
        menu.ShowAsContext();
    }
}
