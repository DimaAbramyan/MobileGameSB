using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class WaveBlueprintPlacement
{
    public string groupId, subgroupId, maskId, sourceContentId;
    public int[] cells;
    public Vector2 anchor;
    public WaveBlueprintGridOffset gridOffset;
    public int budgetCost;
    public Vector3 worldPosition;
    public WaveBlueprintSpawnRange interval;
    public float startTime;
    public bool manual;
    public GameObject source;
    public int sourceVersion;
    public string sourceDisplayName;
    public Vector2Int footprintOrigin;
    public Vector2 localAnchor;
    public Vector2Int[] localFootprint;
    public WaveBlueprintOrientation orientation;
    public string copiedSeedKey;
}

// Serializable value plan: source blueprint, geometry and schedule are independent of runtime MonoBehaviours.
[Serializable]
public sealed class WaveBlueprintPlan
{
    public string blueprintId;
    public int blueprintVersion, seed, columns, rows;
    public Rect referenceBounds;
    public WaveBlueprintSourceMode sourceMode;
    public bool budgetEnabled;
    public int allocatedBudget, spentBudget, minimumSpent, generationAttempts;
    public bool isBudgetPreviewFallback;
    public int RemainingBudget => allocatedBudget - spentBudget;
    public double BudgetUtilization => allocatedBudget > 0 ? (double)spentBudget / allocatedBudget
        : allocatedBudget == 0 && spentBudget == 0 && generationAttempts > 0 && (IsValid || isBudgetPreviewFallback) ? 1d : 0d;
    public List<WaveBlueprintPlacement> placements = new();
    public List<string> errors = new(), warnings = new(), processingOrder = new();
    public bool IsValid => errors.Count == 0;
    public WaveCompositionLayout CreateLayout() => CreateLayout(false);
#if UNITY_EDITOR
    public WaveCompositionLayout CreatePreviewLayout() => CreateLayout(true);
#endif
    private WaveCompositionLayout CreateLayout(bool allowBudgetPreviewFallback)
    {
        var issues = WaveBlueprintBinding.Validate(this, true, allowBudgetPreviewFallback: allowBudgetPreviewFallback);
        if (issues.Count > 0) throw new InvalidOperationException(string.Join("\n", issues));
        var layout = ScriptableObject.CreateInstance<WaveCompositionLayout>();
        layout.hideFlags = HideFlags.DontSave;
        var slots = new List<WaveCompositionSlot>();
        Vector2 cellSize = new(referenceBounds.width / columns, referenceBounds.height / rows);
        foreach (var placement in placements)
            slots.Add(WaveCompositionSlot.AtWorldAnchor(placement.groupId + "/" + placement.subgroupId,
                placement.source, placement.worldPosition, placement.startTime, placement.sourceVersion,
                placement.orientation, cellSize, placement.copiedSeedKey));
        layout.Configure(slots);
        return layout;
    }
}

public static partial class WaveBlueprintGenerator
{
    sealed class Stream
    {
        uint state;
        public Stream(int seed, string key) { state = (uint)seed ^ (uint)WaveBlueprintGeometry.Hash(key); if (state == 0) state = 0x9e3779b9; }
        public uint Next() { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return state; }
        public float Unit() => (Next() >> 8) * (1f / 16777216f);
        public void Shuffle<T>(List<T> values) { for (int i = values.Count - 1; i > 0; i--) { int j = (int)(Next() % (uint)(i + 1)); (values[i], values[j]) = (values[j], values[i]); } }
    }
    static readonly Vector2Int[] DefaultMask = { Vector2Int.zero, Vector2Int.right, Vector2Int.up, Vector2Int.one };
    public static WaveBlueprintPlan Generate(WaveCompositionBlueprint blueprint, int seed) => Generate(blueprint, seed, null);

    public static WaveBlueprintPlan Generate(WaveCompositionBlueprint blueprint, int seed, int budget) => Generate(blueprint, seed, (int?)budget);

    public static WaveBlueprintPlan Generate(WaveCompositionBlueprint blueprint, int seed, int budget, WaveContentRepetition repetition)
        => Generate(blueprint, seed, (int?)budget, repetition);

    private static WaveBlueprintPlan Generate(WaveCompositionBlueprint blueprint, int seed, int? budget, WaveContentRepetition repetition = null)
    {
        var plan = new WaveBlueprintPlan { seed = seed };
        if (blueprint == null) { plan.errors.Add("No blueprint assigned."); return plan; }
        plan.blueprintId = blueprint.Id; plan.blueprintVersion = blueprint.Version;
        plan.budgetEnabled = budget.HasValue && blueprint.BudgetEnabled;
        if (plan.budgetEnabled) plan.allocatedBudget = budget.Value;
        plan.errors.AddRange(blueprint.Validate()); if (!plan.IsValid) return plan;
        var field = blueprint.Field; plan.columns = field.Columns; plan.rows = field.Rows; plan.referenceBounds = field.Bounds;
        plan.sourceMode = blueprint.SourceMode;
        if (plan.budgetEnabled)
        {
            string budgetError = blueprint.ValidateBudget(budget.Value);
            if (budgetError != null)
            {
                plan.errors.Add(budgetError);
                return plan;
            }
            // Interpret the Inspector fraction as a decimal so .8 × 25 rounds to 20.
            plan.minimumSpent = (int)decimal.Ceiling(plan.allocatedBudget * (decimal)blueprint.MinimumBudgetUtilization);
            return GenerateWithUtilization(blueprint, plan, repetition);
        }
        GeneratePlacements(blueprint, plan);
        return plan;
    }

