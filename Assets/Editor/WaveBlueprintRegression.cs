using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class WaveBlueprintRegression
{
    static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    static WaveCompositionField Field => AssetDatabase.LoadAssetAtPath<WaveCompositionField>(WaveBlueprintDemoAssets.Folder + "/ReferenceField.asset");
    static WaveCompositionBlueprint Empty()
    { var blueprint = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); blueprint.Initialize(Field); return blueprint; }
    static void Valid(WaveCompositionBlueprint blueprint) => Check(blueprint.Validate().Count == 0, string.Join("\n", blueprint.Validate()));
    static void Invalid(WaveCompositionBlueprint blueprint) => Check(blueprint.Validate().Count > 0, "Invalid blueprint accepted");
    public static void MatrixAndCellSerialization()
    {
        var b = Empty(); var restored = Empty();
        try
        {
            Check(b.CellCount == 200 && b.Field.Columns == 10 && b.Field.Rows == 20, "Wrong matrix dimensions");
            for (int i = 0; i < b.CellCount; i++) Check(b.GetCell(i).type == WaveBlueprintCellType.Empty, "New cell is not Empty");
            var g = b.AddGroup("Stable group"); b.SetCell(0, WaveBlueprintCellType.Free); b.SetCell(1, WaveBlueprintCellType.Linked, g.id);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(b), restored);
            Check(restored.GetCell(0).type == WaveBlueprintCellType.Free && restored.GetCell(1).groupId == g.id, "Cells/groups did not roundtrip");
            b.SetCell(1, WaveBlueprintCellType.Empty); Check(string.IsNullOrEmpty(b.GetCell(1).groupId), "Old group membership survived erase");
        }
        finally { Object.DestroyImmediate(b); Object.DestroyImmediate(restored); }
    }
    public static void HalfCellOffsets()
    {
        var b = Empty(); var restored = Empty();
        try
        {
            var odd = b.AddGroup("Odd");
            var even = b.AddGroup("Even");
            var mirror = b.AddGroup("Mirror");
            WaveBlueprintDemoAssets.PaintRect(b, 3, 5, 3, 3, WaveBlueprintCellType.Linked, odd.id);
            WaveBlueprintDemoAssets.PaintRect(b, 0, 5, 2, 2, WaveBlueprintCellType.Linked, even.id);
            WaveBlueprintDemoAssets.PaintRect(b, 7, 5, 2, 2, WaveBlueprintCellType.Linked, mirror.id);
            odd.settings.masks.Add(new WaveBlueprintMask {
                cells = SubwaveCatalogDemoAssets.Rectangle(0, 0, 3, 3).ToArray() });
            var both = WaveBlueprintGridOffset.X | WaveBlueprintGridOffset.Y;
            var original = WaveBlueprintGenerator.Generate(b, 5).placements.Find(p => p.groupId == even.id);
            Check(b.TrySetGroupOffset(even, both) && b.TrySetGroupOffset(mirror, both), "Empty gap was rejected");
            mirror.copy = true;
            mirror.sourceGroupId = even.id;
            mirror.orientation = new WaveBlueprintOrientation { mirrorX = true, mirrorY = true };
            b.FreeSettings.masks.Add(new WaveBlueprintMask { cells = new[] { Vector2Int.zero, Vector2Int.up } });
            b.SetCell(112, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.X);
            b.SetCell(122, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.X);
            b.SetCell(115, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.Y);
            b.SetCell(116, WaveBlueprintCellType.Free, gridOffset: WaveBlueprintGridOffset.Y);
            var rotation = new WaveBlueprintOrientation { rotation = WaveBlueprintRotation.Degrees90 };
            Check(WaveBlueprintGeometry.TransformOffset(WaveBlueprintGridOffset.X, rotation) == WaveBlueprintGridOffset.Y,
                "Quarter turn must exchange offset axes");
            b.SetFreeCopy(116, true, 112, rotation);
            b.SetFreeCopy(115, true, 122, rotation);

            var plan = WaveBlueprintGenerator.Generate(b, 5);
            Check(plan.IsValid && WaveBlueprintBinding.Validate(plan, false).Count == 0, "Mixed offsets or rotated Free copy invalid");
            var evenSlot = plan.placements.Find(p => p.groupId == even.id);
            var oddSlot = plan.placements.Find(p => p.groupId == odd.id);
            var mirroredSlot = plan.placements.Find(p => p.groupId == mirror.id);
            Check(evenSlot.anchor - original.anchor == new Vector2(.5f, .5f), "Changing offset did not translate the existing footprint");
            Check(oddSlot.anchor.y == evenSlot.anchor.y && evenSlot.anchor.y == mirroredSlot.anchor.y, "Even/odd formations did not align");
            Check(plan.placements.Exists(p => p.gridOffset == WaveBlueprintGridOffset.X)
                && plan.placements.Exists(p => p.gridOffset == WaveBlueprintGridOffset.Y), "Mixed Free offsets were lost");
            Check(WaveBlueprintGeometry.Same(evenSlot.cells, original.cells), "Changing offset changed logical indices");
            Check(!b.TryMoveGroup(even, new Vector2Int(1, 0)), "Moving into another footprint was accepted");
            Check(!b.CanPlaceCell(119, WaveBlueprintGridOffset.X), "Half-cell overflow at right edge was accepted");
            Check(!b.CanPlaceCell(195, WaveBlueprintGridOffset.Y), "Half-cell overflow at top edge was accepted");
            Check(!b.CanPlaceCell(52, WaveBlueprintGridOffset.None), "Quarter-cell overlap was accepted");
            Check(b.TryMoveGroup(mirror, new Vector2Int(0, 1)), "Clear move failed");
            var moved = WaveBlueprintGenerator.Generate(b, 5).placements.Find(p => p.groupId == mirror.id);
            Check(moved.anchor == mirroredSlot.anchor + Vector2.up && moved.startTime == mirroredSlot.startTime,
                "Move changed relative geometry or reselected a linked copy");
            Check(b.TryMoveFreeArea(b.FreeRegions()[0], Vector2Int.up)
                && b.GetCell(116).sourceCell == 122 && b.GetCell(115).sourceCell == 132,
                "Moving the shifted Free area broke its copy references");
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(b), restored);
            var restoredPlan = WaveBlueprintGenerator.Generate(restored, 5);
            Check(restoredPlan.IsValid && JsonUtility.ToJson(restoredPlan) == JsonUtility.ToJson(WaveBlueprintGenerator.Generate(b, 5)),
                "Offsets or deterministic seed changed after serialization");
        }
        finally { Object.DestroyImmediate(b); Object.DestroyImmediate(restored); }
    }
    public static void FourConnectedGroupsAndFreeRegions()
    {
        var b = Empty();
        try
        {
            var g = b.AddGroup("A"); b.SetCell(0, WaveBlueprintCellType.Linked, g.id); b.SetCell(b.Field.Columns + 1, WaveBlueprintCellType.Linked, g.id); Invalid(b);
            b.SetCell(1, WaveBlueprintCellType.Linked, g.id); Valid(b);
            b.SetCell(2 * b.Field.Columns, WaveBlueprintCellType.Free); b.SetCell(2 * b.Field.Columns + 1, WaveBlueprintCellType.Free); b.SetCell(3 * b.Field.Columns + 2, WaveBlueprintCellType.Free);
            Check(b.FreeRegions().Count == 2, "Diagonal Free cells were merged");
            string id = b.Groups[0].id; b.RemoveGroup(id); Check(b.GetCell(0).type == WaveBlueprintCellType.Empty && b.Groups.Count == 0, "Group removal left stale cells");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void ManualContainmentOverlapAndReserve()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field);
        try
        {
            Valid(b); var plan = WaveBlueprintGenerator.Generate(b, 18); Check(plan.IsValid && plan.placements.Count == 3, "Manual partition failed");
            var g = b.Groups[0]; int covered = 0; foreach (var p in plan.placements) covered += p.cells.Length;
            Check(covered < b.GroupCells(g.id).Count && b.FreeRegions().Count == 0, "Manual reserve escaped its parent group");
            int cell = g.subgroups[0].cells[0]; g.subgroups[1].cells.Add(cell); Invalid(b); g.subgroups[1].cells.Remove(cell);
            g.subgroups[0].cells.Add(0); Invalid(b); g.subgroups[0].cells.Remove(0); Valid(b);
            b.SetCell(cell, WaveBlueprintCellType.Free); Check(!g.subgroups[0].cells.Contains(cell), "Cell reassignment retained subgroup membership");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AutomaticPackingAndSeed()
    {
        var b = WaveBlueprintDemoAssets.Flanks(Field);
        var random = UnityEngine.Random.state;
        try
        {
            string before = JsonUtility.ToJson(b);
            UnityEngine.Random.InitState(91); float expected = UnityEngine.Random.value; UnityEngine.Random.InitState(91);
            var first = WaveBlueprintGenerator.Generate(b, 42); var second = WaveBlueprintGenerator.Generate(b, 42);
            Check(UnityEngine.Random.value == expected, "Generation consumed global Unity Random");
            Check(first.IsValid && first.placements.Count == 3, "Auto partition did not create three placements");
            Check(JsonUtility.ToJson(first) == JsonUtility.ToJson(second), "Identical seed changed result");
            Check(before == JsonUtility.ToJson(b), "Generation mutated blueprint");
            var all = new HashSet<int>();
            foreach (var p in first.placements)
            {
                foreach (int cell in p.cells)
                {
                    Check(all.Add(cell), "Placement overlap");
                    var original = b.GetCell(cell);
                    Check(original.type == WaveBlueprintCellType.Free && p.groupId.StartsWith("free-")
                        || original.type == WaveBlueprintCellType.Linked && original.groupId == p.groupId, "Placement crossed an ownership boundary");
                }
            }
            Check(first.processingOrder[first.processingOrder.Count - 1].StartsWith("free-"), "Free regions ran before Linked groups");
            Check(JsonUtility.ToJson(first) != JsonUtility.ToJson(WaveBlueprintGenerator.Generate(b, 43)), "Changing seed did not change geometry/time");
            first.placements[0].cells[0] = -1; Check(second.placements[0].cells[0] >= 0, "Plans share mutable masks");
        }
        finally { UnityEngine.Random.state = random; Object.DestroyImmediate(b); }
    }
    public static void BoundsAndCoordinates()
    {
        var field = Field;
        Rect battle = WaveCompositionField.BattleBounds;
        Check(Vector2.Distance(battle.size, new Vector2(5.6f, 8.878593f)) < .00001f, "Wrong physical arena dimensions");
        Check(Vector2.Distance(field.Bounds.center, new Vector2(0f, .194616f)) < .00001f, "Wrong field center");
        Check(Vector2.Distance(field.Bounds.center, battle.center) < .00001f, "Grid and battle centers differ");
        Vector3 first = field.CellCenter(0), last = field.CellCenter(field.CellCount - 1);
        Check(Vector2.Distance(last - first, new Vector2(5.4f, 8.55f)) < .00001f
            && battle.Contains(first) && battle.Contains(last), "Outer cell centers differ from the authoring layout");
        Rect pixels = WaveCompositionField.GetBattleScreenRect(1170, 2532);
        Check(Mathf.Abs(pixels.yMin - 379.1649f) < .002f && Mathf.Abs(pixels.yMax - 2234.157f) < .002f
            && Mathf.Abs(pixels.width - 1170f) < .002f, "Viewport differs from the measured HUD layout");
        Check(Vector3.Distance(field.CellCenter(1) - field.CellCenter(0), new Vector3(.6f, 0f)) < .00001f, "Wrong X spacing");
        Check(Vector3.Distance(field.CellCenter(field.Columns) - field.CellCenter(0), new Vector3(0f, .45f)) < .00001f, "Wrong Y spacing");
        for (int i = 0; i < field.CellCount; i++)
        {
            Vector3 cell = field.CellCenter(i);
            Check(field.WorldToCell(cell) == i, "Grid/world conversion is ambiguous");
            Check(Vector2.Distance((cell + field.CellCenter(field.CellCount - 1 - i)) * .5f, field.Bounds.center) < .00001f,
                "Matrix is not symmetric about its center");
        }
        var b = WaveBlueprintDemoAssets.Manual(field, true); var host = new GameObject("Blueprint coordinate fixture");
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 2); Check(WaveBlueprintBinding.Validate(plan, true).Count == 0, "Assigned content does not fit test masks");
            var comp = host.AddComponent<WaveComposition>(); comp.Configure(plan);
            Check(comp.TryResolve(null, 0, out var offsets, out string error, host.transform), error);
            for (int i = 0; i < plan.placements.Count; i++)
            {
                var source = plan.placements[i].source.GetComponent<DirectedEnemySubWave>();
                Vector3 center = Vector3.zero; int count = source.GetSimulationEnemyCount();
                for (int enemy = 0; enemy < count; enemy++) center += source.GetSimulationFormationPosition(enemy, host.transform);
                center /= count; Check(Vector3.Distance(center + offsets[i], plan.placements[i].worldPosition) < .0001f, "World anchor binding differs");
            }
        }
        finally { Object.DestroyImmediate(host); Object.DestroyImmediate(b); }
    }
    public static void LinkedCopiesReuseResultsInGridSpace()
    {
        var b = Empty();
        try
        {
            var source = b.AddGroup("Source");
            source.mode = WaveBlueprintPartitionMode.ManualPartition;
            var copy = b.AddGroup("Rotated reflection");
            var chain = b.AddGroup("Second copy");
            foreach (int cell in new[] { 0, 1, 2, 10 }) b.SetCell(cell, WaveBlueprintCellType.Linked, source.id);
            foreach (int cell in new[] { 5, 15, 24, 25 }) b.SetCell(cell, WaveBlueprintCellType.Linked, copy.id);
            foreach (int cell in new[] { 101, 102, 103, 111 }) b.SetCell(cell, WaveBlueprintCellType.Linked, chain.id);
            var sub = b.AddSubgroup(source);
            sub.cells.AddRange(new[] { 0, 10 });
            sub.anchor = new Vector2(.25f, 1.25f);
            copy.copy = true;
            copy.sourceGroupId = source.id;
            copy.orientation = new WaveBlueprintOrientation { mirrorX = true, rotation = WaveBlueprintRotation.Degrees90 };
            chain.copy = true;
            chain.sourceGroupId = copy.id;
            chain.orientation = copy.orientation; // Reflecting across this diagonal twice restores the original.
            Valid(b);
            var plan = WaveBlueprintGenerator.Generate(b, 123);
            Check(plan.IsValid && plan.placements.Count == 3, "Linked copies were packed independently");
            var original = plan.placements[0];
            var rotated = plan.placements[1];
            var restored = plan.placements[2];
            Check(WaveBlueprintGeometry.Same(rotated.cells, new[] { 24, 25 })
                && WaveBlueprintGeometry.Same(restored.cells, new[] { 101, 111 }), "Mask, unused cells or copy chain were transformed incorrectly");
            Check(rotated.anchor == new Vector2(4.75f, 2.75f)
                && Vector3.Distance(rotated.worldPosition, b.Field.GridToWorld(rotated.anchor)) < .0001f, "Anchor was not transformed in grid units");
            Check(rotated.startTime == original.startTime && restored.startTime == original.startTime
                && restored.orientation.IsIdentity && rotated.copiedSeedKey == restored.copiedSeedKey, "Copy did not preserve the sampled time and seed");
            Check(JsonUtility.ToJson(plan) == JsonUtility.ToJson(WaveBlueprintGenerator.Generate(b, 123)), "Copy generation is not deterministic");
            Check(WaveBlueprintBinding.Validate(plan, false).Count == 0, "Copy binding rejected valid geometry");
            copy.sourceGroupId = chain.id; Invalid(b);
            copy.sourceGroupId = source.id;
            copy.orientation = default; Invalid(b);
        }
        finally { Object.DestroyImmediate(b); }
    }

    public static void LinkedCopySourcesMatchAcrossOrientations()
    {
        foreach (var rows in new[]
        {
            new[] { "XXXX", "XXXX" },
            new[] { "X..", "X..", "XXX" },
            new[] { "XXX", ".X.", ".X." },
            new[] { "XX..", ".XX.", "..XX", "..X." },
            new[] { "XXXX", "X.XX", "XXXX" }
        })
        {
            for (int turns = 0; turns < 4; turns++)
            for (int mirrors = 0; mirrors < 4; mirrors++)
                CheckShape(rows, turns, mirrors);
        }

        var incompatible = Empty();
        try
        {
            var t = incompatible.AddGroup("T");
            var s = incompatible.AddGroup("S");
            foreach (int cell in new[] { 0, 1, 2, 11 }) incompatible.SetCell(cell, WaveBlueprintCellType.Linked, t.id);
            foreach (int cell in new[] { 61, 62, 70, 71 }) incompatible.SetCell(cell, WaveBlueprintCellType.Linked, s.id);
            Check(!incompatible.TryFindGroupCopyOrientation(s, t, default, out _), "Equal count and bounds hid a shape mismatch");
            Check(!incompatible.TryFindGroupCopyOrientation(t, t, default, out _), "A group was offered as its own source");
        }
        finally { Object.DestroyImmediate(incompatible); }

        static void CheckShape(string[] rows, int turns, int mirrors)
        {
            var blueprint = Empty();
            try
            {
                int width = blueprint.Field.Columns;
                var source = blueprint.AddGroup("Source");
                var target = blueprint.AddGroup("Target");
                var sourceMask = new List<int>();
                var targetMask = new List<int>();
                int w = rows[0].Length, h = rows.Length;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (rows[y][x] != 'X') continue;
                    int from = (y + 1) * width + x + 1;
                    int u = (mirrors & 1) == 0 ? x : w - x - 1;
                    int v = (mirrors & 2) == 0 ? y : h - y - 1;
                    var destination = turns switch
                    {
                        1 => new Vector2Int(h - v - 1, u),
                        2 => new Vector2Int(w - u - 1, h - v - 1),
                        3 => new Vector2Int(v, w - u - 1),
                        _ => new Vector2Int(u, v)
                    };
                    int to = (destination.y + 9) * width + destination.x + 4;
                    sourceMask.Add(from);
                    targetMask.Add(to);
                    blueprint.SetCell(from, WaveBlueprintCellType.Linked, source.id);
                    blueprint.SetCell(to, WaveBlueprintCellType.Linked, target.id);
                }
                source.mode = WaveBlueprintPartitionMode.ManualPartition;
                var subgroup = blueprint.AddSubgroup(source);
                subgroup.cells.AddRange(sourceMask);
                subgroup.anchor = WaveBlueprintGeometry.CellCenter(sourceMask[0], width);
                Check(blueprint.TrySetGroupOffset(source, WaveBlueprintGridOffset.X)
                    && blueprint.TrySetGroupOffset(target, WaveBlueprintGridOffset.Y), "Test offsets could not be set");

                var manual = new WaveBlueprintOrientation { mirrorX = (mirrors & 1) != 0, mirrorY = (mirrors & 2) != 0,
                    rotation = (WaveBlueprintRotation)turns };
                Check(blueprint.TryFindGroupCopyOrientation(target, source, manual, out var preferred)
                    && preferred.mirrorX == manual.mirrorX && preferred.mirrorY == manual.mirrorY
                    && preferred.rotation == manual.rotation, "A compatible manual transformation was replaced");
                Check(blueprint.TryFindGroupCopyOrientation(target, source, default, out target.orientation),
                    $"No matching source for {string.Join("/", rows)}, rotation {turns}, mirrors {mirrors}");
                target.copy = true;
                target.sourceGroupId = source.id;
                Check(!blueprint.TryFindGroupCopyOrientation(source, target, default, out _), "Circular source offered");
                var plan = WaveBlueprintGenerator.Generate(blueprint, 123);
                targetMask.Sort();
                Check(plan.IsValid && plan.placements.Count == 2
                    && WaveBlueprintGeometry.Same(plan.placements[1].cells, targetMask),
                    "The generated copy disagreed with the source picker");
            }
            finally { Object.DestroyImmediate(blueprint); }
        }
    }

    public static void FreeCopiesReuseWholeFootprintsAndEmptyCells()
    {
        var b = Empty();
        var restored = Empty();
        try
        {
            foreach (int cell in new[] { 0, 1, 20, 5, 15, 25 }) b.SetCell(cell, WaveBlueprintCellType.Free);
            b.FreeSettings.masks.Add(WaveBlueprintDemoAssets.RectangleMask(2, 1));
            var rotation = new WaveBlueprintOrientation { rotation = WaveBlueprintRotation.Degrees90 };
            b.SetFreeCopy(5, true, 0, rotation);
            b.SetFreeCopy(15, true, 1, rotation);
            b.SetFreeCopy(25, true, 20, default);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(b), restored);
            var plan = WaveBlueprintGenerator.Generate(restored, 123);
            Check(plan.IsValid && plan.placements.Count == 2, "Free footprint was re-rolled, duplicated or filled from an empty cell");
            Check(WaveBlueprintGeometry.Same(plan.placements[1].cells, new[] { 5, 15 })
                && plan.placements[0].startTime == plan.placements[1].startTime, "Free copy did not reuse the sampled footprint and time");
            b.SetFreeCopy(5, true, 5, default); Invalid(b);
            b.SetFreeCopy(5, true, 15, rotation);
            b.SetFreeCopy(15, true, 5, rotation); Invalid(b);
            b.SetFreeCopy(5, true, 0, rotation);
            b.SetFreeCopy(15, false, -1, rotation);
            Check(!WaveBlueprintGenerator.Generate(b, 123).IsValid, "An incomplete Free footprint was accepted");
        }
        finally { Object.DestroyImmediate(b); Object.DestroyImmediate(restored); }
    }

    public static void SpawnIntervalsAndInheritance()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var g = b.Groups[0]; g.subgroups[1].inheritTime = true; g.settings.spawnTime = new WaveBlueprintSpawnRange(7, 7);
            var p = WaveBlueprintGenerator.Generate(b, 99);
            Check(p.placements[0].startTime == 0 && p.placements[1].startTime == 7 && p.placements[2].startTime == 4, "Exact/inherited times differ");
            g.subgroups[0].spawnTime = new WaveBlueprintSpawnRange(1, 2);
            for (int seed = 0; seed < 64; seed++)
            { var plan = WaveBlueprintGenerator.Generate(b, seed); Check(plan.placements[0].startTime >= 1 && plan.placements[0].startTime <= 2, "Time escaped interval"); }
            foreach (var range in new[] { new WaveBlueprintSpawnRange(-1, 2), new WaveBlueprintSpawnRange(3, 2),
                new WaveBlueprintSpawnRange(float.NaN, 2), new WaveBlueprintSpawnRange(0, float.PositiveInfinity) })
            { g.subgroups[0].spawnTime = range; Check(!WaveBlueprintGenerator.Generate(b, 0).IsValid, "Invalid time range accepted"); }
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void FreeOverridesDoNotMigrateToOtherGeometry()
    {
        var b = Empty();
        try
        {
            WaveBlueprintDemoAssets.PaintRect(b, 0, 0, 3, 3, WaveBlueprintCellType.Free);
            var area = b.FreeRegions()[0]; var settings = new WaveBlueprintFreeOverride { regionId = WaveBlueprintGeometry.RegionId(area), exactCells = new List<int>(area) };
            settings.settings.spawnTime = new WaveBlueprintSpawnRange(8, 8); b.FreeOverrides.Add(settings); Valid(b);
            var plan = WaveBlueprintGenerator.Generate(b, 1); Check(plan.placements[0].startTime == 8, "Free override time ignored");
            b.SetCell(3, WaveBlueprintCellType.Free); Invalid(b);
            b.FreeOverrides.Clear(); Valid(b);
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AttemptsAndPartialResultsAreBounded()
    {
        var b = Empty();
        try
        {
            var g = b.AddGroup("Tiny"); b.SetCell(0, WaveBlueprintCellType.Linked, g.id);
            g.settings.maximumAttempts = 1; g.settings.minSubwaves = 1; g.settings.allowPartial = false;
            Check(!WaveBlueprintGenerator.Generate(b, 1).IsValid, "Impossible required placement succeeded");
            g.settings.allowPartial = true; var result = WaveBlueprintGenerator.Generate(b, 1);
            Check(result.IsValid && result.warnings.Count > 0 && result.placements.Count == 0, "Allowed partial result was hidden");
            g.settings.masks.Add(new WaveBlueprintMask { cells = new[] { Vector2Int.zero, Vector2Int.zero } }); Invalid(b);
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AssetSaveLoadAndUndo()
    {
        string path = WaveBlueprintDemoAssets.Folder + "/test-" + Guid.NewGuid().ToString("N") + ".asset";
        var b = WaveBlueprintDemoAssets.Manual(Field);
        try
        {
            var offset = WaveBlueprintGridOffset.X | WaveBlueprintGridOffset.Y;
            b.SetCell(0, WaveBlueprintCellType.Free, gridOffset: offset);
            AssetDatabase.CreateAsset(b, path); AssetDatabase.SaveAssetIfDirty(b);
            string id = b.Id; string serialized = JsonUtility.ToJson(b);
            Undo.RecordObject(b, "Blueprint regression erase"); b.SetCell(0, WaveBlueprintCellType.Empty); EditorUtility.SetDirty(b);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Check(b.GetCell(0).type == WaveBlueprintCellType.Free && b.GetGridOffset(0) == offset, "Undo did not restore the shifted cell");
            Undo.PerformRedo(); Check(b.GetCell(0).type == WaveBlueprintCellType.Empty, "Redo did not erase the cell");
            Undo.PerformUndo(); AssetDatabase.SaveAssetIfDirty(b); Resources.UnloadAsset(b); b = null;
            var loaded = AssetDatabase.LoadAssetAtPath<WaveCompositionBlueprint>(path);
            Check(loaded.Id == id && loaded.GetGridOffset(0) == offset && JsonUtility.ToJson(loaded) == serialized,
                "Asset save/load lost blueprint state or offset");
            var duplicate = Object.Instantiate(loaded); duplicate.SetNewIdentity(); Check(duplicate.Id != id, "Duplicated blueprint retained identity"); Object.DestroyImmediate(duplicate);
        }
        finally { AssetDatabase.DeleteAsset(path); if (b != null) Object.DestroyImmediate(b); }
    }
    static void Seek(WavePreviewPlayer player, float time)
    { player.Seek(time); for (int i = 0; i < 2000 && player.IsSeeking; i++) player.Update(0, 100); Check(!player.IsSeeking, "Seek did not finish"); }
    public static void DelayedPreviewTransport()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true); var host = new GameObject("Blueprint delayed preview") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 22); var comp = host.AddComponent<WaveComposition>(); comp.Configure(plan);
            using var player = new WavePreviewPlayer(host.GetComponent<Wave>(), 10, new Vector3(0, -3)); player.SnapshotInterval = .5f;
            player.Play(); Seek(player, 1); Check(player.Simulation.ActiveCueCount == 1, "Delayed cue started early");
            Seek(player, 3); Check(player.Simulation.ActiveCueCount == 2, "Second delayed cue did not start");
            Seek(player, 6); Check(player.Simulation.ActiveCueCount == 3, "Third delayed cue did not start");
            Check(player.SnapshotCount > 0, "Delayed preview has no snapshots");
            Seek(player, 1); Check(player.Simulation.ActiveCueCount == 1 && player.RestoredSnapshots > 0, "Rewind did not restore pending schedule");
            player.Pause(); int frame = player.CurrentFrame; player.Update(1, 100); Check(player.CurrentFrame == frame, "Paused preview advanced");
            player.MaxSpeed = true; player.Play(); player.Update(.5, 100); player.Stop(); Check(player.Simulation == null, "Stop leaked preview");
            player.Play(); Seek(player, 6); Check(player.Simulation.ActiveCueCount == 3 && player.Simulation.ProjectileCount > 0, "Replay did not actually shoot");
        }
        finally { Object.DestroyImmediate(host); Object.DestroyImmediate(b); }
    }
    public static void UnassignedAndOversizedContentCannotRun()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 1); plan.placements[0].source = null;
            Check(WaveBlueprintBinding.Validate(plan, true).Count > 0, "Geometry-only slot was executable");
            plan.placements[0].source = WaveBlueprintDemoAssets.Source(0); plan.placements[0].cells = new[] { plan.placements[0].cells[0] };
            Check(WaveBlueprintBinding.Validate(plan, true).Count > 0, "Invalid mask/content accepted");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static IEnumerator RuntimeDelaysStopCompletionAndReplay()
    {
        using var fixture = new FlanksRegression.RuntimeFixture(true);
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 123); fixture.Start(plan);
            var children = fixture.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
            Check(children[0].HasActivated && !children[1].HasActivated && !children[2].HasActivated, "Initial delays ignored");
            Time.timeScale = 0; yield return new WaitForSecondsRealtime(.1f); Check(!children[1].HasActivated, "Paused delayed cue started"); Time.timeScale = 3;
            yield return new WaitForSeconds(2.3f); Check(children[1].HasActivated && !children[2].HasActivated, "Second cue timing differs");
            fixture.wave.StopComposition(); yield return null; yield return new WaitForSeconds(4.5f);
            Check(fixture.ProjectileCount == 0 && fixture.enemies.enemyList.Count == 0, "Pending cue started after Stop or cleanup leaked");
            fixture.Start(plan); yield return new WaitForSeconds(7);
            children = fixture.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
            foreach (var child in children) Check(child.HasActivated, "Replay retained a pending cue");
            Check(fixture.ProjectileCount > 0, "Delayed runtime attacks emitted no projectiles");
            foreach (var enemy in new List<Enemy>(fixture.enemies.enemyList)) { enemy.isDead = true; fixture.enemies.NotifyEnemyDestroyed(enemy); }
            yield return null; yield return null;
            Check(fixture.wave == null && fixture.ProjectileCount == 0, "Delayed composition did not complete/clean up");
        }
        finally { Object.DestroyImmediate(b); }
    }
}
