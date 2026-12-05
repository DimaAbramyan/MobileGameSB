using System;
using System.Collections.Generic;
using UnityEngine;

public static class WaveBlueprintBinding
{
    public static List<string> Validate(WaveBlueprintPlan plan, bool requireSources, List<string> boundsWarnings = null,
        bool allowBudgetPreviewFallback = false)
    {
        var errors = new List<string>();
        if (plan == null) { errors.Add("No generated plan."); return errors; }
        if (requireSources && !(allowBudgetPreviewFallback && plan.isBudgetPreviewFallback)) errors.AddRange(plan.errors);
        if (plan.columns <= 0 || plan.rows <= 0 || plan.referenceBounds.width <= 0 || plan.referenceBounds.height <= 0)
        { errors.Add("Generated plan has invalid reference geometry."); return errors; }
        var occupied = new HashSet<Vector2Int>(); var ids = new HashSet<string>();
        long budgetSpent = 0;
        foreach (var p in plan.placements)
        {
            string label = p.groupId + "/" + p.subgroupId;
            if (plan.budgetEnabled)
            {
                if (p.budgetCost <= 0) errors.Add(label + ": invalid placement budget cost.");
                budgetSpent += p.budgetCost;
            }
            if (!ids.Add(label)) errors.Add(label + ": duplicate generated slot ID.");
            var own = new HashSet<int>();
            if (p.cells == null || p.cells.Length == 0) { errors.Add(label + ": empty generated mask."); continue; }
            foreach (int cell in p.cells)
                if (!own.Add(cell) || !WaveBlueprintGeometry.ReserveCell(cell, plan.columns, plan.rows, p.gridOffset, occupied))
                    errors.Add(label + ": invalid/overlapping generated mask.");
            if (!p.interval.IsValid || !float.IsFinite(p.startTime) || p.startTime < p.interval.min || p.startTime > p.interval.max)
                errors.Add(label + ": start time is outside its interval.");
            if (!AnchorInMask(p, plan.columns, plan.rows, own))
                errors.Add(label + ": anchor is outside its mask.");
            if (!p.orientation.IsValid) errors.Add(label + ": invalid copy rotation.");
            Vector3 expected = (Vector3)(plan.referenceBounds.min + Vector2.Scale(new Vector2(p.anchor.x / plan.columns, p.anchor.y / plan.rows), plan.referenceBounds.size));
            if (!float.IsFinite(p.worldPosition.x) || !float.IsFinite(p.worldPosition.y) || !float.IsFinite(p.worldPosition.z)
                || Vector3.Distance(expected, p.worldPosition) > .001f) errors.Add(label + ": inconsistent world position.");
            if (plan.sourceMode == WaveBlueprintSourceMode.Catalog)
            {
                if (string.IsNullOrWhiteSpace(p.sourceContentId) || p.sourceVersion < 1 || p.localFootprint == null || p.localFootprint.Length != p.cells.Length)
                    errors.Add(label + ": catalog identity/version/local footprint missing.");
                else
                {
                    var reconstructed = new HashSet<int>();
                    foreach (var local in p.localFootprint)
                    { var cell = p.footprintOrigin + local; if (cell.x < 0 || cell.y < 0 || cell.x >= plan.columns || cell.y >= plan.rows || !reconstructed.Add(cell.y * plan.columns + cell.x)) errors.Add(label + ": invalid local footprint."); }
                    if (!reconstructed.SetEquals(own)
                        || Vector2.Distance(p.footprintOrigin + p.localAnchor + WaveBlueprintGeometry.Offset(p.gridOffset), p.anchor) > .0001f)
                        errors.Add(label + ": local footprint/Anchor differs from reserved cells.");
                }
            }
            if (p.source == null) { if (requireSources) errors.Add(label + ": no subwave assigned (geometry-only slot)."); continue; }
            if (!WaveCompositionLayout.TryValidateSource(p.source, out string reason)) { errors.Add(label + ": " + reason); continue; }
            if (!HasFormationEnemies(p.source)) { errors.Add(label + ": formation has no enemies or an enemy prefab is missing."); continue; }
            if (boundsWarnings != null && !FitsFormation(plan, p, own))
                boundsWarnings.Add(label + ": formation/sprite bounds extend beyond the authored footprint.");
        }
        if (requireSources && plan.placements.Count == 0) errors.Add("Generated plan has no executable placements.");
        if (plan.budgetEnabled && (budgetSpent != plan.spentBudget || budgetSpent > plan.allocatedBudget))
            errors.Add("Generated budget totals do not match the placements.");
        return errors;
    }