    private static WaveBlueprintPlan GenerateWithUtilization(WaveCompositionBlueprint blueprint, WaveBlueprintPlan first, WaveContentRepetition repetition)
    {
        WaveBlueprintPlan best = null;
        int limit = blueprint.MaximumGenerationAttempts;
        for (int attempt = 0; attempt < limit; attempt++)
        {
            // An odd stride produces distinct seeds without changing the first attempt.
            var candidate = attempt == 0 ? first : new WaveBlueprintPlan
            {
                blueprintId = first.blueprintId, blueprintVersion = first.blueprintVersion,
                seed = unchecked(first.seed + (int)(0x9E3779B9u * (uint)attempt)),
                columns = first.columns, rows = first.rows, referenceBounds = first.referenceBounds,
                sourceMode = first.sourceMode, budgetEnabled = true, allocatedBudget = first.allocatedBudget,
                minimumSpent = first.minimumSpent
            };
            candidate.generationAttempts = attempt + 1;
            GeneratePlacements(blueprint, candidate, repetition);
            if (!candidate.IsValid) continue;
            candidate.errors.AddRange(WaveBlueprintBinding.Validate(candidate, false));
            if (!candidate.IsValid) continue;
            if (candidate.spentBudget >= candidate.minimumSpent) return candidate;
            if (candidate.placements.Count > 0 && (best == null || candidate.spentBudget > best.spentBudget))
                best = candidate;
        }

        if (best == null)
        {
            first.generationAttempts = limit;
            first.placements.Clear();
            first.spentBudget = 0;
            first.errors.Add($"No valid composition found after {limit} generation attempts.");
            return first;
        }
        best.generationAttempts = limit;
        best.isBudgetPreviewFallback = true;
        best.errors.Add($"Minimum budget utilization not reached after {limit} generation attempts. Best valid composition spent {best.spentBudget} of {best.allocatedBudget}; at least {best.minimumSpent} required.");
        return best;
    }

    private static void GeneratePlacements(WaveCompositionBlueprint blueprint, WaveBlueprintPlan plan, WaveContentRepetition repetition = null)
    {
        var field = blueprint.Field;
        if (blueprint.SourceMode == WaveBlueprintSourceMode.Catalog) GenerateCatalog(blueprint, plan, repetition);
        else GeneratePrototype(blueprint, plan);
        if (plan.IsValid)
        {
            foreach (var placement in plan.placements)
            {
                placement.gridOffset = blueprint.GetGridOffset(placement.cells[0]);
                placement.anchor += WaveBlueprintGeometry.Offset(placement.gridOffset);
            }
            ApplyCopies(blueprint, plan);
            foreach (var placement in plan.placements)
                placement.worldPosition = field.GridToWorld(placement.anchor);
            if (plan.budgetEnabled)
            {
                long spent = 0;
                foreach (var placement in plan.placements) spent += placement.budgetCost;
                if (spent > plan.allocatedBudget)
                    plan.errors.Add("Generated placements exceed the allocated budget.");
                else plan.spentBudget = (int)spent;
            }
        }
    }

