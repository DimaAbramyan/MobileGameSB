using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SubwaveCatalogRegression
{
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static void Set(Object target, string field, Action<SerializedProperty> change)
    { var so = new SerializedObject(target); change(so.FindProperty(field)); so.ApplyModifiedPropertiesWithoutUndo(); }
    sealed class Fixture : IDisposable
    {
        public readonly SubwaveCatalog catalog = ScriptableObject.CreateInstance<SubwaveCatalog>();
        public readonly List<SubwaveDefinition> definitions = new();
        public WaveCompositionBlueprint b;
        public Fixture()
        {
            for (int i = 0; i < 3; i++)
            {
                var d = SubwaveCatalogDemoAssets.Definition(WaveBlueprintDemoAssets.Source(i), "Source " + i, "test-" + i,
                    SubwaveSizeCategory.Small, SubwaveCatalogDemoAssets.Rectangle(0, 0, 4, 4), new Vector2(2, 2));
                definitions.Add(d); catalog.Add(d);
            }
            b = SubwaveCatalogDemoAssets.Manual(catalog);
        }
        public void Auto(int width = 8, int height = 4)
        {
            Object.DestroyImmediate(b); b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(SubwaveCatalogDemoAssets.Field); b.UseCatalog(catalog);
            var g = b.AddGroup("test"); g.id = "auto"; g.settings.minSubwaves = g.settings.maxSubwaves = 2; g.settings.allowPartial = false;
            WaveBlueprintDemoAssets.PaintRect(b, 0, 14, width, height, WaveBlueprintCellType.Linked, g.id);
        }
        public WaveBlueprintPlan Plan(int seed = 42) => WaveBlueprintGenerator.Generate(b, seed);
        public void Dispose() { Object.DestroyImmediate(b); Object.DestroyImmediate(catalog); foreach (var d in definitions) Object.DestroyImmediate(d); }
    }
    static void Executable(WaveBlueprintPlan plan)
    { Check(plan.IsValid, string.Join("\n", plan.errors)); var errors = WaveBlueprintBinding.Validate(plan, true); Check(errors.Count == 0, string.Join("\n", errors)); }

    public static void ContentRepetition()
    {
        using var f = new Fixture();
        var usage = new WaveContentRepetition(.5f, .25f);
        f.definitions[0].SetGeometry(new[] { Vector2Int.zero, Vector2Int.up, Vector2Int.right }, new Vector2(.5f, .5f));
        f.definitions[1].SetGeometry(new[] { new Vector2Int(3, 5), new Vector2Int(3, 6), new Vector2Int(2, 5) }, new Vector2(3.5f, 5.5f));
        string mask = usage.MaskId(f.definitions[0]);
        Check(mask == usage.MaskId(f.definitions[1]) && mask != usage.MaskId(f.definitions[2]), "Mask identity depends on transform or subwave");
        for (int i = 1; i <= 3; i++)
        {
            var wave = new WaveBlueprintPlan();
            wave.placements.Add(new WaveBlueprintPlacement { sourceContentId = "test-0", maskId = mask });
            usage.Record(wave);
            usage.Record(wave);
            Check(usage.SubwaveUses("test-0") == i && usage.SubwaveUses("test-1") == 0 && usage.MaskUses(mask) == i
                && WaveContentRepetition.EffectiveWeight(1, usage.SubwaveMultiplier, i) == Math.Pow(.5, i)
                && WaveContentRepetition.EffectiveWeight(1, usage.MaskMultiplier, i) == Math.Pow(.25, i),
                "Usage was counted twice, mixed, or weighted incorrectly");
        }
        var failed = new WaveBlueprintPlan();
        failed.errors.Add("failed attempt");
        failed.placements.Add(new WaveBlueprintPlacement { sourceContentId = "test-1", maskId = mask });
        usage.Record(failed);
        Check(usage.MaskUses(mask) == 3 && usage.SubwaveUses("test-1") == 0, "A failed attempt affected later waves");

        f.Auto();
        f.b.Groups[0].settings.allowedContentIds.Add("test-2");
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.b, "minimumBudgetUtilization", p => p.floatValue = 0);
        var only = new WaveContentRepetition(float.Epsilon, float.Epsilon);
        var before = WaveBlueprintGenerator.Generate(f.b, 37, 20, only);
        Executable(before);
        only.Record(before);
        var after = WaveBlueprintGenerator.Generate(f.b, 37, 20, only);
        Executable(after);
        Check(after.placements.Count == 2 && after.spentBudget == before.spentBudget
            && JsonUtility.ToJson(after) == JsonUtility.ToJson(WaveBlueprintGenerator.Generate(f.b, 37, 20, only)),
            "The only eligible subwave was lost, or its cost or deterministic plan changed");
        var nextBattle = new WaveContentRepetition();
        Check(nextBattle.SubwaveUses("test-2") == 0 && nextBattle.MaskUses(only.MaskId(f.definitions[2])) == 0,
            "A fresh battle inherited usage");

        f.Auto(4, 4);
        var group = f.b.Groups[0];
        group.settings.minSubwaves = group.settings.maxSubwaves = 1;
        group.settings.allowPartial = true;
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.b, "minimumBudgetUtilization", p => p.floatValue = 0);
        f.definitions[0].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0, 0, 4, 4), new Vector2(2, 2));
        f.definitions[1].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0, 0, 4, 4), new Vector2(2, 2));
        f.definitions[2].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0, 0, 3, 4), new Vector2(1.5f, 2));
        var subwaveOnly = new WaveContentRepetition(float.Epsilon, 1f);
        var maskOnly = new WaveContentRepetition(1f, float.Epsilon);
        var prior = new WaveBlueprintPlan();
        for (int i = 0; i < 10; i++)
            prior.placements.Add(new WaveBlueprintPlacement { sourceContentId = "test-0", maskId = maskOnly.MaskId(f.definitions[0]) });
        subwaveOnly.Record(prior);
        maskOnly.Record(prior);
        for (int seed = 0; seed < 8; seed++)
        {
            var subwaveChoice = WaveBlueprintGenerator.Generate(f.b, seed, 20, subwaveOnly);
            var maskChoice = WaveBlueprintGenerator.Generate(f.b, seed, 20, maskOnly);
            Executable(subwaveChoice);
            Executable(maskChoice);
            Check(subwaveChoice.placements[0].sourceContentId != "test-0"
                && maskChoice.placements[0].sourceContentId == "test-2",
                "The weighted draw ignored one of the independent repetition histories");
        }
    }

    public static void Identity()
    {
        using var f = new Fixture(); string id = f.definitions[0].ContentId;
        Set(f.definitions[0], "displayName", p => p.stringValue = "Renamed"); Check(f.definitions[0].ContentId == id, "Rename changed stable identity");
        var clone = Object.Instantiate(f.definitions[0]); try { clone.NewIdentity(); Check(clone.ContentId != id && clone.ContentVersion == 1, "Duplicate identity/version incorrect"); } finally { Object.DestroyImmediate(clone); }
        Set(f.definitions[1], "contentId", p => p.stringValue = id); Check(f.catalog.ValidateIdentity().Count > 0 && !f.Plan().IsValid, "Duplicate ContentId accepted");
    }
    public static void MaskValidation()
    {
        using var f = new Fixture(); var d = f.definitions[0];
        foreach (var mask in new[] { Array.Empty<Vector2Int>(), new[] { Vector2Int.zero, Vector2Int.zero }, new[] { new Vector2Int(int.MinValue, 0) } })
        { d.SetGeometry(mask, new Vector2(.5f, .5f)); Check(d.Validate(false).Count > 0, "Invalid footprint accepted"); }
        d.SetGeometry(new[] { Vector2Int.zero }, new Vector2(float.NaN, 0)); Check(d.Validate(false).Count > 0, "NaN Anchor accepted");
        d.SetGeometry(new[] { Vector2Int.zero }, new Vector2(2, 2)); Check(d.Validate(false).Count > 0, "Outside Anchor accepted");
    }
    public static void ConnectedShapes()
    {
        using var f = new Fixture(); var d = f.definitions[0];
        d.SetGeometry(new[] { Vector2Int.zero, Vector2Int.one }, new Vector2(.5f, .5f)); Check(d.Validate(false).Count > 0, "Diagonal considered four-connected");
        foreach (var mask in new[] {
            new[] { new Vector2Int(-1,0), Vector2Int.zero, Vector2Int.up },
            new[] { Vector2Int.left, Vector2Int.zero, Vector2Int.right, Vector2Int.down } })
        { d.SetGeometry(mask, new Vector2(.5f, .5f)); Check(d.Validate(false).Count == 0, "Valid negative L/T rejected"); }
    }
    public static void Compatibility()
    {
        using var f = new Fixture(); var source = Object.Instantiate(f.definitions[0].SourcePrefab);
        try
        {
            source.SetActive(false);
            var formation = source.GetComponent<DirectedEnemySubWave>().Formation;
            formation.GetType().GetField("formationCoordinateSpace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .SetValue(formation, DirectedWaveCoordinateSpace.World);
            Set(f.definitions[0], "sourcePrefab", p => p.objectReferenceValue = source);
            Check(f.definitions[0].Validate().Count > 0, "Absolute World source accepted");
            var plan = f.Plan(); Executable(plan); Check(plan.warnings.Count > 0, "Excluded source has no diagnostic");
            foreach (var p in plan.placements) Check(p.sourceContentId != f.definitions[0].ContentId, "Incompatible source selected");
        }
        finally { Object.DestroyImmediate(source); }
    }
    public static void StaticSafety()
    {
        using var f = new Fixture(); f.definitions[0].SetGeometry(new[] { Vector2Int.zero }, new Vector2(.5f, .5f));
        Check(!WaveBlueprintGenerator.CatalogBoundsFit(f.definitions[0], f.b.Field), "Sprite overflow not caught");
        var sub = f.b.Groups[0].subgroups[0];
        sub.selectionMode = SubwaveSelectionMode.FixedSource;
        sub.fixedSource = f.definitions[0];
        var plan = f.Plan();
        Executable(plan);
        var placement = plan.placements.Find(p => p.subgroupId == sub.id);
        Check(placement != null && placement.cells.Length == 1, "Overflow changed the authored footprint or blocked placement");
        var warnings = new List<string>();
        Check(WaveBlueprintBinding.Validate(plan, true, warnings).Count == 0
            && warnings.Exists(warning => warning.Contains("formation/sprite bounds")), "Overflow was not reported as advisory");
    }
    public static void ManualAuto()
    {
        using var f = new Fixture(); var p = f.Plan(); Executable(p); Check(p.placements.Count == 3, "Manual AutoSelect missing sources");
        foreach (var slot in p.placements)
        {
            var sub = f.b.Groups[0].subgroups.Find(s => s.id == slot.subgroupId);
            foreach (int cell in slot.cells) Check(sub.cells.Contains(cell), "Footprint left manual slot");
        }
    }
    public static void FixedSource()
    {
        using var f = new Fixture(); var sub = f.b.Groups[0].subgroups[0]; sub.selectionMode = SubwaveSelectionMode.FixedSource; sub.fixedSource = f.definitions[2];
        var plan = f.Plan(); Executable(plan); Check(plan.placements[0].sourceContentId == f.definitions[2].ContentId, "Fixed Source substituted");
        f.definitions[2].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0,0,6,4), new Vector2(3,2));
        f.b.Groups[0].settings.allowPartial = true; Check(!f.Plan().IsValid, "Oversized Fixed Source silently replaced or downgraded to partial warning");
    }
    public static void DisabledAndFilters()
    {
        using var f = new Fixture(); Set(f.definitions[0], "enabledForGeneration", p => p.boolValue = false);
        Set(f.definitions[1], "sizeCategory", p => p.enumValueIndex = (int)SubwaveSizeCategory.Medium);
        var plan = f.Plan(); Executable(plan); foreach (var p in plan.placements) Check(p.sourceContentId == "test-2", "Disabled/size filter ignored");
        f.b.Groups[0].settings.allowedContentIds.Add("test-0"); Check(!f.Plan().IsValid, "Allowed IDs filter ignored");
    }
    public static void LocalSizeFilter()
    {
        using var f = new Fixture(); f.b.Groups[0].subgroups[1].allowedSizes = SubwaveSizeCategories.Large;
        Check(!f.Plan().IsValid, "Local subgroup size filter ignored");
    }

    public static void BudgetReservesRequiredGroupsAndCopies()
    {
        using var f = new Fixture();
        f.Auto(4, 4);
        var optional = f.b.Groups[0];
        optional.settings.minSubwaves = 0;
        optional.settings.maxSubwaves = 1;
        optional.settings.allowedContentIds.Add("test-1");
        var required = f.b.AddGroup("Required");
        required.id = "required";
        required.settings.minSubwaves = required.settings.maxSubwaves = 1;
        required.settings.allowedContentIds.Add("test-0");
        WaveBlueprintDemoAssets.PaintRect(f.b, 6, 14, 4, 4, WaveBlueprintCellType.Linked, required.id);
        var mirror = AddCopy("Mirror", 0, required, new WaveBlueprintOrientation { mirrorX = true });
        AddCopy("Turn", 6, mirror, new WaveBlueprintOrientation { rotation = WaveBlueprintRotation.Degrees90 });
        Set(f.definitions[0], "budgetCost", p => p.intValue = 2);
        Set(f.definitions[1], "budgetCost", p => p.intValue = 2);

        string original = JsonUtility.ToJson(f.Plan());
        Check(JsonUtility.ToJson(WaveBlueprintGenerator.Generate(f.b, 42, 0)) == original, "Disabled mode changed the plan");
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.b, "minBudget", p => p.intValue = 1);
        Set(f.b, "maxBudget", p => p.intValue = 8);
        Check(JsonUtility.ToJson(f.Plan()) == original, "Existing callers without a budget changed behavior");
        Check(!WaveBlueprintGenerator.Generate(f.b, 42, 0).IsValid && !WaveBlueprintGenerator.Generate(f.b, 42, 9).IsValid,
            "Allocated budget range ignored");
        Check(!WaveBlueprintGenerator.Generate(f.b, 42, 5).IsValid, "Unaffordable mandatory chain accepted");
        var plan = WaveBlueprintGenerator.Generate(f.b, 42, 6);
        Executable(plan);
        Check(plan.placements.Count == 3 && plan.spentBudget == 6 && plan.RemainingBudget == 0
            && plan.placements.TrueForAll(p => p.sourceContentId == "test-0" && p.budgetCost == 2), "Required reservation or copy costs are wrong");
        plan = WaveBlueprintGenerator.Generate(f.b, 42, 8);
        Executable(plan);
        Check(plan.placements.Count == 4 && plan.spentBudget == 8, "Optional slot did not use the leftover budget");

        WaveBlueprintGroup AddCopy(string label, int column, WaveBlueprintGroup group, WaveBlueprintOrientation orientation)
        {
            var copy = f.b.AddGroup(label);
            copy.copy = true;
            copy.sourceGroupId = group.id;
            copy.orientation = orientation;
            WaveBlueprintDemoAssets.PaintRect(f.b, column, 9, 4, 4, WaveBlueprintCellType.Linked, copy.id);
            return copy;
        }
    }

    public static void BudgetWeightsAndManualSlots()
    {
        using var f = new Fixture();
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        var group = f.b.Groups[0];
        group.settings.allowPartial = true;
        group.settings.minSubwaves = 2;
        var fixedSlot = group.subgroups[0];
        fixedSlot.selectionMode = SubwaveSelectionMode.FixedSource;
        fixedSlot.fixedSource = f.definitions[0];
        Set(f.definitions[0], "budgetCost", p => p.intValue = 3);
        Set(f.definitions[0], "selectionWeight", p => p.floatValue = 0f);
        Set(f.definitions[2], "selectionWeight", p => p.floatValue = 0f);
        var plan = WaveBlueprintGenerator.Generate(f.b, 42, 4);
        Executable(plan);
        Check(plan.placements.Count == 2 && plan.spentBudget == 4
            && plan.placements.Exists(p => p.subgroupId == fixedSlot.id && p.sourceContentId == "test-0")
            && plan.placements.Exists(p => p.sourceContentId == "test-1"), "Fixed source, optional manual slot or zero weight incorrect");
        Check(!WaveBlueprintGenerator.Generate(f.b, 42, 3).IsValid, "Allow Partial bypassed the mandatory minimum");

        f.Auto(4, 4);
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.b, "minimumBudgetUtilization", p => p.floatValue = 0f);
        var settings = f.b.Groups[0].settings;
        settings.minSubwaves = settings.maxSubwaves = 1;
        Set(f.definitions[0], "selectionWeight", p => p.floatValue = 1f);
        Set(f.definitions[1], "selectionWeight", p => p.floatValue = 8f);
        int preferred = 0;
        for (int seed = 0; seed < 64; seed++)
        {
            var weighted = WaveBlueprintGenerator.Generate(f.b, seed, 10);
            Executable(weighted);
            if (weighted.placements[0].sourceContentId == "test-1") preferred++;
            Check(weighted.placements[0].sourceContentId != "test-2", "Zero weight entered random selection");
            Check(JsonUtility.ToJson(weighted) == JsonUtility.ToJson(WaveBlueprintGenerator.Generate(f.b, seed, 10)),
                "Weighted generation is not deterministic");
        }
        Check(preferred > 46 && preferred < 64, "Relative weights did not affect random selection");
        Set(f.definitions[0], "budgetCost", p => p.intValue = 1);
        Set(f.definitions[0], "selectionWeight", p => p.floatValue = 10000f);
        Set(f.definitions[0], "maxInstancesPerComposition", p => p.intValue = 1);
        var constrained = f.b.AddGroup("Required limited source");
        constrained.settings.minSubwaves = constrained.settings.maxSubwaves = 1;
        constrained.settings.allowedContentIds.Add("test-0");
        WaveBlueprintDemoAssets.PaintRect(f.b, 6, 13, 4, 6, WaveBlueprintCellType.Linked, constrained.id);
        plan = WaveBlueprintGenerator.Generate(f.b, 42, 2);
        Executable(plan);
        Check(plan.processingOrder[0] == f.b.Groups[0].id
            && plan.placements[0].sourceContentId == "test-1" && plan.placements[1].sourceContentId == "test-0",
            "The mandatory search did not backtrack around a later instance limit");
    }

    public static void BudgetUtilizationRetriesAndKeepsBestPreview()
    {
        using var f = new Fixture();
        f.Auto(4, 4);
        var group = f.b.Groups[0];
        group.settings.minSubwaves = group.settings.maxSubwaves = 1;
        Check(Mathf.Approximately(f.b.MinimumBudgetUtilization, .8f) && f.b.MaximumGenerationAttempts == 32,
            "Incorrect default utilization settings");
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.definitions[0], "budgetCost", p => p.intValue = 2);
        Set(f.definitions[1], "budgetCost", p => p.intValue = 6);
        Set(f.definitions[2], "budgetCost", p => p.intValue = 8);

        Set(f.b, "maximumGenerationAttempts", p => p.intValue = 1);
        int seed = -1;
        for (int value = 0; value < 64 && seed < 0; value++)
            if (WaveBlueprintGenerator.Generate(f.b, value, 10).spentBudget < 8) seed = value;
        Check(seed >= 0, "No below-target first attempt in test seeds");
        var first = WaveBlueprintGenerator.Generate(f.b, seed, 10);
        Check(first.isBudgetPreviewFallback && !first.IsValid && first.generationAttempts == 1 && first.minimumSpent == 8,
            "First attempt below minimum was accepted");

        Set(f.b, "maximumGenerationAttempts", p => p.intValue = 32);
        var success = WaveBlueprintGenerator.Generate(f.b, seed, 10);
        Executable(success);
        Check(success.spentBudget == 8 && success.BudgetUtilization == .8d && success.generationAttempts > 1 && success.seed != seed,
            "Deterministic retries did not reach the target");
        Check(JsonUtility.ToJson(success) == JsonUtility.ToJson(WaveBlueprintGenerator.Generate(f.b, seed, 10)),
            "Retry result is nondeterministic");

        Set(f.b, "minimumBudgetUtilization", p => p.floatValue = 1f);
        var fallback = WaveBlueprintGenerator.Generate(f.b, seed, 10);
        Check(!fallback.IsValid && fallback.isBudgetPreviewFallback && fallback.generationAttempts == 32
            && fallback.spentBudget == 8 && fallback.placements.Count == 1 && fallback.minimumSpent == 10,
            "Retry exhaustion did not retain the closest valid result");
        Check(fallback.errors.Exists(e => e.Contains("Minimum budget utilization"))
            && WaveBlueprintBinding.Validate(fallback, true).Count > 0, "Failed preview was accepted for export");
        var layout = fallback.CreatePreviewLayout();
        try { Check(layout.Slots.Count == 1, "Best result is missing from preview"); }
        finally { Object.DestroyImmediate(layout); }

        Set(f.b, "minimumBudgetUtilization", p => p.floatValue = .8f);
        Set(f.b, "maximumGenerationAttempts", p => p.intValue = 4);
        var impossible = WaveBlueprintGenerator.Generate(f.b, seed, 1);
        Check(!impossible.IsValid && !impossible.isBudgetPreviewFallback && impossible.generationAttempts == 4 && impossible.placements.Count == 0,
            "Retry exhaustion bypassed the mandatory minimum");
        group.settings.minSubwaves = 0;
        var empty = WaveBlueprintGenerator.Generate(f.b, seed, 1);
        Check(!empty.IsValid && !empty.isBudgetPreviewFallback && empty.placements.Count == 0,
            "Empty, below-target plan was advertised as playable preview");
        var zero = WaveBlueprintGenerator.Generate(f.b, seed, 0);
        Check(zero.IsValid && zero.minimumSpent == 0 && zero.BudgetUtilization == 1d && zero.generationAttempts == 1,
            "Zero budget does not satisfy a zero spend threshold");
        Set(f.b, "maximumGenerationAttempts", p => p.intValue = 1);
        foreach (var (budget, minimum) in new[] { (10, 8), (11, 9), (25, 20), (40, 32), (65, 52) })
            Check(WaveBlueprintGenerator.Generate(f.b, seed, budget).minimumSpent == minimum, "Minimum spend ceiling was rounded incorrectly");

        Set(f.b, "budgetEnabled", p => p.boolValue = false);
        var disabled = WaveBlueprintGenerator.Generate(f.b, seed, 10);
        Check(disabled.IsValid && disabled.generationAttempts == 0 && disabled.minimumSpent == 0,
            "Disabled budget ran utilization checks");
    }

    public static void BlueprintCatalogWeightsAndFallback()
    {
        using var f = new Fixture();
        f.Auto(4, 4);
        f.b.Groups[0].settings.minSubwaves = f.b.Groups[0].settings.maxSubwaves = 1;
        foreach (var definition in f.definitions)
            Set(definition, "budgetCost", p => p.intValue = 10);
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.b, "minBudget", p => p.intValue = 10);
        Set(f.b, "maxBudget", p => p.intValue = 50);
        Set(f.b, "selectionWeight", p => p.floatValue = 10);
        Set(f.b, "maximumGenerationAttempts", p => p.intValue = 1);
        var other = Object.Instantiate(f.b);
        var invalid = ScriptableObject.CreateInstance<WaveCompositionBlueprint>();
        var catalog = ScriptableObject.CreateInstance<WaveCompositionBlueprintCatalog>();
        try
        {
            Set(catalog, "entries", p =>
            {
                p.arraySize = 5;
                p.GetArrayElementAtIndex(0).objectReferenceValue = f.b;
                p.GetArrayElementAtIndex(1).objectReferenceValue = other;
                p.GetArrayElementAtIndex(2).objectReferenceValue = other;
                p.GetArrayElementAtIndex(3).objectReferenceValue = invalid;
            });
            foreach (var (budget, weight) in new[] { (10, 2), (20, 6), (30, 10), (40, 6), (50, 2) })
            {
                var match = catalog.Generate(budget, 42);
                Check(match.Candidates.Count == 2 && Math.Abs(match.Candidates[0].Weight - weight) < .0001
                    && match.Candidates[0].InitialProbability == .5d, "Incorrect proximity weight or duplicate handling");
            }
            Check(catalog.Generate(9, 42).Candidates.Count == 0, "Outside budget range was accepted");
            Set(other, "minBudget", p => p.intValue = 20);
            Set(other, "maxBudget", p => p.intValue = 20);
            var adjusted = catalog.Generate(20, 42, new[] { f.b, f.b, other });
            Check(Math.Abs(adjusted.Candidates[0].Weight - .6) < .0001
                && Math.Abs(adjusted.Candidates[1].Weight - 7) < .0001, "Incorrect recent-use or single-budget weight");
            Check(Math.Abs(catalog.Generate(20, 42, new[] { null, other }).Candidates[1].Weight - 4) < .0001,
                "History did not count the empty previous wave");
            Check(!adjusted.IsValid && adjusted.Candidates[0].Failure.Contains("Minimum budget utilization")
                && adjusted.Candidates[1].Failure.Contains("Minimum budget utilization"), "Exhaustion lost failure reasons");

            Set(f.b, "selectionWeight", p => p.floatValue = 1000000);
            Set(other, "minimumBudgetUtilization", p => p.floatValue = .5f);
            var success = catalog.Generate(20, 42);
            Check(success.IsValid && success.Blueprint == other && success.Plan.spentBudget == 10
                && success.Candidates[0].Attempt == 1 && success.Candidates[1].Attempt == 2,
                "Failed Blueprint was not replaced with a valid one");
            Check(JsonUtility.ToJson(success.Plan) == JsonUtility.ToJson(catalog.Generate(20, 42).Plan),
                "Catalog fallback is nondeterministic");
            Set(other, "selectionWeight", p => p.floatValue = 0);
            Set(f.b, "budgetEnabled", p => p.boolValue = false);
            Check(catalog.Generate(20, 42).Candidates.Count == 0, "Excluded Blueprint entered selection");
        }
        finally
        {
            Object.DestroyImmediate(catalog);
            Object.DestroyImmediate(invalid);
            Object.DestroyImmediate(other);
        }
    }

    public static void DifficultyCurveBudgets()
    {
        var catalog = ScriptableObject.CreateInstance<WaveDifficultyCurveCatalog>();
        try
        {
            int[] values = { -4, -2, 0, -2, 2, 4, -1 };
            var keys = new Keyframe[values.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe((float)i / (keys.Length - 1), values[i]);
            Set(catalog, "entries", p =>
            {
                p.arraySize = 2;
                var first = p.GetArrayElementAtIndex(0);
                first.FindPropertyRelative("id").stringValue = "example";
                first.FindPropertyRelative("curve").animationCurveValue = new AnimationCurve(keys);
                first.FindPropertyRelative("selectionWeight").floatValue = 1;
                var second = p.GetArrayElementAtIndex(1);
                second.FindPropertyRelative("id").stringValue = "neutral";
                second.FindPropertyRelative("curve").animationCurveValue = AnimationCurve.Linear(0, 0, 1, 0);
                second.FindPropertyRelative("selectionWeight").floatValue = 0;
            });
            Check(catalog.BudgetSpread == 2f, "Incorrect default budget spread");
            Set(catalog, "budgetSpread", p => p.floatValue = 0);
            var result = WaveBudgetGenerator.Generate(catalog, 20, 7, 42);
            Check(result.IsValid && result.Curve.Id == "example" && result.Amplitude == 2, "Incorrect curve or amplitude");
            for (int i = 0; i < values.Length; i++)
                Check(result.Budgets[i] == 20 + 2 * values[i], "Unexpected budget at wave " + (i + 1));
            var single = WaveBudgetGenerator.Generate(catalog, 2, 1, -42);
            Check(single.Amplitude == 1 && single.Budgets[0] == 1, "Single-wave progress, minimum amplitude or floor is wrong");
            Check(!WaveBudgetGenerator.Generate(catalog, 20, 0, 42).IsValid, "Zero waves accepted");
            Check(!WaveBudgetGenerator.Generate(catalog, 20, 7, 42, float.NaN).IsValid, "Nonfinite multiplier accepted");
            Check(!WaveBudgetGenerator.Generate(catalog, 20, 7, 42, -1).IsValid, "Negative multiplier accepted");

            Set(catalog, "budgetSpread", p => p.floatValue = 2);
            var narrow = WaveBudgetGenerator.Generate(catalog, 20, 7, 42);
            Set(catalog, "budgetSpread", p => p.floatValue = 4);
            var wide = WaveBudgetGenerator.Generate(catalog, 20, 7, 42);
            var multiplied = WaveBudgetGenerator.Generate(catalog, 20, 7, 42, 1.5f);
            var repeated = WaveBudgetGenerator.Generate(catalog, 20, 7, 42, 1.5f);
            var different = WaveBudgetGenerator.Generate(catalog, 20, 7, 43, 1.5f);
            Check(multiplied.IsValid && multiplied.Amplitude == result.Amplitude && multiplied.Curve == result.Curve,
                "Budget settings changed the curve or its amplitude");
            var deviations = new HashSet<double>();
            for (int i = 0; i < values.Length; i++)
            {
                double before = 30 + 2 * values[i];
                double deviation = multiplied.Deviations[i];
                Check(result.Deviations[i] == 0 && result.BudgetsBeforeSpread[i] == result.Budgets[i], "Spread 0 introduced noise");
                Check(multiplied.BudgetsBeforeSpread[i] == before, "Multiplier scaled the curve adjustment");
                Check(Math.Abs(narrow.Deviations[i]) <= 1 && Math.Abs(deviation) <= 2
                    && deviation == 2 * narrow.Deviations[i] && deviation == wide.Deviations[i],
                    "Spread did not set the width of the deviation range independently of the multiplier");
                Check(deviation == repeated.Deviations[i] && multiplied.Budgets[i] == repeated.Budgets[i]
                    && multiplied.Budgets[i] == Math.Max(1, Math.Round(before + deviation)),
                    "Budget was not reproducible or was rounded before applying the deviation");
                deviations.Add(deviation);
            }
            Check(deviations.Count > 1 && multiplied.Deviations[0] != different.Deviations[0],
                "Spread did not vary by wave and seed");
            var fractional = WaveBudgetGenerator.Generate(catalog, 20, 7, 42, 1.125f);
            for (int i = 0; i < values.Length; i++)
            {
                double before = 22.5 + 2 * values[i];
                Check(fractional.BudgetsBeforeSpread[i] == before
                    && fractional.Budgets[i] == Math.Round(before + fractional.Deviations[i]),
                    "Fractional budget was rounded before applying spread");
            }

            Set(catalog, "entries", p => p.GetArrayElementAtIndex(1).FindPropertyRelative("selectionWeight").floatValue = 3);
            var winners = new HashSet<string>();
            for (int seed = 0; seed < 32; seed++)
            {
                var a = WaveBudgetGenerator.Generate(catalog, 20, 1, seed);
                var b = WaveBudgetGenerator.Generate(catalog, 20, 1, seed, 2f);
                Check(a.Curve.Id == b.Curve.Id && a.Deviations[0] == b.Deviations[0],
                    "Multiplier changed curve selection or random deviation");
                winners.Add(a.Curve.Id);
            }
            Check(winners.Count == 2, "A positive-weight curve could not be selected");
            Set(catalog, "entries", p => p.GetArrayElementAtIndex(1).FindPropertyRelative("id").stringValue = "example");
            Check(!WaveBudgetGenerator.Generate(catalog, 20, 7, 42).IsValid, "Duplicate curve ID accepted");
        }
        finally { Object.DestroyImmediate(catalog); }
    }

    public static void BudgetCountsRotatedFreeCopies()
    {
        using var f = new Fixture();
        f.b.RemoveGroup(f.b.Groups[0].id);
        Set(f.b, "budgetEnabled", p => p.boolValue = true);
        Set(f.definitions[0], "budgetCost", p => p.intValue = 2);
        f.b.FreeSettings.allowedContentIds.Add("test-0");
        f.b.FreeSettings.minSubwaves = f.b.FreeSettings.maxSubwaves = 1;
        int width = f.b.Field.Columns;
        for (int y = 0; y < 4; y++)
        for (int x = 0; x < 4; x++)
        {
            int source = (8 + y) * width + x;
            int target = (8 + x) * width + 9 - y;
            f.b.SetCell(source, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.X);
            f.b.SetCell(target, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.Y);
            f.b.SetFreeCopy(target, true, source, new WaveBlueprintOrientation { rotation = WaveBlueprintRotation.Degrees90 });
        }
        Check(!WaveBlueprintGenerator.Generate(f.b, 42, 3).IsValid, "Free copy cost was not reserved");
        var plan = WaveBlueprintGenerator.Generate(f.b, 42, 5);
        Executable(plan);
        Check(plan.placements.Count == 2 && plan.spentBudget == 4 && plan.RemainingBudget == 1,
            "Rotated Free copy charged incorrectly or unused budget rejected");
    }
    public static void RolesFilterAutomaticAndFree()
    {
        using var f = new Fixture();
        f.Auto();
        Set(f.definitions[0], "roles", p => p.intValue = (int)(SubwaveRole.Pressure | SubwaveRole.AreaDenial));
        Set(f.definitions[1], "roles", p => p.intValue = (int)SubwaveRole.Popcorn);
        var linked = f.b.Groups[0].settings;
        linked.allowedRoles = SubwaveRole.DirectChallenge | SubwaveRole.AreaDenial;
        WaveBlueprintDemoAssets.PaintRect(f.b, 0, 8, 4, 4, WaveBlueprintCellType.Free);
        WaveBlueprintDemoAssets.PaintRect(f.b, 6, 8, 4, 4, WaveBlueprintCellType.Free);
        f.b.FreeSettings.allowedRoles = SubwaveRole.Pressure;
        var region = f.b.FreeRegions()[1];
        var regionId = WaveBlueprintGeometry.RegionId(region);
        var item = new WaveBlueprintFreeOverride { regionId = regionId, exactCells = new List<int>(region) };
        item.settings.allowedRoles = SubwaveRole.Popcorn;
        f.b.FreeOverrides.Add(item);

        var plan = f.Plan();
        Executable(plan);
        Check(plan.placements.Count == 4, "Role filters prevented valid automatic or free placements");
        foreach (var placement in plan.placements)
            Check(placement.sourceContentId == (placement.groupId == regionId ? "test-1" : "test-0"),
                "Automatic/free role filter or override ignored");

        linked.allowedContentIds.Add("test-2");
        Check(!f.Plan().IsValid, "An allowed Content ID bypassed the role filter for an untagged definition");
        linked.allowedRoles = SubwaveRole.None;
        plan = f.Plan();
        Executable(plan);
        Check(plan.placements[0].sourceContentId == "test-2", "Disabled role filter excluded untagged content");
        Set(f.definitions[2], "maxInstancesPerComposition", p => p.intValue = 1);
        Check(!f.Plan().IsValid, "Role filtering bypassed the instance limit");
    }

    public static void RolesFilterManualAndFixedSource()
    {
        using var f = new Fixture();
        Set(f.definitions[0], "roles", p => p.intValue = (int)(SubwaveRole.Pressure | SubwaveRole.DirectChallenge));
        Set(f.definitions[1], "roles", p => p.intValue = (int)SubwaveRole.Pressure);
        Set(f.definitions[2], "roles", p => p.intValue = (int)SubwaveRole.DirectChallenge);
        var group = f.b.Groups[0];
        group.settings.allowedRoles = SubwaveRole.Pressure;
        var subgroup = group.subgroups[0];
        subgroup.allowedRoles = SubwaveRole.DirectChallenge;

        var plan = f.Plan();
        Executable(plan);
        var chosen = plan.placements.Find(p => p.subgroupId == subgroup.id);
        Check(chosen != null && chosen.sourceContentId == "test-0", "Manual slot did not enforce both role filters");
        foreach (var placement in plan.placements)
            Check(placement.sourceContentId != "test-2", "A manual slot bypassed its parent role filter");

        subgroup.selectionMode = SubwaveSelectionMode.FixedSource;
        subgroup.fixedSource = f.definitions[1];
        group.settings.allowPartial = true;
        plan = f.Plan();
        Check(!plan.IsValid && plan.errors.Exists(error => error.Contains("Fixed Source is never substituted")),
            "A fixed source with a mismatched role was accepted or substituted");
        subgroup.fixedSource = f.definitions[0];
        Executable(f.Plan());
    }
    public static void AutomaticRealPacking()
    {
        using var f = new Fixture(); f.Auto(); var plan = f.Plan(); Executable(plan); Check(plan.placements.Count == 2, "Real packing failed");
        foreach (var p in plan.placements) Check(p.localFootprint.Length == 16 && p.source != null && p.maskId == p.sourceContentId, "Prototype placeholder in catalog plan");
        f.b.Groups[0].settings.masks.Add(new WaveBlueprintMask { cells = Array.Empty<Vector2Int>() });
        Executable(f.Plan()); // Legacy masks must be entirely ignored in explicit catalog mode.
    }
    public static void AlternativeSearch()
    {
        using var f = new Fixture(); f.Auto(); f.definitions[0].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0,0,6,4), new Vector2(3,2));
        f.b.Groups[0].settings.leaveUnused = false;
        for (int seed = 0; seed < 32; seed++)
        { var p = f.Plan(seed); Executable(p); Check(p.placements.Count == 2 && p.placements[0].cells.Length == 16, "Large greedy source blocked feasible small alternatives"); }
    }
    public static void LimitsAndAttempts()
    {
        using var f = new Fixture(); f.Auto(4,4); Check(!f.Plan().IsValid, "Impossible minimum accepted");
        f.b.Groups[0].settings.maximumAttempts = 1; f.b.Groups[0].settings.allowPartial = true;
        var p = f.Plan(); Check(p.IsValid && p.warnings.Count > 0 && p.placements.Count <= 1, "Bounded partial search failed");
        f.b.Groups[0].settings.maximumAttempts = 100001; Check(!f.Plan().IsValid, "Unbounded attempt setting accepted");
    }
    public static void GlobalInstanceCap()
    {
        using var f = new Fixture(); f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        Set(f.definitions[0], "maxInstancesPerComposition", p => p.intValue = 2);
        Check(!f.Plan().IsValid, "Per-composition cap ignored across manual slots");
        f.Auto(); f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        WaveBlueprintDemoAssets.PaintRect(f.b, 0, 8, 4, 4, WaveBlueprintCellType.Free);
        f.b.FreeSettings.allowedContentIds.Add("test-0"); f.b.FreeSettings.maxSubwaves = 1;
        var plan = f.Plan(); Check(plan.IsValid && plan.placements.Count == 2 && plan.warnings.Count > 0, "Free ignored Linked global instance reservation");
    }
    public static void LinkedThenFree()
    {
        using var f = new Fixture(); Object.DestroyImmediate(f.b); f.b = SubwaveCatalogDemoAssets.Auto(f.catalog, true);
        var plan = f.Plan(); Executable(plan); Check(plan.placements.Count == 5, "Linked/Free count mismatch");
        bool sawFree = false; var used = new HashSet<int>();
        foreach (var p in plan.placements)
        {
            bool free = p.groupId.StartsWith("free-", StringComparison.Ordinal); if (free) sawFree = true; else Check(!sawFree, "Linked placed after Free");
            foreach (int cell in p.cells) Check(used.Add(cell) && f.b.GetCell(cell).type == (free ? WaveBlueprintCellType.Free : WaveBlueprintCellType.Linked), "Reservation overlap/ownership violation");
        }
    }
    public static void FreeOverrides()
    {
        using var f = new Fixture(); f.Auto(); WaveBlueprintDemoAssets.PaintRect(f.b, 0, 8, 4, 4, WaveBlueprintCellType.Free);
        var region = f.b.FreeRegions()[0]; var item = new WaveBlueprintFreeOverride { regionId = WaveBlueprintGeometry.RegionId(region), exactCells = new List<int>(region) };
        item.settings.maxSubwaves = 1; item.settings.allowedContentIds.Add("test-1"); item.settings.spawnTime = new WaveBlueprintSpawnRange(9,9); f.b.FreeOverrides.Add(item);
        var p = f.Plan(); Executable(p); Check(p.placements[2].startTime == 9 && p.placements[2].sourceContentId == "test-1", "Free Override ignored");
        f.b.SetCell(8 * f.b.Field.Columns + 4, WaveBlueprintCellType.Free); Check(!f.Plan().IsValid, "Changed Free geometry silently reassigned override");
    }
    public static void DeterminismAndCatalogOrder()
    {
        using var f = new Fixture(); f.Auto(); var oldRandom = UnityEngine.Random.state;
        try
        {
            string before = JsonUtility.ToJson(f.b); UnityEngine.Random.InitState(91); float expected = UnityEngine.Random.value; UnityEngine.Random.InitState(91);
            var p = f.Plan(); Check(UnityEngine.Random.value == expected, "Catalog consumed Unity Random"); string json = JsonUtility.ToJson(p);
            Check(json == JsonUtility.ToJson(f.Plan()), "Repeated seed differs");
            Set(f.catalog, "entries", a => a.MoveArrayElement(0, 2)); Check(json == JsonUtility.ToJson(f.Plan()), "Catalog reorder changed result");
            Check(before == JsonUtility.ToJson(f.b), "Generation mutated blueprint");
            Check(json != JsonUtility.ToJson(f.Plan(43)), "Seed alternatives unavailable");
        }
        finally { UnityEngine.Random.state = oldRandom; }
    }
    public static void PlanMetadata()
    {
        using var f = new Fixture(); Set(f.definitions[0], "contentVersion", p => p.intValue = 7);
        f.b.Groups[0].settings.allowedContentIds.Add("test-0"); var p = f.Plan(); Executable(p);
        foreach (var slot in p.placements) Check(slot.sourceVersion == 7 && slot.sourceContentId == "test-0" && slot.source == f.definitions[0].SourcePrefab, "Plan lost source/version");
        var restored = JsonUtility.FromJson<WaveBlueprintPlan>(JsonUtility.ToJson(p)); Executable(restored);
        p.placements[0].localFootprint[0] = new Vector2Int(100,100); Check(WaveBlueprintBinding.Validate(p, true).Count > 0 && restored.placements[0].localFootprint[0].x != 100, "Local footprint not independent/validated");
    }
    public static void AnchorCoordinates()
    {
        using var f = new Fixture(); var d = f.definitions[0]; d.SetGeometry(SubwaveCatalogDemoAssets.Rectangle(-3,-2,6,6), new Vector2(-.25f,.25f));
        f.Auto(6,6); f.b.Groups[0].settings.minSubwaves = f.b.Groups[0].settings.maxSubwaves = 1; f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        var p = f.Plan(); Executable(p); var slot = p.placements[0]; Check(slot.anchor == new Vector2(2.75f,16.25f), "Negative local Anchor offset lost");
        var host = new GameObject("Catalog anchor test") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            host.AddComponent<WaveComposition>().Configure(p); Check(host.GetComponent<WaveComposition>().TryResolve(null,0,out var offsets,out string error,host.transform),error);
            var source = slot.source.GetComponent<DirectedEnemySubWave>(); Vector3 center = Vector3.zero;
            for (int i=0; i<source.GetSimulationEnemyCount(); i++) center += source.GetSimulationFormationPosition(i,host.transform);
            center /= source.GetSimulationEnemyCount(); Check(Vector3.Distance(center + offsets[0], f.b.Field.GridToWorld(slot.anchor)) < .0001f, "Runtime differs from mask Anchor");
        }
        finally { Object.DestroyImmediate(host); }
    }
    public static void TimeInheritance()
    {
        using var f = new Fixture(); f.b.Groups[0].settings.spawnTime = new WaveBlueprintSpawnRange(8,8); f.b.Groups[0].subgroups[1].inheritTime = true;
        var p = f.Plan(); Executable(p); Check(p.placements[0].startTime == 0 && p.placements[1].startTime == 8 && p.placements[2].startTime == 4, "Catalog time inheritance lost");
    }
    public static void CopiedCatalogPlacementMatchesPreviewAndRuntime()
    {
        using var f = new Fixture();
        f.Auto(4, 4);
        var sourceGroup = f.b.Groups[0];
        sourceGroup.settings.minSubwaves = sourceGroup.settings.maxSubwaves = 1;
        sourceGroup.settings.allowedContentIds.Add("test-0");
        var copy = f.b.AddGroup("Copy");
        copy.copy = true;
        copy.sourceGroupId = sourceGroup.id;
        copy.orientation = new WaveBlueprintOrientation { mirrorY = true, rotation = WaveBlueprintRotation.Degrees270 };
        WaveBlueprintDemoAssets.PaintRect(f.b, 6, 15, 4, 4, WaveBlueprintCellType.Linked, copy.id);
        Check(f.b.TrySetGroupOffset(sourceGroup, WaveBlueprintGridOffset.X), "Could not offset the original rollout");
        Check(f.b.TrySetGroupOffset(copy, WaveBlueprintGeometry.TransformOffset(sourceGroup.gridOffset, copy.orientation)),
            "Could not offset the rotated copy");
        var plan = JsonUtility.FromJson<WaveBlueprintPlan>(JsonUtility.ToJson(f.Plan()));
        Executable(plan);
        Check(plan.placements.Count == 2 && plan.placements[0].source == plan.placements[1].source
            && plan.placements[0].sourceContentId == plan.placements[1].sourceContentId, "Catalog source was re-selected");

        var host = new GameObject("Copied catalog placement test") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var composition = host.AddComponent<WaveComposition>();
            composition.Configure(plan);
            Check(composition.GetSlotSeed(0) == composition.GetSlotSeed(1), "Runtime copy changed the source seed");
            Check(composition.TryResolve(null, 0, out var translations, out string error, host.transform), error);
            var parent = new GameObject("Runtime slot") { hideFlags = HideFlags.HideAndDontSave };
            parent.transform.SetParent(host.transform, false);
            parent.transform.position += translations[1];
            composition.Layout.Slots[1].ApplyOrientation(parent.transform);
            var instance = Object.Instantiate(plan.placements[1].source, parent.transform);
            var source = plan.placements[0].source.GetComponent<DirectedEnemySubWave>();
            var runtime = instance.GetComponent<DirectedEnemySubWave>();
            using var preview = new WaveConductorShootingPreview(host.GetComponent<Wave>(), Vector3.zero);
            for (int i = 0; i < source.GetSimulationEnemyCount(); i++)
            {
                Vector3 offset = source.GetSimulationFormationPosition(i, host.transform) + translations[0] - plan.placements[0].worldPosition;
                // Mirror Y then rotate 270 degrees, in grid units.
                Vector3 expected = plan.placements[1].worldPosition + new Vector3(-offset.y * .6f / .45f, -offset.x * .45f / .6f, offset.z);
                Check(Vector3.Distance(expected, runtime.GetSimulationFormationPosition(i)) < .0001f, "Runtime formation did not transform in grid units");
                Check(Vector3.Distance(expected, source.GetSimulationFormationPosition(i, preview.GetPreviewParent(1))) < .0001f,
                    "Preview formation differs from runtime");
            }
        }
        finally { Object.DestroyImmediate(host); }
    }

    public static void PersistenceAndUndo()
    {
        using var f = new Fixture(); var d = Object.Instantiate(f.definitions[0]);
        string path = SubwaveCatalogDemoAssets.Folder + "/test-" + Guid.NewGuid().ToString("N") + ".asset";
        try
        {
            AssetDatabase.CreateAsset(d,path); AssetDatabase.SaveAssetIfDirty(d); string json = JsonUtility.ToJson(d);
            Undo.RecordObject(d,"Catalog mask test"); d.SetGeometry(new[] { Vector2Int.zero },new Vector2(.5f,.5f)); EditorUtility.SetDirty(d); Undo.FlushUndoRecordObjects();
            Undo.PerformUndo(); Check(JsonUtility.ToJson(d) == json,"Mask Undo lost data"); Undo.PerformRedo(); Check(d.FootprintMask.Count == 1,"Mask Redo failed"); Undo.PerformUndo();
            AssetDatabase.SaveAssetIfDirty(d); Resources.UnloadAsset(d); d=null; var loaded = AssetDatabase.LoadAssetAtPath<SubwaveDefinition>(path);
            Check(JsonUtility.ToJson(loaded) == json && loaded.SourcePrefab != null,"Catalog definition save/load lost data");
        }
        finally { AssetDatabase.DeleteAsset(path); if(d!=null) Object.DestroyImmediate(d); }
    }
    static void Seek(WavePreviewPlayer p, float time)
    { p.Seek(time); for(int i=0;i<2000 && p.IsSeeking;i++)p.Update(0,100); Check(!p.IsSeeking,"Seek timed out"); }
    public static void Preview()
    {
        using var f = new Fixture(); foreach(var s in f.b.Groups[0].subgroups){s.selectionMode=SubwaveSelectionMode.FixedSource;s.fixedSource=f.definitions[0];}
        var host=new GameObject("Catalog preview regression"){hideFlags=HideFlags.HideAndDontSave};
        try
        {
            host.AddComponent<WaveComposition>().Configure(f.Plan()); using var p=new WavePreviewPlayer(host.GetComponent<Wave>(),12,new Vector3(0,-3)); p.SnapshotInterval=.5f;
            p.Play(); Seek(p,1); Check(p.Simulation.ActiveCueCount==1,"Pending source started early"); Seek(p,3); Check(p.Simulation.ActiveCueCount==2,"Delayed source missing");
            Seek(p,7); Check(p.Simulation.ActiveCueCount==3 && p.Simulation.ProjectileCount>0 && p.SnapshotCount>0,"Real duplicate preview did not shoot/snapshot");
            Seek(p,1); Check(p.Simulation.ActiveCueCount==1 && p.RestoredSnapshots>0,"Rewind lost pending schedule"); p.Pause(); int frame=p.CurrentFrame;p.Update(1,100);Check(p.CurrentFrame==frame,"Pause failed");
            p.Stop();Check(p.Simulation==null,"Stop leaked preview");p.Play();Seek(p,7);Check(p.Simulation.ProjectileCount>0,"Replay failed");
        }
        finally{Object.DestroyImmediate(host);}
    }
    public static IEnumerator Runtime()
    {
        using var f=new Fixture(); using var runtime=new FlanksRegression.RuntimeFixture(true);
        foreach(var sub in f.b.Groups[0].subgroups){sub.selectionMode=SubwaveSelectionMode.FixedSource;sub.fixedSource=f.definitions[0];}
        var plan=f.Plan(); Executable(plan); runtime.Start(plan);
        var children=runtime.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
        Check(children.Length==3 && children[0]!=children[1] && children[0].HasActivated && !children[1].HasActivated,"Instances/delays incorrect");
        yield return new WaitForSeconds(2.3f);Check(children[1].HasActivated && !children[2].HasActivated,"Delayed activation incorrect");
        runtime.wave.StopComposition();yield return null;yield return new WaitForSeconds(4.5f);
        Check(runtime.ProjectileCount==0 && runtime.enemies.enemyList.Count==0,"Stopped pending source fired/leaked");
        foreach(var p in plan.placements)p.startTime=p.interval.min=p.interval.max=0;
        runtime.Start(plan);children=runtime.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);foreach(var c in children)Check(c.HasActivated,"Simultaneous duplicate did not start");
        yield return new WaitForSeconds(7);Check(runtime.ProjectileCount>0,"Real duplicate sources did not shoot");
        foreach(var e in new List<Enemy>(runtime.enemies.enemyList)){e.isDead=true;runtime.enemies.NotifyEnemyDestroyed(e);}
        yield return null;yield return null;Check(runtime.wave==null && runtime.ProjectileCount==0,"Completion leaked composition projectiles");
    }
}
