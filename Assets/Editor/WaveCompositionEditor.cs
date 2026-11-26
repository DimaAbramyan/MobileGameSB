using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WaveComposition))]
public sealed class WaveCompositionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var composition = (WaveComposition)target;
        EditorGUILayout.HelpBox("Slot delays use the normal Wave schedule. Only Translation is applied. World/Border/Player attack origins keep their authored meaning.", MessageType.Info);
        if (composition.Layout == null) EditorGUILayout.HelpBox("Assign a composition layout.", MessageType.Warning);
        else if (!composition.Layout.TryValidate(out string error)) EditorGUILayout.HelpBox(error, MessageType.Error);
        else EditorGUILayout.HelpBox("Layout is compatible. Edit slots on the layout asset.", MessageType.Info);
        if (GUILayout.Button("Open Wave Preview Player")) WavePreviewPlayerWindow.Open(composition.GetComponent<Wave>());
    }
}
