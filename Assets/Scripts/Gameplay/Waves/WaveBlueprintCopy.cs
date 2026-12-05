using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class WaveCompositionBlueprint
{
    public bool CanCopyFree(int target, int source)
    {
        // The walk is bounded even if an imported asset already contains a cycle.
        for (int i = 0; i < CellCount; i++)
        {
            if (source < 0 || source >= CellCount || source == target) return false;
            var cell = cells[source];
            if (cell.type != WaveBlueprintCellType.Free) return false;
            if (!cell.copy) return true;
            source = cell.sourceCell;
        }
        return false;
    }

    public bool CanCopyGroup(WaveBlueprintGroup target, WaveBlueprintGroup source, WaveBlueprintOrientation orientation)
        => TryGetGroupCopyGeometry(target, source, out var geometry) && geometry.Matches(orientation);

    public bool TryFindGroupCopyOrientation(WaveBlueprintGroup target, WaveBlueprintGroup source,
        WaveBlueprintOrientation preferred, out WaveBlueprintOrientation orientation)
    {
        orientation = default;
        if (!TryGetGroupCopyGeometry(target, source, out var geometry)) return false;
        if (geometry.Matches(preferred))
        {
            orientation = preferred;
            return true;
        }

        for (int rotation = 0; rotation < 4; rotation++)
        for (int mirrors = 0; mirrors < 4; mirrors++)
        {
            var candidate = new WaveBlueprintOrientation
            {
                mirrorX = (mirrors & 1) != 0,
                mirrorY = (mirrors & 2) != 0,
                rotation = (WaveBlueprintRotation)rotation
            };
            if (!geometry.Matches(candidate)) continue;
            orientation = candidate;
            return true;
        }
        return false;
    }

    internal bool TryGetGroupCopyGeometry(WaveBlueprintGroup target, WaveBlueprintGroup source, out GroupCopyGeometry geometry)
    {
        geometry = default;
        if (field == null || target == null || source == null || !CanFollowGroupCopy(target, source)) return false;
        var sourceCells = GroupCells(source.id);
        var targetCells = GroupCells(target.id);
        if (sourceCells.Count == 0 || sourceCells.Count != targetCells.Count) return false;
        geometry = new GroupCopyGeometry(field, sourceCells, targetCells, source.gridOffset, target.gridOffset);
        return true;
    }

    private bool CanFollowGroupCopy(WaveBlueprintGroup target, WaveBlueprintGroup source)
    {
        for (int i = 0; i < groups.Count && source != null; i++)
        {
            if (source.id == target.id) return false;
            if (!source.copy) return true;
            source = FindGroup(source.sourceGroupId);
        }
        return false;
    }

    internal readonly struct GroupCopyGeometry
    {
        private readonly WaveCompositionField field;
        private readonly List<int> sourceCells;
        private readonly HashSet<int> targetCells;
        private readonly WaveBlueprintGridOffset sourceOffset, targetOffset;
        internal readonly Vector2 From, To;

        internal GroupCopyGeometry(WaveCompositionField field, List<int> source, List<int> target,
            WaveBlueprintGridOffset sourceOffset, WaveBlueprintGridOffset targetOffset)
        {
            this.field = field;
            sourceCells = source;
            targetCells = new HashSet<int>(target);
            this.sourceOffset = sourceOffset;
            this.targetOffset = targetOffset;
            // The two bounds centers are local origins. MapCell removes the target's offset before indexing.
            From = WaveBlueprintGeometry.BoundsCenter(source, field.Columns, sourceOffset);
            To = WaveBlueprintGeometry.BoundsCenter(target, field.Columns, targetOffset);
        }

        internal bool Matches(WaveBlueprintOrientation orientation)
        {
            if (!orientation.IsValid) return false;
            foreach (int cell in sourceCells)
                if (!targetCells.Contains(WaveBlueprintGeometry.MapCell(cell, field.Columns, field.Rows, From, To,
                    orientation, sourceOffset, targetOffset))) return false;
            return true;
        }
    }
}

