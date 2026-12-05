using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WaveCompositionBlueprintCatalog))]
public sealed class WaveCompositionBlueprintCatalogEditor : Editor
{
    private int budget = 20;
    private int seed;
    private readonly WaveCompositionBlueprint[] history = new WaveCompositionBlueprint[3];
    private WaveCompositionBlueprintCatalog.Result result;
    private bool showPlacements;

    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector()) result = null;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Selection Preview", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        budget = Mathf.Max(0, EditorGUILayout.IntField("Budget", budget));
        seed = EditorGUILayout.IntField("Seed", seed);
        for (int i = 0; i < history.Length; i++)
            history[i] = (WaveCompositionBlueprint)EditorGUILayout.ObjectField(
                i == 0 ? "Previous Wave" : $"{i + 1} Waves Ago", history[i], typeof(WaveCompositionBlueprint), false);
        if (EditorGUI.EndChangeCheck()) result = null;

        if (GUILayout.Button("Generate Preview"))
            result = ((WaveCompositionBlueprintCatalog)target).Generate(budget, seed, history);
        if (result == null) return;

        EditorGUILayout.LabelField("Matching Blueprints", EditorStyles.boldLabel);
        foreach (var candidate in result.Candidates)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField(candidate.Blueprint, typeof(WaveCompositionBlueprint), false);
                EditorGUILayout.LabelField("Base Weight", candidate.BaseWeight.ToString("G6"));
                EditorGUILayout.LabelField("Final Weight", candidate.Weight.ToString("G6"));
                EditorGUILayout.LabelField("Initial Probability", candidate.InitialProbability.ToString("P2"));
                if (candidate.Attempt > 0)
                    EditorGUILayout.LabelField("Selection Attempt", candidate.Attempt.ToString());
                if (candidate.Failure != null)
                    EditorGUILayout.HelpBox(candidate.Failure, MessageType.Warning);
            }
        }

        if (!result.IsValid)
        {
            EditorGUILayout.HelpBox(result.Error, MessageType.Error);
            return;
        }

        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField("Selected Blueprint", result.Blueprint, typeof(WaveCompositionBlueprint), false);
        var plan = result.Plan;
        EditorGUILayout.HelpBox(
            $"Generated {plan.placements.Count} placements. Spent {plan.spentBudget}/{plan.allocatedBudget} " +
            $"(minimum {plan.minimumSpent}, {plan.BudgetUtilization:P1}). " +
            $"{plan.generationAttempts} generation attempts, plan seed {plan.seed}.", MessageType.Info);
        foreach (var warning in plan.warnings)
            EditorGUILayout.HelpBox(warning, MessageType.Warning);
        showPlacements = EditorGUILayout.Foldout(showPlacements, "Placements", true);
        if (showPlacements)
        {
            foreach (var placement in plan.placements)
                EditorGUILayout.LabelField(placement.sourceDisplayName,
                    $"Grid {placement.anchor} · {placement.startTime:G4} s · Cost {placement.budgetCost}");
        }
    }
}
