using System;
using System.Collections.Generic;
using UnityEngine;

public static class WaveBlueprintBinding
{
    public static List<string> Validate(WaveBlueprintPlan plan, bool requireSources)
    {
        var errors = new List<string>();
        if (plan == null) { errors.Add("No generated plan."); return errors; }
        if (requireSources) errors.AddRange(plan.errors);
        if (plan.columns <= 0 || plan.rows <= 0 || plan.referenceBounds.width <= 0 || plan.referenceBounds.height <= 0)
        { errors.Add("Generated plan has invalid reference geometry."); return errors; }
        var occupied = new HashSet<int>(); var ids = new HashSet<string>();
        foreach (var p in plan.placements)
        {
            string label = p.groupId + "/" + p.subgroupId;
            if (!ids.Add(label)) errors.Add(label + ": duplicate generated slot ID.");
            var own = new HashSet<int>();
            if (p.cells == null || p.cells.Length == 0) { errors.Add(label + ": empty generated mask."); continue; }
            foreach (int cell in p.cells)
                if (cell < 0 || cell >= plan.columns * plan.rows || !own.Add(cell) || !occupied.Add(cell))
                    errors.Add(label + ": invalid/overlapping generated mask.");
            if (!p.interval.IsValid || !float.IsFinite(p.startTime) || p.startTime < p.interval.min || p.startTime > p.interval.max)
                errors.Add(label + ": start time is outside its interval.");
            if (!float.IsFinite(p.anchor.x) || !float.IsFinite(p.anchor.y) || p.anchor.x < 0 || p.anchor.y < 0
                || p.anchor.x >= plan.columns || p.anchor.y >= plan.rows
                || !own.Contains(Mathf.FloorToInt(p.anchor.y) * plan.columns + Mathf.FloorToInt(p.anchor.x)))
                errors.Add(label + ": anchor is outside its mask.");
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
                    if (!reconstructed.SetEquals(own) || Vector2.Distance(p.footprintOrigin + p.localAnchor, p.anchor) > .0001f)
                        errors.Add(label + ": local footprint/Anchor differs from reserved cells.");
                }
            }
            if (p.source == null) { if (requireSources) errors.Add(label + ": no subwave assigned (geometry-only slot)."); continue; }
            if (!WaveCompositionLayout.TryValidateSource(p.source, out string reason)) { errors.Add(label + ": " + reason); continue; }
            if (!FitsFormation(plan, p, own)) errors.Add(label + ": authored formation/sprite bounds do not fit its mask. Assign compatible content or edit the mask; attacks were not modified.");
        }
        if (requireSources && plan.placements.Count == 0) errors.Add("Generated plan has no executable placements.");
        return errors;
    }
    static bool FitsFormation(WaveBlueprintPlan plan, WaveBlueprintPlacement placement, HashSet<int> allowed)
    {
        var source = placement.source.GetComponent<DirectedEnemySubWave>(); int count = source.GetSimulationEnemyCount();
        if (count <= 0) return false;
        Vector3 center = Vector3.zero;
        for (int i = 0; i < count; i++) center += source.GetSimulationFormationPosition(i);
        center /= count;
        float cellWidth = plan.referenceBounds.width / plan.columns, cellHeight = plan.referenceBounds.height / plan.rows;
        for (int i = 0; i < count; i++)
        {
            var prefab = source.GetConfiguredEnemyPrefabForSlot(i); if (prefab == null) return false;
            Vector3 position = source.GetSimulationFormationPosition(i) - center + placement.worldPosition;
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
            int minX = Mathf.FloorToInt((min.x - plan.referenceBounds.xMin + .00001f) / cellWidth);
            int maxX = Mathf.FloorToInt((max.x - plan.referenceBounds.xMin - .00001f) / cellWidth);
            int minY = Mathf.FloorToInt((min.y - plan.referenceBounds.yMin + .00001f) / cellHeight);
            int maxY = Mathf.FloorToInt((max.y - plan.referenceBounds.yMin - .00001f) / cellHeight);
            maxX = Mathf.Max(minX, maxX); maxY = Mathf.Max(minY, maxY);
            for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
                if (x < 0 || y < 0 || x >= plan.columns || y >= plan.rows || !allowed.Contains(y * plan.columns + x)) return false;
        }
        return true;
    }
}
