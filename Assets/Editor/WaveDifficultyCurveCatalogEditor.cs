using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WaveDifficultyCurveCatalog))]
public sealed class WaveDifficultyCurveCatalogEditor : Editor
{
    private int baseBudget = 20;
    private int waveCount = 7;
    private int seed;
    private float budgetMultiplier = 1f;
    private float normalMultiplier = 1f, hardMultiplier = 1.4f;
    private InfiniteMapConfig map;
    private bool hard, compare = true, showModifiers;
    private readonly List<InfiniteSectorModifier> modifiers = new();
    private WaveBudgetGenerator.Result result, otherDifficulty, unmodified;
    private InfiniteSectorGenerationParameters parameters;
    private string previewError;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script", "budgetSpread");

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Wave Budget Preview", EditorStyles.boldLabel);
        baseBudget = Mathf.Max(0, EditorGUILayout.IntField("Base Budget", baseBudget));
        waveCount = Mathf.Max(1, EditorGUILayout.IntField("Wave Count", waveCount));
        seed = EditorGUILayout.IntField("Seed", seed);
        map = (InfiniteMapConfig)EditorGUILayout.ObjectField("Optional Sector Configuration", map, typeof(InfiniteMapConfig), false);
        var mode = map != null ? map.infiniteMode : null;
        using (new EditorGUI.DisabledScope(mode != null))
        {
            budgetMultiplier = EditorGUILayout.FloatField("Sector Budget Multiplier", mode != null ? mode.budgetMultiplier : budgetMultiplier);
            normalMultiplier = EditorGUILayout.FloatField("Normal Battle Multiplier", mode != null ? mode.normalBattleBudgetMultiplier : normalMultiplier);
            hardMultiplier = EditorGUILayout.FloatField("Hard Battle Multiplier", mode != null ? mode.hardBattleBudgetMultiplier : hardMultiplier);
        }
        hard = EditorGUILayout.ToggleLeft("Hard Battle", hard);
        compare = EditorGUILayout.ToggleLeft("Compare Both Difficulties (same seed)", compare);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("budgetSpread"));
        showModifiers = EditorGUILayout.Foldout(showModifiers, "Test Sector Modifiers", true);
        if (showModifiers) InfiniteSectorModifierPreview.DrawInputs(modifiers);
        if (EditorGUI.EndChangeCheck()) { result = null; parameters = null; previewError = null; }
        serializedObject.ApplyModifiedProperties();

        if (GUILayout.Button("Generate Preview"))
        {
            try
            {
                var catalog = (WaveDifficultyCurveCatalog)target;
                float spread = mode != null ? mode.budgetSpread : catalog.BudgetSpread;
                parameters = InfiniteSectorGenerationParameters.Resolve(map, mode?.eventCatalog, budgetMultiplier, spread, modifiers);
                float selectedMultiplier = hard ? hardMultiplier : normalMultiplier;
                result = WaveBudgetGenerator.GenerateForBattle(catalog, baseBudget, waveCount, seed,
                    parameters.budgetMultiplier, selectedMultiplier, parameters.budgetSpread);
                otherDifficulty = compare ? WaveBudgetGenerator.GenerateForBattle(catalog, baseBudget, waveCount, seed,
                    parameters.budgetMultiplier, hard ? normalMultiplier : hardMultiplier, parameters.budgetSpread) : null;
                unmodified = modifiers.Count > 0 ? WaveBudgetGenerator.GenerateForBattle(catalog, baseBudget, waveCount, seed,
                    budgetMultiplier, selectedMultiplier, spread) : null;
                previewError = null;
            }
            catch (ArgumentException error) { result = null; previewError = error.Message; }
        }
        if (previewError != null) EditorGUILayout.HelpBox(previewError, MessageType.Error);
        if (parameters != null) InfiniteSectorModifierPreview.DrawParameters(parameters);
        if (result == null) return;
        if (!result.IsValid)
        {
            EditorGUILayout.HelpBox(result.Error, MessageType.Error);
            return;
        }

        EditorGUILayout.LabelField("Selected Curve", $"{result.Curve.DisplayName} ({result.Curve.Id})");
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.CurveField("Curve", result.Curve.Curve);
        EditorGUILayout.LabelField("Amplitude", result.Amplitude.ToString("G6"));
        EditorGUILayout.LabelField("Battle Multiplier", (hard ? hardMultiplier : normalMultiplier).ToString("G6"));
        if (otherDifficulty?.IsValid == false) EditorGUILayout.HelpBox(otherDifficulty.Error, MessageType.Warning);
        if (unmodified?.IsValid == false) EditorGUILayout.HelpBox(unmodified.Error, MessageType.Warning);
        for (int i = 0; i < result.Budgets.Count; i++)
        {
            EditorGUILayout.LabelField($"Wave {i + 1}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Curve Budget", result.CurveBudgets[i].ToString("G9"));
            EditorGUILayout.LabelField("Before Spread", result.BudgetsBeforeSpread[i].ToString("G9"));
            EditorGUILayout.LabelField("Random Deviation", result.Deviations[i].ToString("+0.######;-0.######;0"));
            EditorGUILayout.LabelField("Final Budget", result.Budgets[i].ToString());
            if (otherDifficulty?.IsValid == true)
                EditorGUILayout.LabelField(hard ? "Normal Battle Final" : "Hard Battle Final", otherDifficulty.Budgets[i].ToString());
            if (unmodified?.IsValid == true)
                EditorGUILayout.LabelField("Final Without Sector Modifiers", unmodified.Budgets[i].ToString());
        }
    }
}

