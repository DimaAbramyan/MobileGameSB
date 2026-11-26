using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class WaveBlueprintGenerator
{
    sealed class CatalogCandidate
    {
        public SubwaveDefinition definition;
        public Vector2Int origin;
        public int[] cells;
    }

    static void GenerateCatalog(WaveCompositionBlueprint blueprint, WaveBlueprintPlan plan)
    {
        var definitions = new List<SubwaveDefinition>();
        var sorted = new List<SubwaveDefinition>(blueprint.Catalog.Entries);
        sorted.Sort((a, b) => string.CompareOrdinal(a.ContentId, b.ContentId));
        foreach (var d in sorted)
        {
            if (!d.Enabled) continue;
            var issues = d.Validate();
            if (issues.Count == 0 && !CatalogBoundsFit(d, blueprint.Field)) issues.Add("Footprint exceeds this field or static formation/sprite bounds leave the manually authored footprint. Edit the mask/Anchor; no automatic repair is performed.");
            if (issues.Count > 0) { plan.warnings.Add(d.DisplayName + " [" + d.ContentId + "]: excluded: " + string.Join("; ", issues)); continue; }
            definitions.Add(d);
        }
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var ordered = new List<WaveBlueprintGroup>(blueprint.Groups);
        var candidatesByGroup = new Dictionary<string, List<CatalogCandidate>>(StringComparer.Ordinal);
        foreach (var g in ordered)
            candidatesByGroup[g.id] = CatalogCandidates(definitions, blueprint.GroupCells(g.id), g.settings, blueprint.Field);
        ordered.Sort((a, b) => {
            int manual = (a.mode == WaveBlueprintPartitionMode.ManualPartition ? 0 : 1).CompareTo(b.mode == WaveBlueprintPartitionMode.ManualPartition ? 0 : 1);
            if (manual != 0) return manual;
            int constrained = candidatesByGroup[a.id].Count.CompareTo(candidatesByGroup[b.id].Count);
            return constrained != 0 ? constrained : string.CompareOrdinal(a.id, b.id);
        });
        foreach (var g in ordered)
        {
            plan.processingOrder.Add(g.id);
            if (g.mode == WaveBlueprintPartitionMode.AutoPartition)
            { FillCatalog(plan, blueprint.Field, g.id, blueprint.GroupCells(g.id), g.settings, candidatesByGroup[g.id], counts); continue; }
            var subs = new List<WaveBlueprintSubgroup>(g.subgroups);
            subs.Sort((a, b) => {
                int fixedFirst = b.selectionMode.CompareTo(a.selectionMode);
                return fixedFirst != 0 ? fixedFirst : string.CompareOrdinal(a.id, b.id);
            });
            int before = plan.placements.Count;
            foreach (var sub in subs)
            {
                var candidates = CatalogCandidates(definitions, sub.cells, g.settings, blueprint.Field, sub.allowedSizes,
                    sub.selectionMode == SubwaveSelectionMode.FixedSource ? sub.fixedSource : null);
                new Stream(plan.seed, g.id + "/" + sub.id).Shuffle(candidates);
                CatalogCandidate chosen = null;
                foreach (var c in candidates) if (UnderCap(c.definition, counts)) { chosen = c; break; }
                if (chosen == null)
                {
                    string message = g.displayName + "/" + sub.id + ": no enabled, compatible subwave footprint fits available cells, size/ID filters and composition instance limits."
                        + (sub.selectionMode == SubwaveSelectionMode.FixedSource ? " Fixed Source is never substituted: " + sub.fixedSource.DisplayName : "");
                    if (sub.selectionMode == SubwaveSelectionMode.FixedSource) plan.errors.Add(message); else Issue(plan, g.settings, message);
                    continue;
                }
                AddCatalog(plan, blueprint.Field, g.id, sub.id, chosen,
                    sub.inheritTime ? g.settings.spawnTime : sub.spawnTime, true);
                Increment(counts, chosen.definition.ContentId, 1);
            }
            if (plan.placements.Count - before < g.settings.minSubwaves) Issue(plan, g.settings, g.displayName + ": minimum subwave count not reached.");
            if (!g.settings.leaveUnused)
            {
                int used = 0; for (int i = before; i < plan.placements.Count; i++) used += plan.placements[i].cells.Length;
                if (used != blueprint.GroupCells(g.id).Count) Issue(plan, g.settings, g.displayName + ": manually assigned footprints leave unused cells.");
            }
        }
        int freeCount = 0;
        foreach (var region in blueprint.FreeRegions())
        {
            string id = WaveBlueprintGeometry.RegionId(region); var settings = blueprint.FreeSettings;
            foreach (var item in blueprint.FreeOverrides) if (item.regionId == id) settings = item.settings;
            plan.processingOrder.Add(id);
            int remaining = blueprint.FreeSettings.maxSubwaves > 0 ? Mathf.Max(0, blueprint.FreeSettings.maxSubwaves - freeCount) : int.MaxValue;
            int before = plan.placements.Count;
            if (remaining > 0) FillCatalog(plan, blueprint.Field, id, region, settings,
                CatalogCandidates(definitions, region, settings, blueprint.Field), counts, remaining);
            else if (settings.minSubwaves > 0 || !settings.leaveUnused) Issue(plan, settings, id + ": global Free count limit reached.");
            freeCount += plan.placements.Count - before;
        }
    }

    // Translation-invariant safety check. This verifies an authored mask; it never creates one.
    public static bool CatalogBoundsFit(SubwaveDefinition definition, WaveCompositionField field)
    {
        if (definition == null || field == null || definition.Validate().Count != 0) return false;
        var bounds = definition.MaskBounds;
        if (bounds.width > field.Columns || bounds.height > field.Rows) return false;
        var plan = new WaveBlueprintPlan { columns = field.Columns, rows = field.Rows, referenceBounds = field.Bounds };
        var cells = new List<int>();
        foreach (var p in definition.FootprintMask) cells.Add((p.y - bounds.yMin) * field.Columns + p.x - bounds.xMin);
        Vector2 anchor = definition.Anchor - (Vector2)bounds.min;
        plan.placements.Add(new WaveBlueprintPlacement { groupId = "footprint", subgroupId = "validation", cells = cells.ToArray(),
            anchor = anchor, worldPosition = field.GridToWorld(anchor), source = definition.SourcePrefab });
        return WaveBlueprintBinding.Validate(plan, false).Count == 0;
    }

    static List<CatalogCandidate> CatalogCandidates(List<SubwaveDefinition> definitions, List<int> area,
        WaveBlueprintFillSettings settings, WaveCompositionField field, SubwaveSizeCategories localSizes = SubwaveSizeCategories.All,
        SubwaveDefinition fixedSource = null)
    {
        var result = new List<CatalogCandidate>(); var allowed = new HashSet<int>(area);
        var origins = new List<int>(area); origins.Sort();
        var eligible = new List<SubwaveDefinition>();
        foreach (var d in definitions)
            if ((fixedSource == null || d == fixedSource) && ((int)(settings.allowedSizes & localSizes) & (1 << (int)d.SizeCategory)) != 0
                && (settings.allowedContentIds.Count == 0 || settings.allowedContentIds.Contains(d.ContentId))) eligible.Add(d);
        int attempts = 0;
        // Round-robin sources at every possible occupied-cell origin: small alternatives are not starved by a large source.
        foreach (int cell in origins)
            foreach (var d in eligible)
            {
                if (++attempts > settings.maximumAttempts) return result;
                Vector2Int first = d.FootprintMask[0];
                foreach (var p in d.FootprintMask) if (p.y < first.y || p.y == first.y && p.x < first.x) first = p;
                Vector2Int origin = new Vector2Int(cell % field.Columns, cell / field.Columns) - first;
                var mask = new int[d.FootprintMask.Count]; bool fits = true;
                for (int i = 0; i < mask.Length; i++)
                {
                    var p = origin + d.FootprintMask[i]; int index = p.y * field.Columns + p.x;
                    if (p.x < 0 || p.y < 0 || p.x >= field.Columns || p.y >= field.Rows || !allowed.Contains(index)) { fits = false; break; }
                    mask[i] = index;
                }
                if (fits) { Array.Sort(mask); result.Add(new CatalogCandidate { definition = d, origin = origin, cells = mask }); }
            }
        return result;
    }

    static void FillCatalog(WaveBlueprintPlan plan, WaveCompositionField field, string groupId, List<int> area,
        WaveBlueprintFillSettings settings, List<CatalogCandidate> candidates, Dictionary<string, int> counts, int externalLimit = int.MaxValue)
    {
        new Stream(plan.seed, groupId).Shuffle(candidates);
        int limit = Math.Min(settings.maxSubwaves > 0 ? settings.maxSubwaves : field.CellCount, externalLimit);
        var occupied = new HashSet<int>(); var chosen = new List<CatalogCandidate>(); var best = new List<CatalogCandidate>();
        int attempts = 0, bestUsed = 0; bool bestValid = false; bool solved = Search(0);
        for (int i = 0; i < best.Count; i++)
        {
            AddCatalog(plan, field, groupId, "auto-" + i, best[i], settings.spawnTime, false);
            Increment(counts, best[i].definition.ContentId, 1);
        }
        if (!solved || best.Count < settings.minSubwaves || !settings.leaveUnused && bestUsed != area.Count)
            Issue(plan, settings, groupId + ": placed " + best.Count + ", unused " + (area.Count - bestUsed)
                + "; bounded search " + attempts + "/" + settings.maximumAttempts + ". No compatible footprint combination satisfies filters, Min/Max and instance limits within the search budget.");
        else if (best.Count == 0 && area.Count > 0) Issue(plan, settings, groupId + ": no compatible subwave footprint fits available cells.");

        bool Finish(bool success) => success;
        bool Search(int start)
        {
            bool minimum = chosen.Count >= settings.minSubwaves;
            bool complete = minimum && (settings.leaveUnused || occupied.Count == area.Count);
            if (complete && !bestValid || complete == bestValid && (chosen.Count > best.Count || chosen.Count == best.Count && occupied.Count > bestUsed))
            { best = new List<CatalogCandidate>(chosen); bestUsed = occupied.Count; bestValid = complete; }
            if (occupied.Count == area.Count || chosen.Count >= limit) return Finish(complete);
            bool hadOption = false;
            for (int i = start; i < candidates.Count; i++)
            {
                if (++attempts > settings.maximumAttempts) { attempts = settings.maximumAttempts; return Finish(complete); }
                var c = candidates[i]; if (!UnderCap(c.definition, counts)) continue;
                bool overlap = false; foreach (int cell in c.cells) if (occupied.Contains(cell)) { overlap = true; break; }
                if (overlap) continue;
                hadOption = true; foreach (int cell in c.cells) occupied.Add(cell);
                chosen.Add(c); Increment(counts, c.definition.ContentId, 1);
                bool success = Search(i + 1);
                Increment(counts, c.definition.ContentId, -1); chosen.RemoveAt(chosen.Count - 1);
                foreach (int cell in c.cells) occupied.Remove(cell);
                if (success) return true;
                if (attempts >= settings.maximumAttempts) break;
            }
            return Finish(complete && (!hadOption || settings.leaveUnused));
        }
    }
    static bool UnderCap(SubwaveDefinition d, Dictionary<string, int> counts)
        => d.MaxInstancesPerComposition == 0 || !counts.TryGetValue(d.ContentId, out int count) || count < d.MaxInstancesPerComposition;
    static void Increment(Dictionary<string, int> counts, string id, int delta)
    { counts.TryGetValue(id, out int count); counts[id] = count + delta; }
    static void AddCatalog(WaveBlueprintPlan plan, WaveCompositionField field, string groupId, string subgroupId,
        CatalogCandidate c, WaveBlueprintSpawnRange interval, bool manual)
    {
        var d = c.definition;
        Add(plan, field, groupId, subgroupId, d.ContentId, c.cells, c.origin + d.Anchor, interval,
            d.SourcePrefab, d.ContentId, d.ContentVersion, manual);
        var p = plan.placements[plan.placements.Count - 1];
        p.sourceDisplayName = d.DisplayName; p.localAnchor = d.Anchor; p.footprintOrigin = c.origin;
        p.localFootprint = new Vector2Int[d.FootprintMask.Count];
        for (int i = 0; i < p.localFootprint.Length; i++) p.localFootprint[i] = d.FootprintMask[i];
        Array.Sort(p.localFootprint, (a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
    }
}
