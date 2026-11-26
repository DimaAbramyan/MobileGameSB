using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Editor-session presentation state; never writes foldouts into wave settings.</summary>
internal static class WaveInspectorSections
{
    internal static float Line => EditorGUIUtility.singleLineHeight + 2f;

    private static SerializedProperty displayContext;
    private static SerializedObject StateOwner(SerializedObject owner) => displayContext != null ? displayContext.serializedObject : owner;
    internal static bool UsesDirectedState(SerializedObject owner) => StateOwner(owner).targetObject is DirectedWaveAttackBehaviour;
    private static bool IsDirected(SerializedObject owner) => UsesDirectedState(owner);
    internal readonly struct DisplayStateScope : IDisposable
    {
        private readonly SerializedProperty previous;
        internal DisplayStateScope(SerializedProperty source, SerializedProperty display)
        {
            previous = displayContext;
            if (displayContext == null && source.serializedObject.targetObject is DirectedWaveAttackBehaviour) displayContext = source;
            if (displayContext == null || display.serializedObject.targetObject == displayContext.serializedObject.targetObject) return;
            string root = StateRoot(displayContext.serializedObject);
            int epoch = SessionState.GetInt(root + "Epoch", 0);
            string applied = root + "Buffer." + display.serializedObject.targetObject.GetInstanceID();
            if (SessionState.GetInt(applied, -1) == epoch) return;
            // A preset buffer is only visited when created or after a bulk action.
            // Ordinary height/draw calls retain its independent isExpanded state.
            bool expanded = SessionState.GetBool(root + "All", false);
            using var property = display.serializedObject.GetIterator();
            while (property.Next(true)) if (property.hasVisibleChildren) property.isExpanded = expanded;
            SessionState.SetInt(applied, epoch);
        }
        public void Dispose() => displayContext = previous;
    }
    private static string StateRoot(SerializedObject owner) => "DirectedAttackFoldouts.V1." + owner.targetObject.GetInstanceID() + ".";
    private static string StateKey(SerializedObject owner, string id)
    {
        if (!IsDirected(owner)) return Key(owner, id);
        var stateOwner = StateOwner(owner);
        if (owner.targetObject != stateOwner.targetObject) id = "Display:" + displayContext.propertyPath + ":" + id;
        string root = StateRoot(stateOwner);
        return root + SessionState.GetInt(root + "Epoch", 0) + "." + id;
    }
    internal static bool ReadState(SerializedObject owner, string id, bool fallback = true)
        => SessionState.GetBool(StateKey(owner, id), IsDirected(owner)
            ? SessionState.GetBool(StateRoot(StateOwner(owner)) + "All", false) : fallback);
    internal static void WriteState(SerializedObject owner, string id, bool expanded)
        => SessionState.SetBool(StateKey(owner, id), expanded);

    // Only called on editor lifecycle transitions or explicit bulk actions. Never
    // enumerate the serialized graph from Layout/Repaint to maintain UI state.
    internal static void RestoreProperties(SerializedObject owner)
    {
        if (owner.targetObject == null || !IsDirected(owner)) return;
        using var property = owner.GetIterator();
        while (property.Next(true))
            if (property.hasVisibleChildren)
                property.isExpanded = ReadState(owner, "Property:" + property.propertyPath);
    }
    internal static void RememberProperties(SerializedObject owner)
    {
        if (owner.targetObject == null || !IsDirected(owner)) return;
        using var property = owner.GetIterator();
        while (property.Next(true))
            if (property.hasVisibleChildren)
                WriteState(owner, "Property:" + property.propertyPath, property.isExpanded);
    }
    internal static void SetAll(SerializedObject owner, bool expanded)
    {
        if (!IsDirected(owner)) return;
        string root = StateRoot(owner);
        // A new epoch invalidates individual overrides, even for currently hidden
        // groups, conditional sections and nested patterns not yet drawn.
        SessionState.SetInt(root + "Epoch", SessionState.GetInt(root + "Epoch", 0) + 1);
        SessionState.SetBool(root + "All", expanded);
        using var property = owner.GetIterator();
        while (property.Next(true))
            if (property.hasVisibleChildren) property.isExpanded = expanded;
    }

    private static string Key(SerializedProperty owner, string title) =>
        StateKey(owner.serializedObject, owner.propertyPath + "." + title);

    private static string Key(SerializedObject owner, string title) =>
        "WaveInspector.Sections." + owner.targetObject.GetInstanceID() + "." + title;