public static partial class WaveBlueprintGenerator
{
    static void ApplyCopies(WaveCompositionBlueprint blueprint, WaveBlueprintPlan plan)
    {
        var field = blueprint.Field;
        var linked = new Dictionary<string, List<WaveBlueprintPlacement>>(StringComparer.Ordinal);
        var free = new Dictionary<int, WaveBlueprintPlacement>();
        foreach (var p in plan.placements)
        {
            if (blueprint.GetCell(p.cells[0]).type == WaveBlueprintCellType.Free)
                foreach (int cell in p.cells) free.Add(cell, p);
            else
            {
                if (!linked.TryGetValue(p.groupId, out var placements))
                    linked.Add(p.groupId, placements = new List<WaveBlueprintPlacement>());
                placements.Add(p);
            }
        }

        foreach (var group in blueprint.Groups)
            if (group.copy) ResolveGroup(group);
        for (int i = 0; i < blueprint.CellCount; i++)
            if (blueprint.GetCell(i).copy) ResolveFree(i);

        List<WaveBlueprintPlacement> ResolveGroup(WaveBlueprintGroup group)
        {
            if (linked.TryGetValue(group.id, out var placements)) return placements;
            linked.Add(group.id, placements = new List<WaveBlueprintPlacement>());
            if (!group.copy) return placements;
            var source = blueprint.FindGroup(group.sourceGroupId);
            if (!blueprint.TryGetGroupCopyGeometry(group, source, out var geometry) || !geometry.Matches(group.orientation))
            {
                plan.errors.Add($"Group {group.displayName}: cannot map the source to its target cells.");
                return placements;
            }
            var sourcePlacements = ResolveGroup(source);
            plan.processingOrder.Add(group.id);
            foreach (var original in sourcePlacements)
            {
                var copy = CopyPlacement(original, group.id, geometry.From, geometry.To, group.orientation, field, group.gridOffset);
                placements.Add(copy);
                plan.placements.Add(copy);
            }
            return placements;
        }

        WaveBlueprintPlacement ResolveFree(int target)
        {
            if (free.TryGetValue(target, out var placement)) return placement;
            var cell = blueprint.GetCell(target);
            if (!cell.copy) return null;
            var original = ResolveFree(cell.sourceCell);
            if (original == null) { free.Add(target, null); return null; }

            Vector2 from = WaveBlueprintGeometry.CellCenter(cell.sourceCell, field.Columns, original.gridOffset);
            Vector2 to = WaveBlueprintGeometry.CellCenter(target, field.Columns, cell.gridOffset);
            Vector2 xAxis = cell.orientation.Apply(Vector2.right), yAxis = cell.orientation.Apply(Vector2.up);
            // A subwave is indivisible. Every cell of its transformed footprint must participate.
            foreach (int sourceCell in original.cells)
            {
                int destination = WaveBlueprintGeometry.MapCell(sourceCell, field.Columns, field.Rows, from, to, cell.orientation,
                    original.gridOffset, cell.gridOffset);
                if (destination >= 0 && !free.ContainsKey(destination))
                {
                    var other = blueprint.GetCell(destination);
                    if (other.copy && other.sourceCell == sourceCell && other.gridOffset == cell.gridOffset
                        && other.orientation.Apply(Vector2.right) == xAxis && other.orientation.Apply(Vector2.up) == yAxis)
                        continue;
                }
                plan.errors.Add($"Free copy at {Coordinates(target)}: map the entire source footprint with the same transformation; expected a copy of {Coordinates(sourceCell)}.");
                free.Add(target, null);
                return null;
            }
            var copy = CopyPlacement(original, "free-copy-" + target, from, to, cell.orientation, field, cell.gridOffset);
            foreach (int destination in copy.cells) free.Add(destination, copy);
            plan.processingOrder.Add(copy.groupId);
            plan.placements.Add(copy);
            return copy;
        }

        string Coordinates(int cell) => $"({cell % field.Columns}, {cell / field.Columns})";
    }

    static WaveBlueprintPlacement CopyPlacement(WaveBlueprintPlacement source, string group, Vector2 from, Vector2 to,
        WaveBlueprintOrientation orientation, WaveCompositionField field, WaveBlueprintGridOffset targetOffset)
    {
        Vector2 MapPoint(Vector2 point) => to + orientation.Apply(point - from);

        var cells = new int[source.cells.Length];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = WaveBlueprintGeometry.MapCell(source.cells[i], field.Columns, field.Rows, from, to, orientation,
                source.gridOffset, targetOffset);
        Array.Sort(cells);
        Vector2 anchor = MapPoint(source.anchor);
        var copy = new WaveBlueprintPlacement
        {
            groupId = group, subgroupId = source.subgroupId, maskId = source.maskId, cells = cells,
            anchor = anchor, gridOffset = targetOffset, orientation = source.orientation.Then(orientation),
            copiedSeedKey = source.copiedSeedKey ?? source.groupId + "/" + source.subgroupId,
            interval = source.interval, startTime = source.startTime, manual = source.manual, source = source.source,
            budgetCost = source.budgetCost,
            sourceContentId = source.sourceContentId, sourceVersion = source.sourceVersion, sourceDisplayName = source.sourceDisplayName
        };
        if (source.localFootprint != null)
        {
            // Origins and anchors are edge coordinates. Footprint entries address cell centers.
            Vector2 origin = MapPoint(source.footprintOrigin + WaveBlueprintGeometry.Offset(source.gridOffset));
            origin -= WaveBlueprintGeometry.Offset(targetOffset);
            copy.footprintOrigin = Vector2Int.RoundToInt(origin);
            copy.localAnchor = anchor - WaveBlueprintGeometry.Offset(targetOffset) - origin;
            copy.localFootprint = new Vector2Int[cells.Length];
            for (int i = 0; i < cells.Length; i++)
                copy.localFootprint[i] = new Vector2Int(cells[i] % field.Columns, cells[i] / field.Columns) - copy.footprintOrigin;
        }
        return copy;
    }
}
