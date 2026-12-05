using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class WaveCompositionBlueprint
{
    internal string ValidateBudget(int budget)
    {
        if (SourceMode != WaveBlueprintSourceMode.Catalog)
            return "Budget generation requires Catalog content mode.";
        if (MinBudget < 0 || MaxBudget < MinBudget || !float.IsFinite(SelectionWeight) || SelectionWeight < 0f)
            return "Set a nonnegative, ordered budget range and a finite, nonnegative Blueprint Selection Weight.";
        if (budget < MinBudget || budget > MaxBudget)
            return $"Allocated budget must be between {MinBudget} and {MaxBudget}.";
        if (!float.IsFinite(MinimumBudgetUtilization) || MinimumBudgetUtilization < 0f
            || MinimumBudgetUtilization > 1f || MaximumGenerationAttempts < 1)
            return "Set Minimum Budget Utilization between 0 and 1 and Maximum Generation Attempts to at least 1.";
        return null;
    }

    public List<string> Validate()
    {
        var errors = new List<string>();
        if (field == null) { errors.Add("Blueprint: assign a reference field."); return errors; }
        if (groups == null || freeOverrides == null) { errors.Add("Blueprint: missing group/override collections."); return errors; }
        if (field.Columns != WaveCompositionField.DefaultColumns || field.Rows != WaveCompositionField.DefaultRows || CellCount != field.CellCount)
        { errors.Add($"Blueprint: requires a {WaveCompositionField.DefaultColumns} × {WaveCompositionField.DefaultRows} matrix."); return errors; }
        if (!float.IsFinite(field.CellSize.x) || !float.IsFinite(field.CellSize.y) || field.CellSize.x <= 0 || field.CellSize.y <= 0 || !float.IsFinite(field.Bounds.center.x) || !float.IsFinite(field.Bounds.center.y))
            errors.Add("Reference field: invalid world bounds.");
        if (string.IsNullOrWhiteSpace(blueprintId) || version < 1) errors.Add("Blueprint: missing ID or invalid version.");
        if (!Enum.IsDefined(typeof(WaveBlueprintSourceMode), sourceMode)) errors.Add("Unknown source mode.");
        if (sourceMode == WaveBlueprintSourceMode.Catalog)
        { if (catalog == null) errors.Add("Catalog mode requires a Subwave Catalog."); else errors.AddRange(catalog.ValidateIdentity()); }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group == null) { errors.Add("Blueprint: null group."); continue; }
            string label = "Group " + group.displayName + " [" + group.id + "]";
            if (string.IsNullOrWhiteSpace(group.id) || !ids.Add(group.id)) errors.Add(label + ": duplicate/empty ID.");
            var area = GroupCells(group.id);
            if (area.Count == 0 || WaveBlueprintGeometry.Components(area, field.Columns, field.Rows).Count != 1)
                errors.Add(label + ": area must be nonempty and connected by four directions. Split it explicitly or reconnect cells.");
            if (group.copy)
            {
                if (!CanCopyGroup(group, FindGroup(group.sourceGroupId), group.orientation))
                    errors.Add(label + ": select a Linked source with a matching transformed shape and no circular references.");
                continue;
            }
            if (!Enum.IsDefined(typeof(WaveBlueprintPartitionMode), group.mode)) errors.Add(label + ": unknown partition mode.");
            ValidateSettings(group.settings, label, errors);
            if (group.mode != WaveBlueprintPartitionMode.ManualPartition) continue;
            if (group.subgroups == null) { errors.Add(label + ": missing subgroup collection."); continue; }
            var subIds = new HashSet<string>(StringComparer.Ordinal); var occupied = new HashSet<int>();
            foreach (var sub in group.subgroups)
            {
                if (sub == null) { errors.Add(label + ": null subgroup."); continue; }
                string name = label + "/" + sub.id;
                if (sub.cells == null) { errors.Add(name + ": missing cell mask."); continue; }
                if (string.IsNullOrWhiteSpace(sub.id) || !subIds.Add(sub.id)) errors.Add(name + ": duplicate/empty subgroup ID.");
                if (sub.parentGroupId != group.id) errors.Add(name + ": wrong parent group ID.");
                if (!sub.inheritTime && !sub.spawnTime.IsValid) errors.Add(name + ": invalid spawn interval.");
                var own = new HashSet<int>();
                foreach (int index in sub.cells)
                {
                    if (index < 0 || index >= CellCount || !area.Contains(index)) errors.Add(name + ": cell " + index + " is outside parent.");
                    if (!own.Add(index) || !occupied.Add(index)) errors.Add(name + ": overlapping/repeated cell " + index + ".");
                }
                if (own.Count == 0 || WaveBlueprintGeometry.Components(sub.cells, field.Columns, field.Rows).Count != 1)
                    errors.Add(name + ": mask must be nonempty and four-connected.");
                if (!float.IsFinite(sub.anchor.x) || !float.IsFinite(sub.anchor.y) || sub.anchor.x < 0 || sub.anchor.y < 0
                    || sub.anchor.x >= field.Columns || sub.anchor.y >= field.Rows
                    || !own.Contains(Mathf.FloorToInt(sub.anchor.y) * field.Columns + Mathf.FloorToInt(sub.anchor.x)))
                    errors.Add(name + ": anchor must lie inside the subgroup mask.");
                if (sourceMode == WaveBlueprintSourceMode.LegacyPrototype) ValidateSource(sub.source, sub.sourceVersion, name, errors);
                else
                {
                    if (!Enum.IsDefined(typeof(SubwaveSelectionMode), sub.selectionMode)) errors.Add(name + ": unknown selection mode.");
                    if (sub.selectionMode == SubwaveSelectionMode.FixedSource && sub.fixedSource == null) errors.Add(name + ": Fixed Source is missing.");
                    if ((sub.allowedSizes & ~SubwaveSizeCategories.All) != 0) errors.Add(name + ": invalid allowed sizes.");
                }
            }
            if (group.settings != null && (group.subgroups.Count < group.settings.minSubwaves
                || group.settings.maxSubwaves > 0 && group.subgroups.Count > group.settings.maxSubwaves))
                errors.Add(label + ": manual subgroup count violates Min/Max Subwaves.");
        }
        var occupiedSquares = new HashSet<Vector2Int>();
        for (int i = 0; i < CellCount; i++)
        {
            var cell = cells[i];
            if (!Enum.IsDefined(typeof(WaveBlueprintCellType), cell.type)) errors.Add("Cell " + i + ": invalid type.");
            if (cell.type == WaveBlueprintCellType.Linked && !ids.Contains(cell.groupId ?? "")) errors.Add("Cell " + i + ": unknown GroupId.");
            if (cell.type != WaveBlueprintCellType.Linked && !string.IsNullOrEmpty(cell.groupId)) errors.Add("Cell " + i + ": stale group membership.");
            if (cell.type != WaveBlueprintCellType.Empty
                && !WaveBlueprintGeometry.ReserveCell(i, field.Columns, field.Rows, GetGridOffset(i), occupiedSquares))
                errors.Add($"Cell ({i % field.Columns}, {i / field.Columns}): footprint overlaps another cell or leaves the matrix.");
            if (cell.copy && (cell.type != WaveBlueprintCellType.Free || !cell.orientation.IsValid || !CanCopyFree(i, cell.sourceCell)))
                errors.Add("Cell " + i + ": select another Free source without circular references and use a valid rotation.");
        }
        ValidateSettings(freeSettings, "Free defaults", errors);
        var regions = FreeRegions(); var regionOverrides = new HashSet<string>();
        foreach (var settings in freeOverrides)
        {
            if (settings == null) { errors.Add("Free: null region override."); continue; }
            if (!regionOverrides.Add(settings.regionId ?? "")) errors.Add("Free: duplicate region override " + settings.regionId);
            bool matches = false;
            foreach (var region in regions)
                if (settings.exactCells != null && WaveBlueprintGeometry.RegionId(region) == settings.regionId && WaveBlueprintGeometry.Same(region, settings.exactCells)) matches = true;
            if (!matches) errors.Add("Free region " + settings.regionId + ": geometry changed. Reassign or remove its override explicitly.");
            ValidateSettings(settings.settings, settings.regionId, errors);
        }
        return errors;
    }
    static void ValidateSource(GameObject source, int version, string label, List<string> errors)
    {
        if (version < 1) errors.Add(label + ": source version must be positive.");
        if (source != null && !WaveCompositionLayout.TryValidateSource(source, out string error)) errors.Add(label + ": " + error);
    }
    void ValidateSettings(WaveBlueprintFillSettings settings, string label, List<string> errors)
    {
        if (settings == null) { errors.Add(label + ": missing fill settings."); return; }
        if (!settings.spawnTime.IsValid) errors.Add(label + ": spawn time must be finite, nonnegative and Min <= Max.");
        if (settings.minSubwaves < 0 || settings.maxSubwaves < 0 || settings.maxSubwaves > 0 && settings.minSubwaves > settings.maxSubwaves)
            errors.Add(label + ": invalid Min/Max Subwaves.");
        if (settings.maximumAttempts < 1 || settings.maximumAttempts > 100000) errors.Add(label + ": Maximum Attempts must be 1..100000.");
        if (sourceMode == WaveBlueprintSourceMode.Catalog)
        {
            if ((settings.allowedSizes & ~SubwaveSizeCategories.All) != 0 || settings.allowedContentIds == null) errors.Add(label + ": invalid catalog filters.");
            return;
        }
        if (settings.masks == null || settings.masks.Count > 64) { errors.Add(label + ": invalid prototype mask list (maximum 64)."); return; }
        foreach (var mask in settings.masks)
        {
            if (mask == null || mask.cells == null || mask.cells.Length == 0 || mask.cells.Length > field.CellCount)
            { errors.Add(label + ": empty/oversized prototype mask."); continue; }
            var cells = new HashSet<Vector2Int>();
            foreach (var p in mask.cells)
                if (p.x < 0 || p.y < 0 || p.x >= field.Columns || p.y >= field.Rows || !cells.Add(p)) errors.Add(label + ": invalid/duplicate local mask cell.");
        }
        ValidateSource(settings.source, settings.sourceVersion, label, errors);
    }
}