internal static class InfiniteSectorModifierPreview
{
    internal static void DrawInputs(List<InfiniteSectorModifier> modifiers)
    {
        for (int i = 0; i < modifiers.Count; i++)
        {
            var modifier = modifiers[i];
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                modifier.parameter = (InfiniteSectorParameter)EditorGUILayout.EnumPopup("Parameter", modifier.parameter);
                switch (modifier.parameter)
                {
                    case InfiniteSectorParameter.NodeWeight:
                        modifier.nodeType = (InfiniteMapNodeType)EditorGUILayout.EnumPopup("Node Type", modifier.nodeType);
                        break;
                    case InfiniteSectorParameter.EventWeight:
                    case InfiniteSectorParameter.AnomalyWeight:
                    case InfiniteSectorParameter.AnomalyPresetWeight:
                        modifier.contentId = EditorGUILayout.TextField("Stable ID", modifier.contentId ?? "");
                        break;
                }
                modifier.value = EditorGUILayout.FloatField(modifier.parameter == InfiniteSectorParameter.BudgetSpread ? "Add" : "Multiply By", modifier.value);
                modifiers[i] = modifier;
                if (GUILayout.Button("Remove Modifier")) { modifiers.RemoveAt(i--); GUI.changed = true; }
            }
        }
        if (modifiers.Count < InfiniteSectorGenerationParameters.MaximumModifiers && GUILayout.Button("Add Test Modifier"))
        { modifiers.Add(new InfiniteSectorModifier { value = 1f }); GUI.changed = true; }
    }

    internal static void DrawParameters(InfiniteSectorGenerationParameters parameters)
    {
        if (parameters == null) return;
        EditorGUILayout.LabelField("Sector Budget Multiplier", $"{parameters.originalBudgetMultiplier:G6} → {parameters.budgetMultiplier:G6}");
        EditorGUILayout.LabelField("Budget Spread", $"{parameters.originalBudgetSpread:G6} → {parameters.budgetSpread:G6}");
        var originalTotals = new double[4];
        var effectiveTotals = new double[4];
        foreach (var weight in parameters.weights)
        {
            int group = Group(weight.parameter);
            originalTotals[group] += weight.original;
            effectiveTotals[group] += weight.effective;
        }
        foreach (var weight in parameters.weights)
        {
            int group = Group(weight.parameter);
            string id = weight.parameter == InfiniteSectorParameter.NodeWeight ? weight.nodeType.ToString() : weight.id;
            string original = Probability(weight.original, originalTotals[group]);
            string effective = Probability(weight.effective, effectiveTotals[group]);
            EditorGUILayout.LabelField($"{weight.parameter} · {id}",
                $"{weight.original:G6} → {weight.effective:G6} · {original} → {effective}");
        }
        foreach (string message in parameters.diagnostics) EditorGUILayout.HelpBox(message, MessageType.Warning);
    }

    private static int Group(InfiniteSectorParameter parameter) => parameter == InfiniteSectorParameter.AnomalyPresetWeight ? 2 : (int)parameter;
    private static string Probability(double weight, double total) => total > 0 ? (weight / total).ToString("P2") : "—";
}