    internal static bool HasFormationEnemies(GameObject sourcePrefab)
    {
        var source = sourcePrefab.GetComponent<DirectedEnemySubWave>();
        int count = source.GetSimulationEnemyCount();
        for (int i = 0; i < count; i++)
            if (source.GetConfiguredEnemyPrefabForSlot(i) == null) return false;
        return count > 0;
    }
    static bool AnchorInMask(WaveBlueprintPlacement placement, int columns, int rows, HashSet<int> own)
    {
        Vector2 anchor = placement.anchor - WaveBlueprintGeometry.Offset(placement.gridOffset);
        if (!float.IsFinite(anchor.x) || !float.IsFinite(anchor.y)) return false;
        int x = Mathf.FloorToInt(anchor.x), y = Mathf.FloorToInt(anchor.y);
        if (x >= 0 && x < columns && y >= 0 && y < rows && own.Contains(y * columns + x)) return true;
        if (string.IsNullOrEmpty(placement.copiedSeedKey)) return false;
        // Reflection can place an edge anchor on the opposite closed edge of its mask.
        foreach (int cell in own)
        {
            Vector2 delta = anchor - WaveBlueprintGeometry.CellCenter(cell, columns);
            if (Mathf.Abs(delta.x) <= .50001f && Mathf.Abs(delta.y) <= .50001f) return true;
        }
        return false;
    }

    static bool FitsFormation(WaveBlueprintPlan plan, WaveBlueprintPlacement placement, HashSet<int> allowed)
    {
        var source = placement.source.GetComponent<DirectedEnemySubWave>(); int count = source.GetSimulationEnemyCount();
        Vector3 center = Vector3.zero;
        for (int i = 0; i < count; i++) center += source.GetSimulationFormationPosition(i);
        center /= count;
        float cellWidth = plan.referenceBounds.width / plan.columns, cellHeight = plan.referenceBounds.height / plan.rows;
        Vector2 gridOrigin = plan.referenceBounds.min + Vector2.Scale(
            WaveBlueprintGeometry.Offset(placement.gridOffset), new Vector2(cellWidth, cellHeight));
        for (int i = 0; i < count; i++)
        {
            var prefab = source.GetConfiguredEnemyPrefabForSlot(i);
            Vector3 offset = source.GetSimulationFormationPosition(i) - center;
            if (!placement.orientation.IsIdentity) offset = placement.orientation.MapOffset(offset, new Vector2(cellWidth, cellHeight));
            Vector3 position = offset + placement.worldPosition;
            Vector3 min = position, max = position;
            foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.sprite == null || !renderer.enabled) continue;
                var bounds = renderer.sprite.bounds;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 local = new((corner & 1) == 0 ? bounds.min.x : bounds.max.x, (corner & 2) == 0 ? bounds.min.y : bounds.max.y, 0);
                    Vector3 world = renderer.transform.TransformPoint(local) - prefab.transform.position + position;
                    min = Vector3.Min(min, world); max = Vector3.Max(max, world);
                }
            }
            int minX = Mathf.FloorToInt((min.x - gridOrigin.x + .00001f) / cellWidth);
            int maxX = Mathf.FloorToInt((max.x - gridOrigin.x - .00001f) / cellWidth);
            int minY = Mathf.FloorToInt((min.y - gridOrigin.y + .00001f) / cellHeight);
            int maxY = Mathf.FloorToInt((max.y - gridOrigin.y - .00001f) / cellHeight);
            maxX = Mathf.Max(minX, maxX); maxY = Mathf.Max(minY, maxY);
            for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
                if (x < 0 || y < 0 || x >= plan.columns || y >= plan.rows || !allowed.Contains(y * plan.columns + x)) return false;
        }
        return true;
    }
}