    static void GeneratePrototype(WaveCompositionBlueprint blueprint, WaveBlueprintPlan plan)
    {
        var field = blueprint.Field;
        var ordered = new List<WaveBlueprintGroup>(blueprint.Groups);
        ordered.RemoveAll(group => group.copy);
        ordered.Sort((a, b) => {
            int manual = (a.mode == WaveBlueprintPartitionMode.ManualPartition ? 0 : 1).CompareTo(b.mode == WaveBlueprintPartitionMode.ManualPartition ? 0 : 1);
            if (manual != 0) return manual;
            int constrained = CountCandidates(blueprint.GroupCells(a.id), a.settings, field.Columns, field.Rows)
                .CompareTo(CountCandidates(blueprint.GroupCells(b.id), b.settings, field.Columns, field.Rows));
            return constrained != 0 ? constrained : string.CompareOrdinal(a.id, b.id);
        });
        foreach (var group in ordered)
        {
            plan.processingOrder.Add(group.id);
            if (group.mode == WaveBlueprintPartitionMode.AutoPartition)
            { Partition(plan, field, group.id, blueprint.GroupCells(group.id), group.settings); continue; }
            var subs = new List<WaveBlueprintSubgroup>(group.subgroups); subs.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            foreach (var sub in subs)
                Add(plan, field, group.id, sub.id, "manual", sub.cells, sub.anchor,
                    sub.inheritTime ? group.settings.spawnTime : sub.spawnTime, sub.source, sub.sourceContentId, sub.sourceVersion, true);
        }
        int freeCount = 0;
        foreach (var region in blueprint.FreeRegions())
        {
            string id = WaveBlueprintGeometry.RegionId(region); var settings = blueprint.FreeSettings;
            foreach (var item in blueprint.FreeOverrides) if (item.regionId == id) settings = item.settings;
            plan.processingOrder.Add(id);
            int remaining = blueprint.FreeSettings.maxSubwaves > 0 ? Mathf.Max(0, blueprint.FreeSettings.maxSubwaves - freeCount) : int.MaxValue;
            int before = plan.placements.Count;
            if (remaining > 0) Partition(plan, field, id, region, settings, remaining);
            else if (!settings.leaveUnused) Issue(plan, settings, id + ": global Free count limit leaves unused cells.");
            freeCount += plan.placements.Count - before;
        }
    }
    static int CountCandidates(List<int> area, WaveBlueprintFillSettings settings, int width, int height)
    {
        var allowed = new HashSet<int>(area); int count = 0, attempts = 0;
        foreach (int origin in area)
            foreach (var shape in Shapes(settings))
            { if (++attempts > settings.maximumAttempts) return count; if (Fits(origin, shape.cells, allowed, width, height, null)) count++; }
        return count;
    }
    static List<WaveBlueprintMask> Shapes(WaveBlueprintFillSettings settings) => settings.masks.Count > 0
        ? settings.masks : new List<WaveBlueprintMask> { new() { id = "Prototype 2x2", cells = DefaultMask } };
    static bool Fits(int origin, Vector2Int[] shape, HashSet<int> available, int width, int height, List<int> output)
    {
        output?.Clear(); int x = origin % width, y = origin / width;
        foreach (var p in shape)
        {
            int px = x + p.x, py = y + p.y, index = py * width + px;
            if (px < 0 || py < 0 || px >= width || py >= height || !available.Contains(index)) return false;
            output?.Add(index);
        }
        return true;
    }
    static void Partition(WaveBlueprintPlan plan, WaveCompositionField field, string groupId, List<int> area,
        WaveBlueprintFillSettings settings, int externalLimit = int.MaxValue)
    {
        var available = new HashSet<int>(area); var origins = new List<int>(area); var shapes = new List<WaveBlueprintMask>(Shapes(settings));
        var random = new Stream(plan.seed, groupId); random.Shuffle(origins); random.Shuffle(shapes);
        int count = 0, attempts = 0, limit = Math.Min(settings.maxSubwaves > 0 ? settings.maxSubwaves : field.CellCount, externalLimit);
        var mask = new List<int>();
        foreach (int origin in origins)
        {
            if (count >= limit || attempts >= settings.maximumAttempts) break;
            foreach (var shape in shapes)
            {
                if (++attempts > settings.maximumAttempts) break;
                if (!Fits(origin, shape.cells, available, field.Columns, field.Rows, mask)) continue;
                mask.Sort();
                Add(plan, field, groupId, "auto-" + count, shape.id, mask, WaveBlueprintGeometry.Anchor(mask, field.Columns),
                    settings.spawnTime, settings.source, settings.sourceContentId, settings.sourceVersion, false);
                foreach (int i in mask) available.Remove(i);
                count++; break;
            }
        }
        if (count < settings.minSubwaves || !settings.leaveUnused && available.Count > 0)
            Issue(plan, settings, groupId + ": placed " + count + ", unused " + available.Count + " cells; attempts " + Math.Min(attempts, settings.maximumAttempts) + ".");
        else if (count == 0 && area.Count > 0) Issue(plan, settings, groupId + ": no prototype mask fits the area.");
    }
    static void Issue(WaveBlueprintPlan plan, WaveBlueprintFillSettings settings, string issue)
    { if (settings.allowPartial) plan.warnings.Add(issue); else plan.errors.Add(issue); }
    static void Add(WaveBlueprintPlan plan, WaveCompositionField field, string group, string sub, string maskId, IReadOnlyList<int> cells,
        Vector2 anchor, WaveBlueprintSpawnRange interval, GameObject source, string sourceId, int version, bool manual)
    {
        var copy = new int[cells.Count]; for (int i = 0; i < copy.Length; i++) copy[i] = cells[i]; Array.Sort(copy);
        var random = new Stream(plan.seed, group + "/" + sub + "/spawn");
        plan.placements.Add(new WaveBlueprintPlacement { groupId = group, subgroupId = sub, maskId = maskId, cells = copy,
            anchor = anchor, interval = interval,
            startTime = interval.min == interval.max ? interval.min : interval.min + (interval.max - interval.min) * random.Unit(),
            source = source, sourceContentId = sourceId, sourceVersion = version, manual = manual });
    }
}
