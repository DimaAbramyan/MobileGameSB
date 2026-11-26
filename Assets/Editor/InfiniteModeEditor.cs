using System;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(InfiniteModeConfig))]
public sealed class InfiniteModeConfigEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (!((InfiniteModeConfig)target).Validate(out string reason)) EditorGUILayout.HelpBox(reason, MessageType.Warning);
        if (GUILayout.Button("Preview generated level")) InfinitePlanPreview.Open((InfiniteModeConfig)target);
    }
}

[CustomEditor(typeof(InfiniteWaveCatalog))]
public sealed class InfiniteWaveCatalogEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var catalog = (InfiniteWaveCatalog)target;
        if (!catalog.Validate(out string reason)) EditorGUILayout.HelpBox(reason, MessageType.Warning);
        EditorGUILayout.HelpBox("Keep IDs stable. Increment a template version when changing its content; saved incompatible plans are rejected, never rerolled.", MessageType.Info);
        if (GUILayout.Button("Assign missing stable IDs"))
        {
            Undo.RecordObject(catalog, "Assign Infinite template IDs");
            if (string.IsNullOrWhiteSpace(catalog.id)) catalog.id = Guid.NewGuid().ToString("N");
            foreach (var entry in catalog.templates)
                if (entry != null && string.IsNullOrWhiteSpace(entry.id)) entry.id = Guid.NewGuid().ToString("N");
            EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
        }
    }
}

public sealed class InfinitePlanPreview : EditorWindow
{
    private InfiniteModeConfig config;
    private int seed = 53;
    private long level = 1;
    private InfiniteLevelPlan plan;
    private string message;
    private Vector2 scroll;
    [MenuItem("Tools/Infinite/Plan Preview")]
    public static void ShowWindow() => GetWindow<InfinitePlanPreview>("Infinite Plan");
    public static void Open(InfiniteModeConfig value) { var window = GetWindow<InfinitePlanPreview>("Infinite Plan"); window.config = value; }
    private void OnGUI()
    {
        config = (InfiniteModeConfig)EditorGUILayout.ObjectField("Mode configuration", config, typeof(InfiniteModeConfig), false);
        seed = EditorGUILayout.IntField("Run seed", seed);
        level = EditorGUILayout.LongField("Level index (1-based)", level);
        EditorGUILayout.HelpBox("Read-only plan generation. Does not start a run, load player saves or modify wave assets.", MessageType.Info);
        if (GUILayout.Button("Generate and verify repeatability"))
        {
            try
            {
                if (config == null || !config.Validate(out message)) throw new InvalidOperationException(message ?? "Assign configuration.");
                var generator = new TemplateInfiniteLevelGenerator();
                plan = generator.Generate(seed, level, config.difficulty.Snapshot(), config.catalog);
                var again = generator.Generate(seed, level, config.difficulty.Snapshot(), config.catalog);
                message = JsonUtility.ToJson(plan) == JsonUtility.ToJson(again) ? "Identical plan reproduced." : "ERROR: plans differ.";
            }
            catch (Exception error) { plan = null; message = error.Message; }
        }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        if (plan == null) return;
        EditorGUILayout.LabelField($"Level seed: {plan.levelSeed}; generator v{plan.generatorVersion}; threat {plan.threatBudget}");
        scroll = EditorGUILayout.BeginScrollView(scroll);
        for (int i = 0; i < plan.waves.Count; i++)
        {
            var wave = plan.waves[i]; var template = config.catalog.Find(wave.templateId);
            string name = template != null && template.prefab != null ? template.prefab.name : "Unavailable";
            EditorGUILayout.LabelField($"Wave {i + 1}: {name}", $"seed {wave.seed}");
            EditorGUILayout.SelectableLabel(wave.templateId, GUILayout.Height(18));
            if (GUILayout.Button("Select source in existing Wave tools") && template?.prefab != null)
            { Selection.activeObject = template.prefab; EditorGUIUtility.PingObject(template.prefab); }
        }
        EditorGUILayout.EndScrollView();
    }
}
