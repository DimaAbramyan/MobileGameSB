using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class WaveBlueprintGenerator
{
    // The catalog still owns candidate geometry and transforms. This pass chooses
    // which of those candidates may spend the shared composition budget.
    private sealed class BudgetCatalogFill
    {
        private const long Unavailable = 1L << 50;
        private readonly WaveCompositionBlueprint blueprint;
        private readonly WaveBlueprintPlan plan;
        private readonly WaveContentRepetition repetition;
        private readonly Dictionary<string, int> localSubwaves = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> localMasks = new(StringComparer.Ordinal);
        private readonly List<Area> areas = new();
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> linkedCopies = new(StringComparer.Ordinal);
        private readonly HashSet<int> freeCopySources = new();
        private readonly Dictionary<CatalogCandidate, long> costs = new();
        private long[] reservedAfter;
        private int remaining, freeCount, freeLimit, localPlacementCount;
        private string unmetArea;
        private bool UseRepetition => repetition?.Enabled == true;
        private bool ReorderRequired => UseRepetition && (repetition.HasUsage || localPlacementCount > 0);

        private sealed class Area
        {
            public string id;
            public WaveBlueprintFillSettings settings;
            public bool free, manual;
            public int cellCount, limit, attempts;
            public readonly List<Slot> slots = new();
            public readonly HashSet<int> occupied = new();
            public readonly List<(Slot slot, CatalogCandidate candidate)> selected = new();

            public bool RequiresFull => !settings.leaveUnused && !settings.allowPartial;
            public bool Complete => selected.Count >= settings.minSubwaves
                && (!RequiresFull || occupied.Count == cellCount);
        }

        private sealed class Slot
        {
            public WaveBlueprintSubgroup subgroup;
            public bool required;
            public List<CatalogCandidate> candidates;
            public long cheapest = Unavailable;
            public int largest;
        }

        public BudgetCatalogFill(WaveCompositionBlueprint blueprint, WaveBlueprintPlan plan, WaveContentRepetition repetition)
        {
            this.blueprint = blueprint;
            this.plan = plan;
            this.repetition = repetition;
            remaining = plan.allocatedBudget;
            freeLimit = blueprint.FreeSettings.maxSubwaves > 0 ? blueprint.FreeSettings.maxSubwaves : blueprint.CellCount;
        }

        public void Generate(List<SubwaveDefinition> definitions, List<WaveBlueprintGroup> groups,
            Dictionary<string, List<CatalogCandidate>> candidatesByGroup)
        {
            foreach (var group in blueprint.Groups)
            {
                if (!group.copy) continue;
                var root = group;
                while (root.copy) root = blueprint.FindGroup(root.sourceGroupId);
                Increment(linkedCopies, root.id, 1);
            }
            for (int i = 0; i < blueprint.CellCount; i++)
                if (blueprint.GetCell(i).copy) freeCopySources.Add(blueprint.GetCell(i).sourceCell);

            foreach (var group in groups)
            {
                var area = NewArea(group.id, group.settings, blueprint.GroupCells(group.id).Count);
                area.manual = group.mode == WaveBlueprintPartitionMode.ManualPartition;
                if (!area.manual) AddSlot(area, candidatesByGroup[group.id]);
                else foreach (var sub in OrderedSubgroups(group))
                {
                    bool fixedSource = sub.selectionMode == SubwaveSelectionMode.FixedSource;
                    AddSlot(area, CatalogCandidates(definitions, sub.cells, group.settings, blueprint.Field, sub.allowedSizes,
                        fixedSource ? sub.fixedSource : null, sub.allowedRoles, useBudget: true), sub, fixedSource || !group.settings.allowPartial);
                }
            }
            foreach (var region in blueprint.FreeRegions())
            {
                string id = WaveBlueprintGeometry.RegionId(region);
                var settings = FreeFillSettings(blueprint, id);
                var area = NewArea(id, settings, region.Count);
                area.free = true;
                AddSlot(area, CatalogCandidates(definitions, region, settings, blueprint.Field, useBudget: true));
            }

            reservedAfter = new long[areas.Count + 1];
            for (int i = areas.Count - 1; i >= 0; i--)
                reservedAfter[i] = reservedAfter[i + 1] + CostFloor(areas[i], 0);

            if (!SearchArea(0))
            {
                string reason = areas.Exists(area => area.attempts == 0)
                    ? "The placement search reached Maximum Attempts."
                    : "The budget, available footprints, or instance limits cannot satisfy the required placements.";
                plan.errors.Add($"Budget generation failed ({unmetArea}): {reason}");
                return;
            }

            foreach (var area in areas)
            {
                FillOptional(area);
                plan.processingOrder.Add(area.id);
                int index = 0;
                foreach (var (slot, candidate) in area.selected)
                {
                    var sub = slot.subgroup;
                    string id = sub != null ? sub.id : "auto-" + index++;
                    AddCatalog(plan, blueprint.Field, area.id, id, candidate,
                        sub != null && !sub.inheritTime ? sub.spawnTime : area.settings.spawnTime, sub != null);
                    if (repetition != null) plan.placements[^1].maskId = repetition.MaskId(candidate.definition);
                }
                if (!area.settings.leaveUnused && area.occupied.Count != area.cellCount)
                    plan.warnings.Add($"{area.id}: {area.cellCount - area.occupied.Count} cells left unused.");
            }
        }

        private Area NewArea(string id, WaveBlueprintFillSettings settings, int cellCount)
        {
            var area = new Area { id = id, settings = settings, cellCount = cellCount,
                limit = settings.maxSubwaves > 0 ? settings.maxSubwaves : cellCount, attempts = settings.maximumAttempts };
            areas.Add(area);
            return area;
        }

        private void AddSlot(Area area, List<CatalogCandidate> candidates, WaveBlueprintSubgroup sub = null, bool required = false)
        {
            var slot = new Slot { subgroup = sub, required = required };
            var available = new List<CatalogCandidate>();
            foreach (var candidate in candidates)
            {
                long cost = PlacementCost(area, candidate);
                if (cost > plan.allocatedBudget) continue;
                costs.Add(candidate, cost);
                available.Add(candidate);
                slot.cheapest = Math.Min(slot.cheapest, cost);
                slot.largest = Math.Max(slot.largest, candidate.cells.Length);
            }
            slot.candidates = WeightedOrder(available, BudgetStream(area.id + "/" + sub?.id + "/budget"));
            area.slots.Add(slot);
        }

        private long PlacementCost(Area area, CatalogCandidate candidate)
        {
            if (!area.free)
                return (long)candidate.definition.BudgetCost * (1 + (linkedCopies.TryGetValue(area.id, out int copies) ? copies : 0));
            if (freeCopySources.Count == 0 || !Array.Exists(candidate.cells, freeCopySources.Contains))
                return candidate.definition.BudgetCost;

            // Free links can copy only part of an authored region. Run the same
            // copy traversal on this footprint alone to price all of its descendants.
            var single = new WaveBlueprintPlan();
            var offset = blueprint.GetGridOffset(candidate.cells[0]);
            single.placements.Add(new WaveBlueprintPlacement { groupId = area.id, subgroupId = "budget",
                cells = candidate.cells, gridOffset = offset,
                anchor = candidate.origin + candidate.definition.Anchor + WaveBlueprintGeometry.Offset(offset) });
            ApplyCopies(blueprint, single);
            return single.IsValid ? (long)candidate.definition.BudgetCost * single.placements.Count : Unavailable;
        }

        private static long CostFloor(Area area, int firstSlot)
        {
            if (area.settings.minSubwaves > area.limit) return Unavailable;
            if (!area.manual)
            {
                var slot = area.slots[0];
                int deficit = Math.Max(0, area.settings.minSubwaves - area.selected.Count);
                int uncovered = area.cellCount - area.occupied.Count;
                if (area.RequiresFull && uncovered > 0)
                    deficit = Math.Max(deficit, (uncovered + Math.Max(1, slot.largest) - 1) / Math.Max(1, slot.largest));
                return deficit == 0 ? 0 : slot.cheapest == Unavailable ? Unavailable : deficit * slot.cheapest;
            }
            long mandatory = 0, optional = Unavailable;
            int mandatoryCount = 0;
            for (int i = firstSlot; i < area.slots.Count; i++)
            {
                var slot = area.slots[i];
                if (slot.required)
                {
                    if (slot.cheapest == Unavailable) return Unavailable;
                    mandatory += slot.cheapest;
                    mandatoryCount++;
                }
                else optional = Math.Min(optional, slot.cheapest);
            }
            int extra = Math.Max(0, area.settings.minSubwaves - area.selected.Count - mandatoryCount);
            return extra == 0 ? mandatory : optional == Unavailable ? Unavailable : mandatory + extra * optional;
        }

        private bool SearchArea(int index)
        {
            if (index == areas.Count) return true;
            var area = areas[index];
            unmetArea = area.id;
            return area.manual ? SearchManual(area, index, 0) : SearchAuto(area, index, 0);
        }

        private bool SearchAuto(Area area, int index, int firstCandidate, List<CatalogCandidate> candidates = null)
        {
            if (remaining < reservedAfter[index + 1] + CostFloor(area, 0)) return false;
            if (area.Complete) return SearchArea(index + 1);
            if (!HasCapacity(area)) return false;
            var slot = area.slots[0];
            candidates ??= slot.candidates;
            if (ReorderRequired && HasDefinitionChoice(candidates, firstCandidate))
            {
                candidates = WeightedOrder(candidates.GetRange(firstCandidate, candidates.Count - firstCandidate),
                    BudgetStream(area.id + "/required/" + area.selected.Count), useRepetition: true);
                firstCandidate = 0;
            }
            for (int i = firstCandidate; i < candidates.Count && area.attempts > 0; i++)
            {
                area.attempts--;
                var candidate = candidates[i];
                if (!CanSelect(area, candidate, reservedAfter[index + 1])) continue;
                Select(area, slot, candidate);
                if (SearchAuto(area, index, i + 1, candidates)) return true;
                RemoveLast(area);
            }
            return false;
        }

        private bool SearchManual(Area area, int index, int slotIndex)
        {
            if (remaining < reservedAfter[index + 1] + CostFloor(area, slotIndex)) return false;
            if (slotIndex == area.slots.Count) return area.Complete && SearchArea(index + 1);
            var slot = area.slots[slotIndex];
            if (!slot.required && area.Complete) return SearchManual(area, index, slotIndex + 1);
            if (HasCapacity(area))
                foreach (var candidate in ReorderRequired && HasDefinitionChoice(slot.candidates, 0)
                    ? WeightedOrder(slot.candidates, BudgetStream(area.id + "/" + slot.subgroup.id + "/required"), useRepetition: true)
                    : slot.candidates)
                {
                    if (area.attempts == 0) break;
                    area.attempts--;
                    if (!CanSelect(area, candidate, reservedAfter[index + 1])) continue;
                    Select(area, slot, candidate);
                    if (SearchManual(area, index, slotIndex + 1)) return true;
                    RemoveLast(area);
                }
            return !slot.required && SearchManual(area, index, slotIndex + 1);
        }

        private void FillOptional(Area area)
        {
            var random = BudgetStream(area.id + "/optional-budget");
            foreach (var slot in area.slots)
            {
                if (area.manual && area.selected.Exists(item => item.slot == slot)) continue;
                while (HasCapacity(area) && remaining > 0)
                {
                    var eligible = new List<CatalogCandidate>();
                    foreach (var candidate in slot.candidates)
                        if (CanSelect(area, candidate, 0)) eligible.Add(candidate);
                    if (eligible.Count == 0) break;
                    Select(area, slot, WeightedOrder(eligible, random, useRepetition: UseRepetition)[0]);
                    if (area.manual) break;
                }
            }
        }

        private bool HasCapacity(Area area) => area.selected.Count < area.limit && (!area.free || freeCount < freeLimit);

        private bool CanSelect(Area area, CatalogCandidate candidate, long reserve)
        {
            if (costs[candidate] + reserve > remaining || !UnderCap(candidate.definition, counts)) return false;
            foreach (int cell in candidate.cells)
                if (area.occupied.Contains(cell)) return false;
            return true;
        }

        private void Select(Area area, Slot slot, CatalogCandidate candidate)
        {
            area.selected.Add((slot, candidate));
            foreach (int cell in candidate.cells) area.occupied.Add(cell);
            Increment(counts, candidate.definition.ContentId, 1);
            CountRepetition(candidate, 1);
            remaining -= (int)costs[candidate];
            if (area.free) freeCount++;
        }

        private void RemoveLast(Area area)
        {
            var candidate = area.selected[area.selected.Count - 1].candidate;
            area.selected.RemoveAt(area.selected.Count - 1);
            foreach (int cell in candidate.cells) area.occupied.Remove(cell);
            Increment(counts, candidate.definition.ContentId, -1);
            CountRepetition(candidate, -1);
            remaining += (int)costs[candidate];
            if (area.free) freeCount--;
        }

        private Stream BudgetStream(string key)
        {
            // Mix nearby seeds before taking the first weighted draw. The legacy
            // placement and spawn-time streams keep their original sequences.
            unchecked
            {
                uint seed = (uint)plan.seed;
                seed = (seed ^ (seed >> 16)) * 0x85EBCA6Bu;
                seed = (seed ^ (seed >> 13)) * 0xC2B2AE35u;
                return new Stream((int)(seed ^ (seed >> 16)), key);
            }
        }

        private void CountRepetition(CatalogCandidate candidate, int direction)
        {
            if (!UseRepetition) return;
            localPlacementCount += direction;
            int instances = (int)(costs[candidate] / candidate.definition.BudgetCost) * direction;
            Increment(localSubwaves, candidate.definition.ContentId, instances);
            Increment(localMasks, repetition.MaskId(candidate.definition), instances);
        }

        private static bool HasDefinitionChoice(List<CatalogCandidate> candidates, int first)
        {
            for (int i = first + 1; i < candidates.Count; i++)
                if (candidates[i].definition != candidates[first].definition) return true;
            return false;
        }

        private List<CatalogCandidate> WeightedOrder(List<CatalogCandidate> candidates, Stream random, bool useRepetition = false)
        {
            var byDefinition = new Dictionary<SubwaveDefinition, List<CatalogCandidate>>();
            var definitions = new List<SubwaveDefinition>();
            foreach (var candidate in candidates)
            {
                if (!byDefinition.TryGetValue(candidate.definition, out var positions))
                {
                    byDefinition.Add(candidate.definition, positions = new List<CatalogCandidate>());
                    definitions.Add(candidate.definition);
                }
                positions.Add(candidate);
            }
            // One weighted draw per definition prevents a larger count of legal origins
            // from implicitly increasing Selection Weight.
            definitions.Sort((a, b) => string.CompareOrdinal(a.ContentId, b.ContentId));
            var order = new List<(SubwaveDefinition definition, double priority)>(definitions.Count);
            foreach (var definition in definitions)
            {
                double weight = definition.SelectionWeight > 0f ? definition.SelectionWeight : 1f;
                double draw = -Math.Log(1.0 - random.Unit());
                if (!useRepetition) { order.Add((definition, draw / weight)); continue; }
                string mask = repetition.MaskId(definition);
                localSubwaves.TryGetValue(definition.ContentId, out int subwaveCount);
                localMasks.TryGetValue(mask, out int maskCount);
                // Logarithmic priorities preserve eligibility even when repeated weights underflow.
                double logWeight = Math.Log(weight)
                    + (subwaveCount + repetition.SubwaveUses(definition.ContentId)) * Math.Log(repetition.SubwaveMultiplier)
                    + (maskCount + repetition.MaskUses(mask)) * Math.Log(repetition.MaskMultiplier);
                order.Add((definition, Math.Log(Math.Max(draw, double.Epsilon)) - logWeight));
            }
            order.Sort((a, b) =>
            {
                int priority = a.priority.CompareTo(b.priority);
                return priority != 0 ? priority : string.CompareOrdinal(a.definition.ContentId, b.definition.ContentId);
            });

            var result = new List<CatalogCandidate>(candidates.Count);
            foreach (var (definition, _) in order)
            {
                var positions = byDefinition[definition];
                random.Shuffle(positions);
                result.AddRange(positions);
            }
            return result;
        }
    }
}