    private static void Remember(string key, bool expanded, bool previous)
    {
        if (expanded == previous) return;
        SessionState.SetBool(key, expanded);
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    internal static bool Expanded(SerializedProperty owner, string title, bool defaultExpanded = true) =>
        ReadState(owner.serializedObject, owner.propertyPath + "." + title, defaultExpanded && !title.StartsWith("Advanced", StringComparison.Ordinal));

    internal static bool Header(ref Rect rect, SerializedProperty owner, string title, GUIContent label = null, bool defaultExpanded = true)
    {
        rect.height = EditorGUIUtility.singleLineHeight;
        bool changed = GUI.changed;
        bool enabled = GUI.enabled;
        GUI.enabled = true; // Linked presets remain inspectable while their values are read-only.
        string key = Key(owner, title);
        bool previous = ReadState(owner.serializedObject, owner.propertyPath + "." + title, defaultExpanded && !title.StartsWith("Advanced", StringComparison.Ordinal));
        bool expanded = EditorGUI.Foldout(rect, previous, label ?? new GUIContent(title), true, EditorStyles.foldoutHeader);
        GUI.enabled = enabled;
        Remember(key, expanded, previous);
        GUI.changed = changed;
        rect.y += Line;
        return expanded;
    }

    // A #title starts a section. The same stream determines both height and drawing,
    // including conditional fields in linked presets and nested child patterns.
    private static readonly Unity.Profiling.ProfilerMarker ProfileHeight = new("WaveEditor.Inspector.SectionHeight");
    internal static float Height(SerializedProperty owner, IEnumerable<string> fields, Func<string, float> fieldHeight)
    {
        using var profileScope = ProfileHeight.Auto();
        float height = 0f;
        bool expanded = true;
        foreach (string field in fields)
        {
            if (field[0] == '#')
            {
                height += Line;
                expanded = Expanded(owner, field.Substring(1));
            }
            else if (expanded) height += fieldHeight(field) + 2f;
        }
        return height;
    }

    private static readonly Unity.Profiling.ProfilerMarker ProfileDraw = new("WaveEditor.Inspector.SectionDraw");
    internal static void Draw(ref Rect rect, SerializedProperty owner, IEnumerable<string> fields,
        Func<string, float> fieldHeight, Action<Rect, string> drawField)
    {
        using var profileScope = ProfileDraw.Auto();
        bool expanded = true, indented = false;
        int indent = EditorGUI.indentLevel;
        try
        {
            foreach (string field in fields)
            {
                if (field[0] == '#')
                {
                    EditorGUI.indentLevel = indent;
                    expanded = Header(ref rect, owner, field.Substring(1));
                    indented = true;
                }
                else if (expanded)
                {
                    EditorGUI.indentLevel = indent + (indented ? 1 : 0);
                    rect.height = fieldHeight(field);
                    drawField(rect, field);
                    rect.y += rect.height + 2f;
                }
            }
        }
        finally { EditorGUI.indentLevel = indent; }
    }

    internal static bool BeginHeaderGroup(SerializedObject owner, string id, string title, bool defaultExpanded = true)
    {
        bool changed = GUI.changed;
        bool previous = ReadState(owner, id, defaultExpanded);
        bool expanded = EditorGUILayout.BeginFoldoutHeaderGroup(previous, title);
        Remember(StateKey(owner, id), expanded, previous);
        GUI.changed = changed;
        return expanded;
    }

    internal static bool LayoutHeader(SerializedObject owner, string id, string title, bool defaultExpanded = true)
    {
        bool changed = GUI.changed;
        bool enabled = GUI.enabled;
        GUI.enabled = true;
        bool previous = ReadState(owner, id, defaultExpanded);
        bool expanded = EditorGUILayout.Foldout(previous, title, true, EditorStyles.foldoutHeader);
        GUI.enabled = enabled;
        Remember(StateKey(owner, id), expanded, previous);
        GUI.changed = changed;
        return expanded;
    }

    internal readonly struct Scope : IDisposable
    {
        private readonly int indent;
        internal bool IsExpanded { get; }

        internal Scope(SerializedObject owner, string id, string title, bool defaultExpanded = true)
        {
            indent = EditorGUI.indentLevel;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            IsExpanded = LayoutHeader(owner, id, title, defaultExpanded);
            if (IsExpanded) EditorGUI.indentLevel++;
        }

        public void Dispose()
        {
            EditorGUI.indentLevel = indent;
            EditorGUILayout.EndVertical();
        }
    }
}
