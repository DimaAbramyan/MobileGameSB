using System;
using System.Collections.Generic;
using UnityEngine;

// Only durable identifiers and the executable schedule are saved. Unity instance IDs never enter a checkpoint.
[Serializable]
public sealed class InfiniteCompositionWavePlan
{
    [Serializable]
    public sealed class Placement
    {
        public string slotId, contentId, copiedSeedKey, maskId;
        public int contentVersion, budgetCost;
        public Vector3 worldAnchor;
        public WaveBlueprintOrientation orientation;
        public float startTime;
    }

    public string blueprintId;
    public int blueprintVersion, selectionSeed, budget, spentBudget, minimumSpent;
    public Vector2 cellSize;
    public List<Placement> placements = new();

    internal static InfiniteCompositionWavePlan Capture(WaveBlueprintPlan source, int selectionSeed)
    {
        var wave = new InfiniteCompositionWavePlan
        {
            blueprintId = source.blueprintId, blueprintVersion = source.blueprintVersion, selectionSeed = selectionSeed,
            budget = source.allocatedBudget, spentBudget = source.spentBudget, minimumSpent = source.minimumSpent,
            cellSize = new Vector2(source.referenceBounds.width / source.columns, source.referenceBounds.height / source.rows)
        };
        foreach (var slot in source.placements)
            wave.placements.Add(new Placement
            {
                slotId = slot.groupId + "/" + slot.subgroupId, contentId = slot.sourceContentId, maskId = slot.maskId,
                copiedSeedKey = slot.copiedSeedKey, contentVersion = slot.sourceVersion, budgetCost = slot.budgetCost,
                worldAnchor = slot.worldPosition, orientation = slot.orientation, startTime = slot.startTime
            });
        return wave;
    }

    internal bool TryResolve(WaveCompositionBlueprintCatalog catalog, out List<WaveCompositionSlot> slots, out string reason)
    {
        slots = null;
        reason = "Invalid saved composition budget or layout.";
        if (budget < 1 || minimumSpent < 0 || spentBudget < minimumSpent || spentBudget > budget
            || placements == null || placements.Count == 0
            || !float.IsFinite(cellSize.x) || !float.IsFinite(cellSize.y) || cellSize.x <= 0 || cellSize.y <= 0)
            return false;

        var blueprint = catalog?.Find(blueprintId);
        if (blueprint == null || blueprint.Version != blueprintVersion || blueprint.Catalog == null)
        {
            reason = $"Missing or incompatible saved Blueprint '{blueprintId}' (version {blueprintVersion}).";
            return false;
        }

        var sources = new Dictionary<string, SubwaveDefinition>(StringComparer.Ordinal);
        foreach (var definition in blueprint.Catalog.Entries)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.ContentId)) continue;
            if (sources.TryAdd(definition.ContentId, definition)) continue;
            reason = $"Duplicate subwave Content ID '{definition.ContentId}'.";
            return false;
        }

        var resolved = new List<WaveCompositionSlot>(placements.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        long totalCost = 0;
        foreach (var placement in placements)
        {
            if (placement == null || string.IsNullOrWhiteSpace(placement.slotId) || !ids.Add(placement.slotId)
                || string.IsNullOrWhiteSpace(placement.contentId) || placement.budgetCost < 1)
            { reason = "Invalid saved placement identity or cost."; return false; }
            if (!sources.TryGetValue(placement.contentId, out var source) || placement.contentVersion < 1
                || source.ContentVersion != placement.contentVersion)
            { reason = $"Missing or incompatible saved subwave '{placement.contentId}' (version {placement.contentVersion})."; return false; }
            if (!WaveCompositionLayout.TryValidateSource(source.SourcePrefab, out reason)) return false;
            if (!WaveBlueprintBinding.HasFormationEnemies(source.SourcePrefab))
            { reason = $"Saved subwave '{placement.contentId}' has no enemies or a missing enemy prefab."; return false; }

            var slot = WaveCompositionSlot.AtWorldAnchor(placement.slotId, source.SourcePrefab, placement.worldAnchor,
                placement.startTime, placement.contentVersion, placement.orientation, cellSize, placement.copiedSeedKey);
            if (!slot.IsFinite)
            { reason = $"Invalid saved placement '{placement.slotId}'."; return false; }
            resolved.Add(slot);
            totalCost += placement.budgetCost;
        }
        if (totalCost != spentBudget)
        { reason = "Saved placement costs do not match the spent budget."; return false; }
        slots = resolved;
        return true;
    }
}
